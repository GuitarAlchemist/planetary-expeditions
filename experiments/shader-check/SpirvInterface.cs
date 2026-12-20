using System.Runtime.InteropServices;
using System.Text;
using PlanetaryExpeditions;

// Only the SPIR-V declarations needed by the terrain contract, not a general validator.
// https://registry.khronos.org/SPIR-V/specs/unified1/SPIRV.html
internal sealed class SpirvInterface(byte[] binary)
{
    private enum Op : uint
    {
        Name = 5, TypeFloat = 22, TypeVector = 23, TypeMatrix = 24, TypeImage = 25,
        TypeSampledImage = 27, TypeArray = 28, TypeStruct = 30, TypePointer = 32,
        Constant = 43, Variable = 59, Decorate = 71, MemberDecorate = 72,
    }

    private enum Decoration : uint
    {
        ColMajor = 5, ArrayStride = 6, MatrixStride = 7, Location = 30,
        Binding = 33, DescriptorSet = 34, Offset = 35,
    }

    private enum Storage : uint { UniformConstant = 0, Input = 1, Output = 3, PushConstant = 9 }
    private const uint Image2D = 1;
    private readonly (Op Code, uint[] Args)[] ops = Decode(binary).ToArray();

    public void TerrainVertex(bool shadow)
    {
        VectorPort("inPos", Storage.Input, VertexLayout.PositionLocation, 3);
        VectorPort("inNormal", Storage.Input, VertexLayout.NormalLocation, 3);
        if (shadow) return;
        VectorPort("inColor", Storage.Input, VertexLayout.ColorLocation, 3);
        VectorPort("outPos", Storage.Output, VertexLayout.PositionLocation, 3);
        VectorPort("outNormal", Storage.Output, VertexLayout.NormalLocation, 3);
        VectorPort("outColor", Storage.Output, VertexLayout.ColorLocation, 3);
    }

    public void TerrainFragment()
    {
        VectorPort("inPos", Storage.Input, VertexLayout.PositionLocation, 3);
        VectorPort("inNormal", Storage.Input, VertexLayout.NormalLocation, 3);
        VectorPort("inColor", Storage.Input, VertexLayout.ColorLocation, 3);
        var (sampler, type) = Variable("shadowMap", Storage.UniformConstant);
        Need(DecorationValue(sampler, Decoration.DescriptorSet) == TerrainShaderBindings.ShadowSet
            && DecorationValue(sampler, Decoration.Binding) == TerrainShaderBindings.ShadowBinding, "shadowMap set/binding");
        var image = Type(Op.TypeImage, Type(Op.TypeSampledImage, type)[1]);
        Need(Float32(image[1]) && image[2] == Image2D && image[3] == 1 && image[4] == 0
            && image[5] == 0 && image[6] == 1, "shadowMap must be a combined 2D depth sampler");
    }

    public void PushLayout()
    {
        var (_, block) = Variable("pc", Storage.PushConstant);
        var members = Type(Op.TypeStruct, block);
        Need(members.Length == 4, "Push must contain a matrix, light array and viewport");
        var matrix = Type(Op.TypeMatrix, members[1]);
        var light = Type(Op.TypeArray, members[2]);
        var offsets = new[] { Offset(nameof(TerrainPush.ViewProjection)), Offset(nameof(TerrainPush.LightX)), Offset(nameof(TerrainPush.Viewport)) };
        for (uint member = 0; member < offsets.Length; member++)
            Need(Member(block, member, Decoration.Offset).Single() == offsets[member], $"Push member {member} byte offset");
        Need(matrix[2] == 4 && FloatVector(matrix[1], 4)
            && Member(block, 0, Decoration.ColMajor).Length == 0
            && Member(block, 0, Decoration.MatrixStride).Single() == 16, "Push camera matrix layout");
        var stride = DecorationValue(members[2], Decoration.ArrayStride);
        Need(FloatVector(light[1], 4) && Find(Op.Constant, x => x[1] == light[2])[2] == 3
            && stride == 16 && offsets[1] + stride == Offset(nameof(TerrainPush.LightY))
            && offsets[1] + 2 * stride == Offset(nameof(TerrainPush.LightDepth)), "Push light array layout");
        Need(FloatVector(members[3], 2) && offsets[2] + 8 == Marshal.SizeOf<TerrainPush>(), "Push viewport and total byte size");
    }

    private static uint Offset(string field) => (uint)Marshal.OffsetOf<TerrainPush>(field);
    private void VectorPort(string name, Storage storage, uint location, uint width)
    {
        var (id, type) = Variable(name, storage);
        Need(DecorationValue(id, Decoration.Location) == location && FloatVector(type, width),
            $"{storage} {name} must be float{width} at location {location}");
    }

    private (uint Id, uint Type) Variable(string name, Storage storage)
    {
        var id = Find(Op.Name, x => Encoding.UTF8.GetString(MemoryMarshal.AsBytes(x.AsSpan(1))).Split('\0')[0] == name)[0];
        var variable = Find(Op.Variable, x => x[1] == id);
        Need(variable[2] == (uint)storage, $"{name} storage class");
        return (id, Type(Op.TypePointer, variable[0])[2]);
    }

    private bool Float32(uint id) => Type(Op.TypeFloat, id)[1] == 32;
    private bool FloatVector(uint id, uint width) => Type(Op.TypeVector, id) is var v && v[2] == width && Float32(v[1]);
    private uint[] Type(Op code, uint id) => Find(code, x => x[0] == id);
    private uint DecorationValue(uint id, Decoration decoration) =>
        Find(Op.Decorate, x => x[0] == id && x[1] == (uint)decoration)[2];
    private uint[] Member(uint id, uint member, Decoration decoration) =>
        Find(Op.MemberDecorate, x => x[0] == id && x[1] == member && x[2] == (uint)decoration)[3..];

    private uint[] Find(Op op, Func<uint[], bool> match) =>
        ops.SingleOrDefault(x => x.Code == op && match(x.Args)).Args
        ?? throw new InvalidDataException($"Shader contract: missing {op}");

    private static void Need(bool condition, string detail)
    {
        if (!condition) throw new InvalidDataException($"Shader contract: {detail}");
    }

    private static IEnumerable<(Op, uint[])> Decode(byte[] bytes)
    {
        Need(bytes.Length >= 20 && bytes.Length % 4 == 0 && BitConverter.ToUInt32(bytes) == 0x07230203,
            "invalid SPIR-V header");
        var words = new uint[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, words, 0, bytes.Length);
        for (var i = 5; i < words.Length;)
        {
            var count = (int)(words[i] >> 16);
            Need(count > 0 && count <= words.Length - i, "invalid instruction length");
            yield return ((Op)(words[i] & 0xffff), words[(i + 1)..(i + count)]);
            i += count;
        }
    }
}

using System.Runtime.InteropServices;
using System.Text;
using PlanetaryExpeditions;

// Only the SPIR-V declarations needed by the terrain contract, not a general validator.
// https://registry.khronos.org/SPIR-V/specs/unified1/SPIRV.html
internal sealed class SpirvInterface(byte[] binary)
{
    private enum Op : uint
    {
        Name = 5, TypeInt = 21, TypeFloat = 22, TypeVector = 23, TypeMatrix = 24, TypeImage = 25,
        TypeSampledImage = 27, TypeArray = 28, TypeStruct = 30, TypePointer = 32,
        Constant = 43, Variable = 59, AccessChain = 65, Decorate = 71, MemberDecorate = 72,
    }

    private enum Decoration : uint
    {
        ColMajor = 5, ArrayStride = 6, MatrixStride = 7, Flat = 14, Location = 30,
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

    public void FlightVertex(bool shadow,bool lean=false)
    {
        VectorPort("inPos", Storage.Input, VertexLayout.PositionLocation, 3);
        VectorPort("flightPositionAngle", Storage.Input, VertexLayout.FlightPoseLocation, 4);
        if(lean)VectorPort("flightLean",Storage.Input,VertexLayout.FlightLeanLocation,4);
        if (!shadow) TerrainVertex(false);
        PushLayout();
    }
    public void MaterialFlightVertex(bool lean=false)
    {
        RobotMaterial(true);
        VectorPort("flightPositionAngle", Storage.Input, VertexLayout.FlightPoseLocation, 4);
        if(lean)VectorPort("flightLean",Storage.Input,VertexLayout.FlightLeanLocation,4);
        PushLayout();
    }

    public void TerrainFragment(string prefix = "in")
    {
        VectorPort(prefix + "Pos", Storage.Input, VertexLayout.PositionLocation, 3);
        VectorPort(prefix + "Normal", Storage.Input, VertexLayout.NormalLocation, 3);
        VectorPort(prefix + "Color", Storage.Input, VertexLayout.ColorLocation, 3);
        var (sampler, type) = Variable("shadowMap", Storage.UniformConstant);
        Need(DecorationValue(sampler, Decoration.DescriptorSet) == TerrainShaderBindings.ShadowSet
            && DecorationValue(sampler, Decoration.Binding) == TerrainShaderBindings.ShadowBinding, "shadowMap set/binding");
        var image = Type(Op.TypeImage, Type(Op.TypeSampledImage, type)[1]);
        Need(Float32(image[1]) && image[2] == Image2D && image[3] == 1 && image[4] == 0
            && image[5] == 0 && image[6] == 1, "shadowMap must be a combined 2D depth sampler");
    }

    public void RobotMaterial(bool vertex)
    {
        if(vertex)
        {
            VectorPort("position",Storage.Input,VertexLayout.PositionLocation,3);
            VectorPort("normal",Storage.Input,VertexLayout.NormalLocation,3);
            VectorPort("uvAndMaterial",Storage.Input,VertexLayout.ColorLocation,3);
        }
        var port=vertex?Storage.Output:Storage.Input;
        VectorPort("worldPosition",port,0,3);
        VectorPort("worldNormal",port,1,3);
        VectorPort("uv",port,2,2);
        var material=Variable("material",port);
        Need(Float32(material.Type)&&DecorationValue(material.Id,Decoration.Location)==3&&
            ops.Any(x=>x.Code==Op.Decorate&&x.Args[0]==material.Id&&x.Args[1]==(uint)Decoration.Flat),"material must be flat float at location 3");
        VectorPort("eye",port,4,3);
        if(!vertex)
        {
            var names=new[]{"baseColorMap","roughMetalMap","normalMap","environmentMap"};
            for(int i=0;i<names.Length;i++)
            {
                var (id,type)=Variable(names[i],Storage.UniformConstant);
                var image=Type(Op.TypeImage,Type(Op.TypeSampledImage,type)[1]);
                Need(DecorationValue(id,Decoration.DescriptorSet)==1&&DecorationValue(id,Decoration.Binding)==i&&
                    Float32(image[1])&&image[2]==Image2D&&image[4]==1&&image[5]==0&&image[6]==1,
                    $"{names[i]} must be a combined 2D array sampler at set 1 binding {i}");
            }
        }
    }

    public void HdrComposite(bool vertex)
    {
        VectorPort("uv",vertex?Storage.Output:Storage.Input,0,2);
        if(vertex)return;
        VectorPort("outColor",Storage.Output,0,4);
        var (sampler,type)=Variable("sceneHdr",Storage.UniformConstant);
        Need(DecorationValue(sampler,Decoration.DescriptorSet)==0&&DecorationValue(sampler,Decoration.Binding)==0,"HDR sampler binding");
        var image=Type(Op.TypeImage,Type(Op.TypeSampledImage,type)[1]);
        Need(Float32(image[1])&&image[2]==Image2D&&image[3]==0&&image[4]==0&&image[5]==0&&image[6]==1,"HDR sampler reads ordinary 2D float color");
        Need(ops.Count(x=>x.Code==Op.Variable&&x.Args[2]==(uint)Storage.UniformConstant)==1,"one HDR sampled scene");
    }
    public void MonocycleForwardHudFragment()
    {
        VectorPort("inPos",Storage.Input,VertexLayout.PositionLocation,3);
        VectorPort("inColor",Storage.Input,VertexLayout.ColorLocation,3);
        VectorPort("outVeil",Storage.Output,0,4);
        Need(!ops.Any(x=>x.Code==Op.Variable&&x.Args[2]==(uint)Storage.UniformConstant),"forward HUD needs no image descriptor");
    }
    public void ProceduralMonocycleFragment()
    {
        VectorPort("worldPosition",Storage.Input,0,3);VectorPort("worldNormal",Storage.Input,1,3);
        VectorPort("uv",Storage.Input,2,2);VectorPort("eye",Storage.Input,4,3);
        var material=Variable("material",Storage.Input);
        Need(Float32(material.Type)&&DecorationValue(material.Id,Decoration.Location)==3&&ops.Any(x=>x.Code==Op.Decorate&&x.Args[0]==material.Id&&x.Args[1]==(uint)Decoration.Flat),"monocycle material flat float at location 3");
        VectorPort("outColor",Storage.Output,0,4);
        var (sampler,type)=Variable("shadowMap",Storage.UniformConstant);
        Need(DecorationValue(sampler,Decoration.DescriptorSet)==TerrainShaderBindings.ShadowSet&&DecorationValue(sampler,Decoration.Binding)==TerrainShaderBindings.ShadowBinding,"monocycle only terrain shadow descriptor");
        var image=Type(Op.TypeImage,Type(Op.TypeSampledImage,type)[1]);
        Need(Float32(image[1])&&image[2]==Image2D&&image[3]==1&&image[4]==0&&image[5]==0&&image[6]==1,"monocycle shadowMap is 2D depth sampler");
        Need(ops.Count(x=>x.Code==Op.Variable&&x.Args[2]==(uint)Storage.UniformConstant)==1,"monocycle material is entirely procedural: no external image descriptor");
        PushLayout();
    }

    public void FictionalRobotMaterial(bool vertex)
    {
        if(vertex)
        {
            VectorPort("position",Storage.Input,VertexLayout.PositionLocation,3);
            VectorPort("normal",Storage.Input,VertexLayout.NormalLocation,3);
            VectorPort("baseKey",Storage.Input,VertexLayout.ColorLocation,3);
            VectorPort("partLocal",Storage.Input,VertexLayout.FictionalSurfaceLocation,3);
        }
        var port=vertex?Storage.Output:Storage.Input;
        VectorPort("worldPosition",port,0,3);
        VectorPort("worldNormal",port,1,3);
        VectorPort("eye",port,3,3);
        VectorPort("localPosition",port,4,3);
        var material=Variable("materialId",port);
        var integer=Type(Op.TypeInt,material.Type);
        Need(integer[1]==32&&integer[2]==1&&DecorationValue(material.Id,Decoration.Location)==2&&
            ops.Any(x=>x.Code==Op.Decorate&&x.Args[0]==material.Id&&x.Args[1]==(uint)Decoration.Flat),
            "materialId must be flat signed int at location 2");
        if(!vertex)
        {
            var (sampler,type)=Variable("shadowMap",Storage.UniformConstant);
            Need(DecorationValue(sampler,Decoration.DescriptorSet)==TerrainShaderBindings.ShadowSet&&
                DecorationValue(sampler,Decoration.Binding)==TerrainShaderBindings.ShadowBinding,"fictional shadow sampler set and binding");
            var image=Type(Op.TypeImage,Type(Op.TypeSampledImage,type)[1]);
            Need(Float32(image[1])&&image[2]==Image2D&&image[3]==1&&image[4]==0&&image[5]==0&&image[6]==1,
                "fictional shadowMap must be combined 2D depth sampler");
            Need(ops.Any(x=>x.Code==(Op)209)&&ops.Any(x=>x.Code==(Op)207)&&ops.Any(x=>x.Code==(Op)208),"fictional surface must compile footprint and normal derivatives");
        }
        PushLayout();
    }

    // Explicit load of a combined image sampler (not its descriptor declaration).
    public bool ReadsSampler(string name)
    {
        var (id,_)=Variable(name,Storage.UniformConstant);
        return ops.Any(x=>x.Code==(Op)61 && x.Args.Length>=3 && x.Args[2]==id);
    }

    // The dust devil's card: the terrain's vertex buffer layout with other meanings, then its own two connections.
    public void DustDevilVertex()
    {
        VectorPort("inFoot", Storage.Input, VertexLayout.PositionLocation, 3);
        VectorPort("inCorner", Storage.Input, VertexLayout.NormalLocation, 3);
        VectorPort("inWhen", Storage.Input, VertexLayout.ColorLocation, 3);
        VectorPort("outCard", Storage.Output, 0, 3);
        VectorPort("outMoment", Storage.Output, 1, 4);
    }

    public void DustDevilFragment()
    {
        VectorPort("inCard", Storage.Input, 0, 3);
        VectorPort("inMoment", Storage.Input, 1, 4);
        VectorPort("outVeil", Storage.Output, 0, 4);
        var moment = Variable("inMoment", Storage.Input).Id;
        Need(ops.Any(x => x.Code == Op.Decorate && x.Args[0] == moment && x.Args[1] == (uint)Decoration.Flat), "inMoment must be flat");
        Need(ops.All(x => x.Code != Op.Variable || x.Args[2] != (uint)Storage.UniformConstant), "the dust devil reads no texture or shadow map");
    }

    public void PushLayout()
    {
        var (_, block) = Variable("pc", Storage.PushConstant);
        var members = Type(Op.TypeStruct, block);
        var names = new[] { nameof(TerrainPush.ViewProjection), nameof(TerrainPush.LightX),
            nameof(TerrainPush.LightY), nameof(TerrainPush.LightDepth), nameof(TerrainPush.Viewport), nameof(TerrainPush.RockToneGain) };
        Need(members.Length == names.Length + 1, "Push field count");
        for (uint member = 0; member < names.Length; member++)
            Need(Member(block, member, Decoration.Offset).Single() == Offset(names[member]),
                $"Push member {member} byte offset ({names[member]})");

        var matrix = Type(Op.TypeMatrix, members[1]);
        Need(matrix[2] == 4 && FloatVector(matrix[1], 4)
            && Member(block, 0, Decoration.ColMajor).Length == 0
            && Member(block, 0, Decoration.MatrixStride).Single() == 16, "Push camera matrix layout");
        Need(members[2..5].All(id => FloatVector(id, 4)), "Push light vector layout");
        Need(FloatVector(members[5], 2), "Push viewport layout");
        Need(Float32(members[6]) && Offset(names[5]) + 4 == Marshal.SizeOf<TerrainPush>()
            && Marshal.SizeOf<TerrainPush>() <= GuaranteedPushBytes, "Push rock tone gain and total byte size");
    }

    // The smallest maxPushConstantsSize a Vulkan device may report.
    public const int GuaranteedPushBytes = 128;

    /// <summary>How many times the code takes the address of this push member: 0 means the shader never uses it.</summary>
    public int PushMemberUses(uint member)
    {
        var pc = Variable("pc", Storage.PushConstant).Id;
        return ops.Count(x => x.Code == Op.AccessChain && x.Args[2] == pc
            && ops.Any(c => c.Code == Op.Constant && c.Args[1] == x.Args[3] && c.Args[2] == member));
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

using System.Runtime.InteropServices;
using System.Text;

// Runs one function of a compiled shader on the CPU, so a check reads the shader that ships and not a copy of its
// formulas. Only the instructions the sky and dust devil need: scalars, vectors, branches and calls. Anything else throws.
// https://registry.khronos.org/SPIR-V/specs/unified1/SPIRV.html and GLSL.std.450.html
internal sealed class SpirvMath
{
    private readonly record struct Pointer(uint[] Words, bool[] Initialized, int At)
    {
        public uint[] Read(int count)
        {
            if (Initialized.AsSpan(At, count).Contains(false))
                throw new NotSupportedException("read of uninitialized SPIR-V local");
            return Words.AsSpan(At, count).ToArray();
        }
        public void Write(uint[] value)
        {
            value.CopyTo(Words, At);
            Initialized.AsSpan(At, value.Length).Fill(true);
        }
    }

    private readonly uint[] code;
    private readonly Dictionary<string, int> functions = []; // name without its mangled arguments
    private readonly Dictionary<uint, int> starts = [], labels = [], sizes = [];
    private readonly Dictionary<uint, uint> pointees = [];
    private readonly Dictionary<uint, uint[]> constants = [];
    private readonly HashSet<uint> glslImports = [];

    public SpirvMath(byte[] binary)
    {
        code = MemoryMarshal.Cast<byte, uint>(binary).ToArray();
        var names = new Dictionary<uint, string>();
        for (var i = 5; i < code.Length; i += Length(i))
        {
            var a = code.AsSpan(i + 1, Length(i) - 1);
            switch (code[i] & 0xffff)
            {
                case 5: names[a[0]] = Encoding.UTF8.GetString(MemoryMarshal.AsBytes(a[1..])).Split('\0')[0]; break;
                case 11:
                    if (Encoding.UTF8.GetString(MemoryMarshal.AsBytes(a[1..])).Split('\0')[0] == "GLSL.std.450") glslImports.Add(a[0]);
                    break;
                case 20: sizes[a[0]] = 1; break;
                case 21 or 22 when a[1] == 32: sizes[a[0]] = 1; break;
                case 23: sizes[a[0]] = (int)a[2]; break;
                case 32: pointees[a[0]] = a[2]; break;
                case 41: constants[a[1]] = [1]; break;
                case 42: constants[a[1]] = [0]; break;
                case 43: constants[a[1]] = a[2..].ToArray(); break;
                case 44: constants[a[1]] = a[2..].ToArray().SelectMany(id => constants[id]).ToArray(); break;
                case 54:
                    starts[a[1]] = i;
                    if (names.TryGetValue(a[1], out var name)) functions[name.Split('(')[0]] = i;
                    break;
                case 248: labels[a[0]] = i; break;
            }
        }
    }

    public float[] Call(string function, params float[][] arguments) =>
        Array.ConvertAll(Run(functions[function], [.. arguments.Select(x => new Pointer(Array.ConvertAll(x, BitConverter.SingleToUInt32Bits), [.. Enumerable.Repeat(true, x.Length)], 0))]),
            BitConverter.UInt32BitsToSingle);

    private int Length(int at) => code[at] >> 16 is > 0 and var n ? (int)n : throw new InvalidDataException("invalid SPIR-V instruction");

    private uint[] Run(int at, Pointer[] arguments)
    {
        var values = new Dictionary<uint, uint[]>();
        var pointers = new Dictionary<uint, Pointer>();
        var argument = 0; uint currentLabel=0, incomingLabel=0; Dictionary<uint,uint[]> beforePhi=[];
        uint[] Value(uint id) => values.TryGetValue(id, out var v) ? v : constants[id];
        float F(uint word) => BitConverter.UInt32BitsToSingle(word);
        uint[] Each(uint[] x, Func<uint, uint> f) => Array.ConvertAll(x, v => f(v));
        uint[] Pair(uint x, uint y, Func<uint, uint, uint> f) => [.. Value(x).Zip(Value(y), f)];
        uint[] Floats(uint x, uint y, Func<float, float, float> f) => Pair(x, y, (p, q) => BitConverter.SingleToUInt32Bits(f(F(p), F(q))));
        uint[] Test(uint x, uint y, Func<float, float, bool> f) => Pair(x, y, (p, q) => f(F(p), F(q)) ? 1u : 0u);
        float Dot(uint[] x, uint[] y) => x.Zip(y, (p, q) => F(p) * F(q)).Sum();

        for (var i = at + Length(at); ;)
        {
            var op = code[i] & 0xffff;
            var a = code[(i + 1)..(i + Length(i))];
            i += Length(i);
            switch (op)
            {
                case 55:
                    // Slang uses value parameters; GLSL normally uses function pointers.
                    if (pointees.ContainsKey(a[0])) pointers[a[1]] = arguments[argument++];
                    else values[a[1]] = arguments[argument++].Read(sizes[a[0]]);
                    break;
                case 59 when a.Length == 3 && a[2] == 7:
                    var count = sizes[pointees[a[0]]];
                    pointers[a[1]] = new(new uint[count], new bool[count], 0); break;
                case 61 when a.Length == 3: values[a[1]] = pointers[a[2]].Read(sizes[a[0]]); break;
                case 62 when a.Length == 2: pointers[a[0]].Write(Value(a[1])); break;
                case 65 when a.Length == 4: pointers[a[1]] = pointers[a[2]] with { At = pointers[a[2]].At + (int)Value(a[3])[0] }; break;
                case 57:
                    // OpFunctionCall arguments may be function-local pointers (GLSL)
                    // or SSA values (Slang). Check actual callee parameter types and
                    // copy value operands; pointer operands retain reference semantics.
                    int target=starts[a[2]], parameter=target+Length(target);
                    var passed=new List<Pointer>();
                    for(int j=3;j<a.Length;j++)
                    {
                        if((code[parameter]&0xffff)!=55)throw new NotSupportedException("SPIR-V call argument count mismatch");
                        uint type=code[parameter+1],id=a[j];
                        if(pointees.ContainsKey(type))
                        {
                            if(!pointers.TryGetValue(id,out var ptr))throw new NotSupportedException("SPIR-V pointer call operand required");
                            passed.Add(ptr);
                        }
                        else
                        {
                            if(pointers.ContainsKey(id)||(!values.TryGetValue(id,out var raw)&&!constants.TryGetValue(id,out raw))||
                                !sizes.TryGetValue(type,out int countValue)||raw.Length!=countValue)
                                throw new NotSupportedException("SPIR-V value call operand invalid");
                            passed.Add(new(raw.ToArray(),[..Enumerable.Repeat(true,raw.Length)],0));
                        }
                        parameter+=Length(parameter);
                    }
                    if((code[parameter]&0xffff)==55)throw new NotSupportedException("SPIR-V call missing argument");
                    values[a[1]]=Run(target,[..passed]);break;
                case 254: return Value(a[0]);
                case 8 or 317 or 247: break; // debug line/no-line and structured control annotations
                case 248: currentLabel=a[0];beforePhi=values.ToDictionary(k=>k.Key,v=>v.Value);break;
                case 245: // Actual finite-domain SSA branch join, fail if predecessor missing/duplicated or type mismatch.
                    if(a.Length<4||a.Length%2!=0||incomingLabel==0)throw new InvalidDataException("invalid phi");
                    var selected=Enumerable.Range(0,(a.Length-2)/2).Where(j=>a[3+2*j]==incomingLabel).ToArray();
                    if(selected.Length!=1)throw new InvalidDataException("phi predecessor"); uint sid=a[2+2*selected[0]];
                    var operand=beforePhi.TryGetValue(sid,out var old)?old:constants[sid];if(operand.Length!=sizes[a[0]])throw new InvalidDataException("phi type");values[a[1]]=operand.ToArray();break;
                case 249: incomingLabel=currentLabel;i = labels[a[0]]; break;
                case 250: incomingLabel=currentLabel;i = labels[Value(a[0])[0] != 0 ? a[1] : a[2]]; break;
                case 80: values[a[1]] = [.. a[2..].SelectMany(Value)]; break;
                case 81 when a.Length == 4: values[a[1]] = [Value(a[2])[a[3]]]; break;
                case 79:
                    uint[] both = [.. Value(a[2]), .. Value(a[3])];
                    values[a[1]] = [.. a[4..].Select(index => both[index])];
                    break;
                case 110: values[a[1]] = Each(Value(a[2]), v => (uint)(int)F(v)); break;
                case 112: values[a[1]] = Each(Value(a[2]), v => BitConverter.SingleToUInt32Bits(v)); break;
                case 124: values[a[1]] = Value(a[2]); break;
                case 126: values[a[1]] = Each(Value(a[2]), v => unchecked(0u - v)); break;
                case 127: values[a[1]] = Each(Value(a[2]), v => v ^ 0x80000000u); break;
                case 128: values[a[1]] = Pair(a[2], a[3], (x, y) => unchecked(x + y)); break;
                case 129: values[a[1]] = Floats(a[2], a[3], (x, y) => x + y); break;
                case 131: values[a[1]] = Floats(a[2], a[3], (x, y) => x - y); break;
                case 132: values[a[1]] = Pair(a[2], a[3], (x, y) => unchecked(x * y)); break;
                case 133: values[a[1]] = Floats(a[2], a[3], (x, y) => x * y); break;
                case 136: values[a[1]] = Floats(a[2], a[3], (x, y) => x / y); break;
                case 141: values[a[1]] = Floats(a[2], a[3], (x, y) => x - (y * MathF.Floor(x / y))); break; // GLSL's mod: the sign of y
                case 142:
                    var scale = F(Value(a[3])[0]);
                    values[a[1]] = Each(Value(a[2]), v => BitConverter.SingleToUInt32Bits(F(v) * scale));
                    break;
                case 148: values[a[1]] = [BitConverter.SingleToUInt32Bits(Dot(Value(a[2]), Value(a[3])))]; break;
                case 184: values[a[1]] = Test(a[2], a[3], (x, y) => x < y); break;
                case 186: values[a[1]] = Test(a[2], a[3], (x, y) => x > y); break;
                case 188: values[a[1]] = Test(a[2], a[3], (x, y) => x <= y); break;
                case 190: values[a[1]] = Test(a[2], a[3], (x, y) => x >= y); break;
                case 194: values[a[1]] = Pair(a[2], a[3], (x, y) => x >> (int)y); break;
                case 198: values[a[1]] = Pair(a[2], a[3], (x, y) => x ^ y); break;
                case 12 when glslImports.Contains(a[2]): values[a[1]] = Extended(a[3], [.. a[4..].Select(id => Array.ConvertAll(Value(id), F))]); break;
                default: throw new NotSupportedException($"SPIR-V instruction {op} is not needed by the sky, so it is not run here");
            }
        }
    }

    // GLSL.std.450, the built-in functions of GLSL, one component at a time.
    private static uint[] Extended(uint function, float[][] x)
    {
        float One(int c) => function switch
        {
            4 => MathF.Abs(x[0][c]),
            8 => MathF.Floor(x[0][c]),
            11 => float.DegreesToRadians(x[0][c]),
            12 => float.RadiansToDegrees(x[0][c]),
            13 => MathF.Sin(x[0][c]),
            16 => MathF.Asin(x[0][c]),
            25 => MathF.Atan2(x[0][c], x[1][c]),
            26 => MathF.Pow(x[0][c], x[1][c]),
            27 => MathF.Exp(x[0][c]),
            31 => MathF.Sqrt(x[0][c]),
            37 => MathF.Min(x[0][c], x[1][c]),
            40 => MathF.Max(x[0][c], x[1][c]),
            // GLSL.std.450 NMax (80), restricted to the finite witness domain;
            // NaN/infinity semantics are deliberately outside this interpreter.
            80 when x.Length==2 && float.IsFinite(x[0][c]) && float.IsFinite(x[1][c]) => MathF.Max(x[0][c],x[1][c]),
            80 => throw new NotSupportedException("NMax requires two finite operands in this witness"),
            43 => Math.Clamp(x[0][c], x[1][c], x[2][c]),
            46 => (x[0][c] * (1 - x[2][c])) + (x[1][c] * x[2][c]),
            48 => x[1][c] < x[0][c] ? 0 : 1, // step, for a broken copy only
            49 => Smooth(Math.Clamp((x[2][c] - x[0][c]) / (x[1][c] - x[0][c]), 0, 1)),
            68 => (x[0][(c + 1) % 3] * x[1][(c + 2) % 3]) - (x[0][(c + 2) % 3] * x[1][(c + 1) % 3]), // cross
            69 => x[0][c] / MathF.Sqrt(x[0].Sum(v => v * v)),
            71 when x.Length==2 && x[0].Length==3 && x[1].Length==3 => x[0][c]-2*x[0].Zip(x[1],(a,b)=>a*b).Sum()*x[1][c],
            _ => throw new NotSupportedException($"GLSL built-in {function} is not needed by the sky, so it is not run here"),
        };
        static float Smooth(float t) => t * t * (3 - (2 * t));
        return [.. Enumerable.Range(0, x[0].Length).Select(c => BitConverter.SingleToUInt32Bits(One(c)))];
    }
}

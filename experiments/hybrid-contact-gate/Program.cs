using Brutal.ShaderCApi;
using Brutal.Strings;
using Brutal.VulkanApi;
using System.Text;
using HybridContact;

var gpu = args.Contains("--gpu");
var validate = args.Contains("--validate");
if (args.Any(a => a is not ("--gpu" or "--validate")) || (validate && !gpu))
{
    Console.Error.WriteLine("Usage: HybridContactGate [--gpu [--validate]]   Without --gpu nothing opens Vulkan.");
    return 2;
}
var all = new HashSet<string>(ContactGate.RequiredExtensions, StringComparer.Ordinal);
var good = new RaySupport(true, true, true, true, true, all);
Check("OFF ignores available capabilities", !ContactGate.Choose(false, good).Enabled);
Check("requested mode accepts complete capability set", ContactGate.Choose(true, good).Enabled);
foreach (var broken in new[]{good with{Vulkan12=false}, good with{RayQuery=false},
    good with{AccelerationStructure=false}, good with{BufferDeviceAddress=false}, good with{ComputeQueue=false}})
    Check("missing feature/queue refuses RT", !ContactGate.Choose(true, broken).Enabled);
foreach (var extension in all)
    Check("missing extension refuses RT: "+extension, !ContactGate.Choose(true, good with{Extensions=new HashSet<string>(all.Where(e=>e!=extension))}).Enabled);

Check("no hit preserves raster", ContactGate.Combine(.61f,1,1,true,false)==.61f);
Check("hit close to caster removes direct sun only", ContactGate.Combine(.61f,1,1,true,true)==0);
Check("no visibility correction outside contact neighborhood", ContactGate.Combine(.61f,1,1,false,true)==.61f);
Check("below horizon preserves raster", ContactGate.Combine(.61f,1,-.1f,true,true)==.61f);
Check("beyond cutoff preserves raster", ContactGate.Combine(.61f,20,1,true,true)==.61f);
Check("half fade", MathF.Abs(ContactGate.Combine(.6f,17.5f,1,true,true)-.5f)<1e-6f);
Check("strong existing raster shadow is not multiplied by a weaker RT estimate", ContactGate.Combine(.2f,17.5f,1,true,true)==.2f);
float prev=-1;
for(int millimeters=0;millimeters<=21000;millimeters++)
{
    // Start at 1 mm; zero depth is invalid and deliberately bypasses.
    if(millimeters==0)continue;
    var current=ContactGate.Combine(.61f,millimeters*.001f,1,true,true);
    if(current<prev||current<0||current>.61f) throw new Exception("fade monotonicity/visibility bounds");
    prev=current;
}
Check("21,000 depth samples: monotonic bounded fade", true);

var path=Path.Combine(AppContext.BaseDirectory,"contact-ray.frag");
var off=Compile(path,false);var offAgain=Compile(path,false);var on=Compile(path,true);
Check("OFF shader recompilation is byte-identical", off.AsSpan().SequenceEqual(offAgain));
var rtOff=ReadSpirv(off);var rtOn=ReadSpirv(on);
Check("OFF module contains no ray capability or AS descriptor", !rtOff.RayExtension && !rtOff.HasContactDescriptor && !rtOff.HasAsType);
Check("ON module contains ray query extension and set2/binding0 AS", rtOn.RayExtension && rtOn.HasContactDescriptor && rtOn.HasAsType);
Check("ON compiled SPIR-V 1.4 or later", rtOn.Version>=0x00010400);var wrongBinding = ReadSpirv(Compile(path,true,s=>s.Replace("set=2,binding=0","set=2,binding=1",StringComparison.Ordinal)));
Check("descriptor binding mutant rejected", wrongBinding.RayExtension && wrongBinding.HasAsType && !wrongBinding.HasContactDescriptor);
bool noExtensionRefused=false;
try { _=Compile(path,true,s=>s.Replace("#extension GL_EXT_ray_query : require", "// missing required feature",StringComparison.Ordinal)); }
catch (ShaderException) { noExtensionRefused=true; }
Check("missing required ray extension refused", noExtensionRefused);
Console.WriteLine($"OFF {off.Length} bytes; ON {on.Length} bytes; shader SHA256 OFF {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(off))}, ON {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(on))}");

var witness = Compile(Path.Combine(AppContext.BaseDirectory,"contact-witness.comp"),true,kind:ShaderKind.ComputeShader);
var rtWitness = ReadSpirv(witness,set:0);
Check("witness shader has a ray query and its AS at set0/binding0", rtWitness.RayExtension && rtWitness.HasContactDescriptor && rtWitness.Version>=0x00010400);
CheckWitnessScene();
CheckWitnessLayouts();
Console.WriteLine($"Witness {witness.Length} bytes, SHA256 {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(witness))}");
Console.WriteLine("CPU PASS; contact quality in the scene and GPU cost NOT_MEASURED");
if (!gpu)
{
    Console.WriteLine("GPU WITNESS NOT RUN (needs --gpu)");
    return 0;
}

WitnessResult[]? traced;
try
{
    traced = GpuWitness.Run(witness, validate, out var report);
    Console.WriteLine($"GPU: {report}");
}
catch (Exception e)
{
    Console.Error.WriteLine($"GPU WITNESS ERROR {e}");
    return 1;
}
if (traced is null)
{
    Console.WriteLine("GPU WITNESS UNAVAILABLE; raster stays authoritative");
    return 3;
}
for (var i = 0; i < traced.Length; i++)
{
    var (r, c) = (traced[i], WitnessScene.Cases[i]);
    Console.WriteLine($"RAY {i} {(r.Hit == 1 ? "BLOCKED" : "NO HIT IN RANGE, raster stands")} t={r.T:F5} raster={c.Ray.Raster} visibility={r.Visibility} | {c.Name}");
}
var differences = WitnessScene.Differences(traced);
differences.ForEach(d => Console.Error.WriteLine("DIFFERS " + d));
Console.WriteLine(differences.Count == 0 ? $"GPU WITNESS PASS {traced.Length}/{traced.Length} rays" : $"GPU WITNESS FAIL {differences.Count}/{traced.Length} rays");
return differences.Count == 0 ? 0 : 1;

static void CheckWitnessScene()
{
    var vertices = WitnessScene.Triangles();
    foreach (var c in WitnessScene.Cases)
    {
        var tmax = c.Ray.DirectionTmax.W;
        var (triangles, slabs) = (WitnessScene.TraceTriangles(vertices, c.Ray, tmax), WitnessScene.TraceSlabs(c.Ray, tmax));
        Check($"bounded query, two CPU methods: {c.Name}", triangles.HasValue == c.Hit && slabs.HasValue == c.Hit
            && (!c.Hit || MathF.Abs(triangles!.Value - slabs!.Value) < 1e-4f));
        var unbounded = c.Ray with { CullMask = WitnessScene.CasterMask };
        Check($"unbounded truth, Sun {(c.SunBlocked ? "blocked" : "visible")}: {c.Name}",
            WitnessScene.TraceTriangles(vertices, unbounded, 1e6f).HasValue == c.SunBlocked && WitnessScene.TraceSlabs(unbounded, 1e6f).HasValue == c.SunBlocked);
    }

    var expected = WitnessScene.Expected();
    Check("distances by trigonometry: 0.5/cos 30 and 8/cos 5", MathF.Abs(expected[0].T - 0.577350f) < 1e-4f && MathF.Abs(expected[3].T - 8.030559f) < 1e-4f);
    Check("clipped low Sun keeps its raster value although the Sun is blocked", expected[2].Visibility == WitnessScene.Cases[2].Ray.Raster && WitnessScene.Cases[2].SunBlocked);
    Check("contact only ever darkens", expected.Zip(WitnessScene.Cases).All(p => p.First.Visibility <= p.Second.Ray.Raster));

    Check("expected results accepted", WitnessScene.Differences(expected).Count == 0);
    Refuses("nothing written", _ => new(0xDEADBEEF, float.NaN, float.NaN, 0xDEADBEEF));
    Refuses("NaN distance", r => r with { T = float.NaN });
    Refuses("all misses", r => r with { Hit = 0, T = -1, Visibility = 0.8f });
    Refuses("all hits", r => r with { Hit = 1, T = 0.57735f, Visibility = 0 });
    Refuses("hits 1 cm off", r => r.Hit == 1 ? r with { T = r.T + 0.01f } : r);
    Refuses("clipped miss reported as full Sun", r => r.Index == 2 ? r with { Visibility = 1 } : r);
    Refuses("query range ignored", r => r.Index == 2 ? r with { Hit = 1, T = 8.030559f, Visibility = 0 } : r);
    Refuses("cull mask ignored", r => r.Index == 5 ? r with { Hit = 1, T = 0.57735f, Visibility = 0 } : r);
    Refuses("wrong ray order", r => r with { Index = r.Index + 1 });
    Check("missing results refused", WitnessScene.Differences(expected.AsSpan(1)).Count > 0);

    void Refuses(string name, Func<WitnessResult, WitnessResult> mutate) =>
        Check("mutant refused: " + name, WitnessScene.Differences(expected.Select(mutate).ToArray()).Count > 0);
}

// The memory the GPU will read, checked against the Vulkan and std430 layouts without a GPU.
static unsafe void CheckWitnessLayouts()
{
    Check("std430 sizes: ray 48, result 16", sizeof(WitnessRay) == 48 && sizeof(WitnessResult) == 16);
    var instance = GpuWitness.Instance(0x1122334455667788);
    var bytes = new ReadOnlySpan<byte>(&instance, sizeof(VkAccelerationStructureInstanceKHR));
    Check("AS instance: 64 bytes, mask in byte 51, cull-disable in byte 55, address at 56", bytes.Length == 64
        && bytes[51] == WitnessScene.CasterMask && bytes[55] == 1 && BitConverter.ToUInt64(bytes[56..]) == 0x1122334455667788);
    var floats = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(bytes[..48]);
    Check("AS instance: 3 x 4 row-major identity", floats.SequenceEqual([1f, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0]));
    var triangles = new VkAccelerationStructureGeometryDataKHR { Triangles = new VkAccelerationStructureGeometryTrianglesDataKHR() };
    var instances = new VkAccelerationStructureGeometryDataKHR { Instances = new VkAccelerationStructureGeometryInstancesDataKHR() };
    Check("AS geometry unions carry their own sType", *(int*)&triangles == 1000150005 && *(int*)&instances == 1000150004);
    Check("scratch address rounds up, never down", GpuWitness.AlignUp(1, 256) == 256 && GpuWitness.AlignUp(256, 256) == 256 && GpuWitness.AlignUp(257, 256) == 512);
}

static void Check(string name,bool pass)
{
    if(!pass)throw new Exception("FAIL "+name);Console.WriteLine("PASS "+name);
}
static unsafe byte[] Compile(string path,bool ray,Func<string,string>? mutate=null,ShaderKind kind=ShaderKind.FragmentShader)
{
    var source=File.ReadAllText(path);
    if(mutate is not null)source=mutate(source);
    var index=source.IndexOf('\n');
    if(!source.StartsWith("#version ")||index<0)throw new Exception("missing GLSL version");
    source=source.Insert(index+1,ray?"#define CONTACT_RT 1\n":"#define CONTACT_RT 0\n");
    using var compiler=ShaderC.CreateCompiler();
    using var options=ShaderC.CreateCompilerOptions();
    options.SetTargetEnv(TargetEnv.Vulkan,(uint)EnvVersion.Vulkan_1_3);
    options.SetTargetSpirv(SpirvVersion._1_5);
    using var result=compiler.Compile(Encoding.UTF8.GetBytes(source),kind,
        Utf8.GetBytes(path+"\0"),Utf8.GetBytes("main\0"),options);
    return new ReadOnlySpan<byte>((void*)result.GetBytes(),checked((int)result.GetLength())).ToArray();
}
static (bool RayExtension,bool HasContactDescriptor,bool HasAsType,uint Version) ReadSpirv(byte[] binary,uint set=2)
{
    var words=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,uint>(binary);
    if(words.Length<5||words[0]!=0x07230203)throw new Exception("Invalid module");
    var ptrTypes=new Dictionary<uint,uint>();var variables=new Dictionary<uint,uint>();var sets=new Dictionary<uint,uint>();var bindings=new Dictionary<uint,uint>();var asTypes=new HashSet<uint>();
    for(int i=5;i<words.Length;)
    {
        int len=(int)(words[i]>>16), op=(int)(words[i]&65535);
        if(len<1||i+len>words.Length)throw new Exception("invalid instruction");
        if(op==5341 && len==2)asTypes.Add(words[i+1]); // OpTypeAccelerationStructureKHR
        if(op==32 && len==4)ptrTypes.Add(words[i+1],words[i+3]); // OpTypePointer
        if(op==59 && len>=4)variables.Add(words[i+2],words[i+1]); // OpVariable
        if(op==71 && len==4){if(words[i+2]==34)sets[words[i+1]]=words[i+3];if(words[i+2]==33)bindings[words[i+1]]=words[i+3];}
        i+=len;
    }
    bool descriptor=variables.Any(pair=>ptrTypes.TryGetValue(pair.Value,out uint pointee)&&asTypes.Contains(pointee)&&sets.GetValueOrDefault(pair.Key,uint.MaxValue)==set&&bindings.GetValueOrDefault(pair.Key,uint.MaxValue)==0);
    return(Encoding.ASCII.GetString(binary).Contains("SPV_KHR_ray_query",StringComparison.Ordinal),descriptor,asTypes.Count>0,words[1]);
}

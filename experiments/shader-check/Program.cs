// Compiles the app's GLSL files without a window or GPU, checks the vertex layout the shaders read, and makes sure a
// broken file is refused with its path and line. Run from the repository root:
//   dotnet run --project experiments/shader-check
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

var folder = Path.GetFullPath(args.Length > 0 ? args[0] : ShaderSources.Folder);

var shaders = ShaderSources.LoadTerrain(folder);
foreach (var (name, spirv) in new[] { ("terrain.vert", shaders.Vertex), ("terrain.frag", shaders.Fragment), ("shadow.vert", shaders.Shadow) })
{
    Check($"{name} compiles to SPIR-V", spirv.Length > 20 && BitConverter.ToUInt32(spirv) == 0x07230203, $"{spirv.Length} bytes");
}

VertexLayout.Check();
Check("the Vulkan attributes read Vertex at 0, 12 and 24, 36 bytes apart", (VertexLayout.Position, VertexLayout.Normal, VertexLayout.Color, VertexLayout.Size) == (0, 12, 24, 36), "checked in memory by VertexLayout.Check");

var vertex = new SpirvInterface(shaders.Vertex);
var fragment = new SpirvInterface(shaders.Fragment);
var shadow = new SpirvInterface(shaders.Shadow);
vertex.TerrainVertex(shadow: false);
shadow.TerrainVertex(shadow: true);
fragment.TerrainFragment();
Check("compiled terrain locations, types and shadow sampler match C#", true, "read from SPIR-V");
foreach (var module in new[] { vertex, fragment, shadow }) module.PushLayout();
Check("compiled push layouts match C#", true, "matrix, light array, viewport and total size");

(string Name, byte[] Bytes)[] pilotBinaries =
[
    ("terrain-dust-grain", PilotShaderSources.Terrain(folder,dust:true,grain:true)),
    ("terrain-center-probe-shift", PilotShaderSources.Terrain(folder,dust:false,grain:false,centerTap:true,probe:true,shift:true)),
    ("terrain-soil-dust-grain", PilotShaderSources.Terrain(folder,dust:true,grain:true,soil:true)),
    ("terrain-relief", PilotShaderSources.Terrain(folder,dust:false,grain:false,soil:true,relief:true)),
    ("terrain-atmosphere", PilotShaderSources.Terrain(folder,dust:false,grain:false,atmosphere:true)),
    ("terrain-relief-atmosphere", PilotShaderSources.Terrain(folder,dust:false,grain:true,soil:true,relief:true,atmosphere:true)),
    ("ingenuity-vertex", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"ingenuity.vert"),ShaderKind.VertexShader)),
    ("ingenuity-detailed", PilotShaderSources.IngenuityFragment(folder,probeLayer:null,detailedEnvironment:true)),
    ("ingenuity-probe10", PilotShaderSources.IngenuityFragment(folder,probeLayer:10,detailedEnvironment:false)),
    ("ingenuity-scene", PilotShaderSources.IngenuityFragment(folder,probeLayer:null,detailedEnvironment:true,sceneEnvironment:true)),
    ("moon-vertex", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"moon.vert"),ShaderKind.VertexShader)),
    ("moon-fragment", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"moon.frag"),ShaderKind.FragmentShader)),
    ("moon-shape-vertex", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"moon-shape.vert"),ShaderKind.VertexShader)),
    ("moon-shape-fragment", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"moon-shape.frag"),ShaderKind.FragmentShader)),
    ("solar-disc-vertex", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"solar-disc.vert"),ShaderKind.VertexShader)),
    ("solar-disc-fragment", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"solar-disc.frag"),ShaderKind.FragmentShader)),
];
Check("all optional Jezero shader variants compile without a GPU",pilotBinaries.All(x=>x.Bytes.Length>20&&BitConverter.ToUInt32(x.Bytes)==0x07230203),$"{pilotBinaries.Length} shader variants");


if (Environment.GetEnvironmentVariable("PLANETARY_SHADER_DIGESTS") == "1")
    foreach (var variant in pilotBinaries)
        Console.WriteLine($"SHA256 {variant.Name} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(variant.Bytes))}");

var air = new SpirvInterface(PilotShaderSources.Terrain(folder,dust:false,grain:false,atmosphere:true));
air.TerrainFragment("v");
air.PushLayout();
Check("the atmosphere uses the same inputs, shadow map and push constants",true,"nothing added to the contract with C#");

MarsCloudCheck.Run(folder, Check);
DustDevilCheck.Run(folder, Check);
SolarDiscCheck.Run(folder, Check);

Check("unconfigured Jezero source is valid GLSL", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"jezero-look.frag"),ShaderKind.FragmentShader).Length > 20,"no template substitution");
var ingenuityPath = PilotShaderSources.PathOf(folder,"ingenuity.frag");
Check("unconfigured Ingenuity source is valid GLSL", ShaderSources.Compile(ingenuityPath,ShaderKind.FragmentShader).Length > 20, "no template substitution");
if (Environment.GetEnvironmentVariable("PLANETARY_GLSL_BASELINE") is { } baselineFile)
{
    var baselineSource=File.ReadAllText(baselineFile);
    int variants=0, same=0;
    foreach(int? layer in new int?[]{null,0,3,10,15})
    foreach(var detailed in new[]{false,true})
    foreach(var scene in new[]{false,true})
    {
        var old=ShaderSources.Compile(ingenuityPath,ShaderKind.FragmentShader,_=>baselineSource
            .Replace("@LAYER@",layer is int id?FormattableString.Invariant($"{id}.0"):"material",StringComparison.Ordinal)
            .Replace("@PROBE@",layer is null?"false":"true",StringComparison.Ordinal)
            .Replace("@ENVIRONMENT@",detailed?"true":"false",StringComparison.Ordinal)
            .Replace("@SCENE_ENVIRONMENT@",scene?"true":"false",StringComparison.Ordinal));
        var @new=PilotShaderSources.IngenuityFragment(folder,layer,detailed,scene);
        variants++; if(old.AsSpan().SequenceEqual(@new))same++;
    }
    Check("Ingenuity macro variants preserve SPIR-V bytes",same==variants,$"{same}/{variants} identical");
}

var pebbles = PebbleLayout.Build(out var closestDraw, stocky: true);
Check("the relief pebbles are the same draw on the CPU and the GPU", pebbles.Count > 0 && closestDraw > 2e-5f, $"{pebbles.Count} pebbles, closest draw {closestDraw:E1} from going the other way");

// Broken copies, in a folder of their own.
var copy = Directory.CreateTempSubdirectory("planetary-shaders-");
try
{
    foreach (var file in Directory.GetFiles(folder))
    {
        File.Copy(file, Path.Combine(copy.FullName, Path.GetFileName(file)));
    }

    Refused("a syntax error in terrain.frag", "terrain.frag", "float sky = 0.5 + 0.5 * n.y;", "float sky = 0.5 + ;", ShaderKind.FragmentShader);
    Refused("an unknown name in terrain.vert", "terrain.vert", "outColor = inColor;", "outColor = inColour;", ShaderKind.VertexShader);
    Refused("a broken shared declaration, named in the included file", "terrain-contract.glsl", "vec2 Viewport;", "vec2 Viewport; vex2 typo;", ShaderKind.FragmentShader, compiled: "terrain.frag");

    RejectsDrift("terrain.frag", "location = VARYING_POSITION", "location = 4", "terrain.frag", s => s.TerrainFragment(), "Input inPos");
    RejectsDrift("terrain-contract.glsl", "#define SHADOW_MAP_BINDING 0", "#define SHADOW_MAP_BINDING 1", "terrain.frag", s => s.TerrainFragment(), "shadowMap set/binding");
    RejectsDrift("terrain-contract.glsl", "layout(offset = 112) vec2 Viewport;", "layout(offset = 120) vec2 Viewport;", "terrain.frag", s => s.PushLayout(), "Push member 4 byte offset");

    File.Delete(Path.Combine(copy.FullName, "terrain-contract.glsl"));
    var missing = Error(() => ShaderSources.Compile(Path.Combine(copy.FullName, "shadow.vert"), ShaderKind.VertexShader));
    Check("a missing include is refused", missing?.Contains("terrain-contract.glsl", StringComparison.Ordinal) == true, missing?.Split('\n')[0] ?? "accepted");
    // Restore the generated include before checking the other dependency on its own.
    File.Copy(Path.Combine(folder, "terrain-contract.glsl"), Path.Combine(copy.FullName, "terrain-contract.glsl"));
    File.Delete(Path.Combine(copy.FullName, "terrain-label.glsl"));
    var missingLabelRule = Error(() => ShaderSources.LoadTerrain(copy.FullName));
    Check("a missing shared label rule is refused",
        missingLabelRule?.Contains("terrain-label.glsl", StringComparison.Ordinal) == true,
        missingLabelRule?.Split('\n')[0] ?? "accepted");

    var absent = Error(() => ShaderSources.LoadTerrain(Path.Combine(copy.FullName, "nowhere")));
    Check("a missing file is refused with its path", absent?.Contains("terrain.vert", StringComparison.Ordinal) == true, absent ?? "accepted");
}
finally
{
    copy.Delete(recursive: true);
}

// Replaces one line of a copied file, then expects the compiler to name that file and line.
void Refused(string name, string file, string line, string broken, ShaderKind kind, string? compiled = null)
{
    var path = Path.Combine(copy.FullName, file);
    var original = File.ReadAllText(path);
    var lines = original.Split('\n');
    var number = Array.FindIndex(lines, l => l.Contains(line, StringComparison.Ordinal)) + 1;
    Check($"{file} has the line to break", number > 0, line);
    File.WriteAllText(path, original.Replace(line, broken, StringComparison.Ordinal));
    var message = Error(() => ShaderSources.Compile(Path.Combine(copy.FullName, compiled ?? file), kind));
    File.WriteAllText(path, original);
    Check($"{name} is refused at {file}:{number}", message?.Contains($"{file}:{number}: error", StringComparison.Ordinal) == true, message?.Split('\n')[0] ?? "accepted");
}

// A valid shader can still disagree with the host or the previous stage.
void RejectsDrift(string file, string before, string after, string shader, Action<SpirvInterface> check, string expected)
{
    var path = Path.Combine(copy.FullName, file);
    var source = File.ReadAllText(path);
    if (!source.Contains(before, StringComparison.Ordinal))
        throw new InvalidOperationException($"Missing test anchor in {file}: {before}");
    try
    {
        File.WriteAllText(path, source.Replace(before, after, StringComparison.Ordinal));
        var validSpirv = ShaderSources.Compile(Path.Combine(copy.FullName, shader), ShaderKind.FragmentShader);
        var failure = Error(() => check(new SpirvInterface(validSpirv)));
        Check($"valid GLSL with contract drift is refused ({file})", failure?.Contains(expected, StringComparison.Ordinal) == true, failure ?? "accepted");
    }
    finally
    {
        File.WriteAllText(path, source);
    }
}


static string? Error(Action compile)
{
    try
    {
        compile();
        return null;
    }
    catch (InvalidDataException e)
    {
        return e.Message;
    }
}

static void Check(string name, bool ok, string state)
{
    if (!ok)
    {
        throw new InvalidOperationException($"{name}: got {state}");
    }

    Console.WriteLine($"PASS {name}: {state}");
}

// Compiles the app's GLSL files without a window or GPU, checks the vertex layout the shaders read, and makes sure a
// broken file is refused with its path and line. Run from the repository root:
//   dotnet run --project experiments/shader-check
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

if(args is ["--gust-only"]) { DustDevilCheck.GustOnly(ShaderSources.Folder,Check); return; }
if(args is ["--slang-terrain"]){SlangTerrainCheck.Run(ShaderSources.Folder,null,null,null,Check);return;}
if(args is ["--slang-terrain",var slangc,var slangSources,var slangContract]){SlangTerrainCheck.Run(ShaderSources.Folder,slangc,slangSources,slangContract,Check);return;}
if(args is ["--rock-indirect-only"]){RockIndirectShaderCheck.Run(ShaderSources.Folder,Check);return;}
var folder = Path.GetFullPath(args.Length > 0 ? args[0] : ShaderSources.Folder);

var shaders = ShaderSources.LoadTerrain(folder);
MonocycleShaderCheck.Run(folder,Check);
HdrShaderCheck.Run(folder,Check);
RockIndirectShaderCheck.Run(folder,Check);

foreach(var isVertex in new[]{true,false})
{
    var fictional=FictionalRobotMaterialShaders.Compile(folder,isVertex);
    new SpirvInterface(fictional).FictionalRobotMaterial(isVertex);
    Check("Blender material shader "+(isVertex?"vertex":"fragment")+" SPIR-V/ABI",true,$"{fictional.Length} bytes, existing 36-byte vertex + local vec3, unchanged push contract");
}
var moonDetailCode=PilotShaderSources.MoonSurfaceFragment(folder);
Check("local moon surface detail shader compiles",moonDetailCode.Length>20&&BitConverter.ToUInt32(moonDetailCode)==0x07230203,$"{moonDetailCode.Length} bytes");
if (SlangTerrainCheck.Available(folder)) SlangTerrainCheck.Run(folder,null,null,null,Check); // only in a build given slangc
foreach (var (name, spirv) in new[] { ("terrain.vert", shaders.Vertex), ("terrain.frag", shaders.Fragment), ("shadow.vert", shaders.Shadow) })
{
    Check($"{name} compiles to SPIR-V", spirv.Length > 20 && BitConverter.ToUInt32(spirv) == 0x07230203, $"{spirv.Length} bytes");
}

GeologyPocketMaterialCheck.Run(folder,Check);
RotorExposureCheck.Run(Check);
foreach(var lean in new[]{false,true})
{
    var rotorVertex = PilotShaderSources.FlightVertex(folder,"rotor-exposure.vert",lean);
    Check($"rotor exposure vertex pose lean={lean} compiles",rotorVertex.Length>20 && BitConverter.ToUInt32(rotorVertex)==0x07230203,$"{rotorVertex.Length} bytes");
}
foreach(var name in new[]{"rotor-exposure.vert","rotor-exposure.frag"})
{
    var binary=ShaderSources.Compile(PilotShaderSources.PathOf(folder,name),name.EndsWith(".vert")?ShaderKind.VertexShader:ShaderKind.FragmentShader);
    Check(name+" compiles",binary.Length>20 && BitConverter.ToUInt32(binary)==0x07230203,$"{binary.Length} bytes");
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
Check("compiled push layouts match C#", true, $"matrix, light array, viewport, rock tone gain and total size: {System.Runtime.InteropServices.Marshal.SizeOf<TerrainPush>()} of {SpirvInterface.GuaranteedPushBytes} bytes");

foreach (var (name, shadowPass) in new[] { ("flight.vert", false), ("flight-shadow.vert", true) })
{
    var binary = ShaderSources.Compile(PilotShaderSources.PathOf(folder, name), ShaderKind.VertexShader);
    new SpirvInterface(binary).FlightVertex(shadowPass);
    Check($"{name}: per-instance float4 input and unchanged terrain push ABI", true, $"{binary.Length} bytes");
}
var flightMaterial=ShaderSources.Compile(PilotShaderSources.PathOf(folder,"flight-material.vert"),ShaderKind.VertexShader);
new SpirvInterface(flightMaterial).MaterialFlightVertex();
Check("material flight vertex uses source material ports and exact shadow pose ABI",true,$"{flightMaterial.Length} bytes");
foreach (var (name,shadowPass) in new[]{("flight.vert",false),("flight-shadow.vert",true),("flight-material.vert",false)})
{
    var normal=ShaderSources.Compile(PilotShaderSources.PathOf(folder,name),ShaderKind.VertexShader);
    var off=PilotShaderSources.FlightVertex(folder,name,false);
    var on=PilotShaderSources.FlightVertex(folder,name,true);
    Check($"{name}: lean off bytes identical, lean on separate instance quaternion",normal.SequenceEqual(off)&&!on.SequenceEqual(off),"opt-in no default change");
    if(name=="flight-material.vert")new SpirvInterface(on).MaterialFlightVertex(lean:true);
    else new SpirvInterface(on).FlightVertex(shadowPass,lean:true);
    Check($"{name}: lean input location 4 vec4 and same push layout",true,$"{on.Length} bytes");
}
// An otherwise valid shader no longer matches the native instance attribute when the pose slot moves.
var poseInclude = File.ReadAllText(PilotShaderSources.PathOf(folder, "flight-pose.glsl"));
var flightDrift = Error(() => new SpirvInterface(ShaderSources.Compile(
    PilotShaderSources.PathOf(folder, "flight.vert"), ShaderKind.VertexShader,
    s => s.Replace("#include \"flight-pose.glsl\"", poseInclude.Replace("location = 3", "location = 4")))).FlightVertex(false));
Check("moving a flight pose input is refused by the interface check", flightDrift?.Contains("flightPositionAngle") == true, flightDrift ?? "accepted");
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
    ("space-sky-vertex", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"space-sky.vert"),ShaderKind.VertexShader)),
    ("mars-disc-fragment", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"mars-disk.frag"),ShaderKind.FragmentShader)),
    ("space-stars-fragment", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"space-stars.frag"),ShaderKind.FragmentShader)),
];
Check("all optional Jezero shader variants compile without a GPU",pilotBinaries.All(x=>x.Bytes.Length>20&&BitConverter.ToUInt32(x.Bytes)==0x07230203),$"{pilotBinaries.Length} shader variants");

var spaceSky=new SpirvInterface(pilotBinaries.Single(x=>x.Name=="space-sky-vertex").Bytes);
var spaceMars=new SpirvInterface(pilotBinaries.Single(x=>x.Name=="mars-disc-fragment").Bytes);
var spaceStars=new SpirvInterface(pilotBinaries.Single(x=>x.Name=="space-stars-fragment").Bytes);
spaceSky.PushLayout();spaceMars.PushLayout();
Check("space sky and Mars disk use the existing push ABI and real texture sampler",spaceMars.ReadsSampler("skyTexture")&&spaceStars.ReadsSampler("skyTexture"),"no new push constants or shadow map");


if (Environment.GetEnvironmentVariable("PLANETARY_SHADER_DIGESTS") == "1")
    foreach (var variant in pilotBinaries)
        Console.WriteLine($"SHA256 {variant.Name} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(variant.Bytes))}");

var air = new SpirvInterface(PilotShaderSources.Terrain(folder,dust:false,grain:false,atmosphere:true));
air.TerrainFragment("v");
air.PushLayout();
Check("the atmosphere uses the same inputs, shadow map and push constants",true,"nothing added to the contract with C#");

RockToneCheck.Run(folder, Check);
ScopeFootprintCheck.Run(folder, Check);
ScopeRegolithCheck.Run(folder, Check);
DirectionalSoilCheck.Run(folder, Check);
WeatherMotionCheck.Run(folder, Check);
MarsCloudCheck.Run(folder, Check);
DustDevilCheck.Run(folder, Check);
SolarDiscCheck.Run(folder, Check);
WheelPbrCheck.Run(folder,Check);
BodyPbrCheck.Run(folder,Check);
var metalBeauty=PilotShaderSources.IngenuityFragment(folder,null,true,true,bodyMaterials:true);
var metalIds=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,metalIds:true);
var metalValues=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,materialProbe:true);
var metalInterface=new SpirvInterface(metalBeauty);metalInterface.RobotMaterial(false);metalInterface.PushLayout();
Check("constant metal uses shared PBR, actual environment and geometric normals",metalInterface.ReadsSampler("environmentMap")&&metalInterface.ReadsSampler("baseColorMap")&&metalInterface.ReadsSampler("roughMetalMap")&&!metalInterface.ReadsSampler("normalMap"),"compiled sampler contract");
Check("metal beauty, ID and value probes are distinct",!metalBeauty.SequenceEqual(metalIds)&&!metalBeauty.SequenceEqual(metalValues)&&!metalIds.SequenceEqual(metalValues),"three compiled modules");
var foilBeauty=PilotShaderSources.IngenuityFragment(folder,null,true,true,bodyMaterials:true,foilMaterials:true);
var foilIds=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,metalIds:true,foilMaterials:true);
var foilValues=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,materialProbe:true,foilMaterials:true);
var foilInterface=new SpirvInterface(foilBeauty);foilInterface.RobotMaterial(false);foilInterface.PushLayout();
Check("Foil-only beauty loads the source normal map, constants do not",foilInterface.ReadsSampler("normalMap")&&!metalInterface.ReadsSampler("normalMap"),"compiled material sampler contract");
Check("Foil beauty and its ID/value probes differ",!foilBeauty.SequenceEqual(foilIds)&&!foilBeauty.SequenceEqual(foilValues)&&!foilIds.SequenceEqual(foilValues),"18 layers remain distinct");
RoverMetalSkyCheck.Run(folder,Check);
var foilMath=new SpirvMath(foilBeauty);
Check("Normal map restricted to source foil/krinkle layers 15..17",Enumerable.Range(0,20).All(i=>Math.Abs(foilMath.Call("sourceFoilNormalWeight",[i])[0]-(i is >=15 and <18?1f:0f))<1e-6),"20 compiled selector samples");

Check("unconfigured Jezero source is valid GLSL", ShaderSources.Compile(PilotShaderSources.PathOf(folder,"jezero-look.frag"),ShaderKind.FragmentShader).Length > 20,"no template substitution");
var ingenuityPath = PilotShaderSources.PathOf(folder,"ingenuity.frag");
// Compare exact modules against the prior macro-based source, not the older @LAYER@ template.
if(Environment.GetEnvironmentVariable("PLANETARY_FOIL_GLSL_BASELINE") is { } foilBaseline)
{
    var oldSource=File.ReadAllText(foilBaseline);
    int same=0,total=0;
    foreach(var (name,defines,actual) in new (string,string,byte[])[] {
        ("metal", "#define ROVER_BODY_MATERIALS\n",metalBeauty),
        ("metal ids", "#define ROVER_BODY_MATERIALS\n#define ROVER_METAL_IDS\n",metalIds),
        ("metal values", "#define ROVER_BODY_MATERIALS\n",metalValues),
        ("body", "#define ROVER_BODY_MATERIALS\n",PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true)),
        ("body ids", "#define ROVER_BODY_MATERIALS\n#define ROVER_BODY_IDS\n",PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,bodyIds:true)),
        ("wheel", "#define ROVER_WHEEL_MATERIALS\n",PilotShaderSources.IngenuityFragment(folder,null,false,true,wheelMaterials:true)),
        ("wheel ids", "#define ROVER_WHEEL_MATERIALS\n#define ROVER_WHEEL_IDS\n",PilotShaderSources.IngenuityFragment(folder,null,false,true,wheelMaterials:true,wheelIds:true)),
        ("Ingenuity", "",PilotShaderSources.IngenuityFragment(folder,null,true,true)) })
    {
        var header="#define INGENUITY_LAYER material\n#define INGENUITY_PROBE "+(name=="metal values"?"true":"false")+
            "\n#define INGENUITY_ENVIRONMENT "+(name is "metal" or "Ingenuity"?"true":"false")+"\n#define INGENUITY_SCENE_ENVIRONMENT true\n"+defines;
        var previous=ShaderSources.Compile(ingenuityPath,ShaderKind.FragmentShader,_=>oldSource.Insert(oldSource.IndexOf('\n')+1,header));
        total++;if(previous.SequenceEqual(actual))same++;
        Check($"Previous {name} SPIR-V bit identical",previous.SequenceEqual(actual),$"{previous.Length} bytes");
    }
    Check("No foil option preserves previous material shaders",same==total,$"{same}/{total} modules identical");
}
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
    RejectsDrift("terrain-contract.glsl", "layout(offset = 120) float RockToneGain;", "layout(offset = 124) float RockToneGain;", "terrain.frag", s => s.PushLayout(), "Push member 5 byte offset");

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

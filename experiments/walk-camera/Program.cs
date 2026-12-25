// Deterministic checks of the walking camera, without a window.
// Usage: dotnet run --project experiments/walk-camera [-- data/cache/jezero-landing.json [data/cache/jezero-landing-south.json]]
//        dotnet run --project experiments/walk-camera -- --moons <measured shapes folder> <native patch folder> [tiles]
// With a terrain tile, it also walks to that tile's four edges. With its southern neighbor too, it walks across the
// join and back, and tries neighbors that must be refused.
// With --moons, it compares the moons' ground with a projection of the same shapes made apart from the app.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json;
using PlanetaryExpeditions;

if(args is ["--monocycle-hill-check",_,_,_]){MonocycleHillCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--monocycle-offroad-check",_,_,_,_]){MonocycleOffroadCheck.Run(Check,args[1],args[2],args[3],args[4]);return;}
if(args is ["--monocycle-pilot-check",_,_,_]){MonocyclePilotCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--monocycle-check",_,_,_,_]){MonocycleCheck.Run(Check,args[1],args[2],args[3],args[4]);return;}
if(args is ["--regional-expedition-check",_]){RegionalExpeditionCheck.Run(Check,args[1]);return;}
if(args is ["--rock-indirect-check"]){RockIndirectCheck.Synthetic(Check);return;}
if(args is ["--rock-indirect-check",_]){RockIndirectCheck.Run(Check,args[1]);return;}
if(args is ["--sleek-snake",_]){SleekSnakeCheck.Run(Check,args[1]);return;}
if(args is ["--fictional-robots",_]){FictionalRobotsCheck.Run(Check,args[1]);return;}
if(args is ["--dust-moon-check",_,_,_]){DustDevilGroundCheck.Run(Check);DustDevilGroundCheck.RunMoonCompatibility(Check,args[1],args[2],args[3]);return;}
if(args is ["--geology-moon-compat",_,_]){GeologyMoonCompatibilityCheck.Run(Check,args[1],args[2]);return;}
if(args is ["--geology-integration",_] or ["--geology-integration",_,_]){GeologyIntegrationCheck.Run(Check,args[1],args.ElementAtOrDefault(2));return;}
if(args is ["--drone-traverse-check",_,_]){DroneTraverseCheck.Run(Check,args[1],args[2]);return;}
if(args is ["--flight-camera-ease",_,_]){FlightCameraEaseCheck.Run(Check,args[1],args[2]);return;}
if(args is ["--cast-mission-listen",_,_,_,_]){CastMissionCheck.Listen(args[1],args[2],args[3],args[4]);return;}
if(args is ["--moon-sky-check",_,_]){MoonSkyMissionCheck.Run(Check,args[1],args[2]);return;}
if(args is ["--world-mailbox-check",_,_,_]){WorldMailboxCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--space-sky-check",_,_,_]){SpaceSkyCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--flight-pulse-evidence",_]){FlightPulseEvidenceCheck.Run(Check,args[1]);return;}
if(args is ["--scope-mailbox-check",_,_,_]){ScopeMailboxCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--sol91-check",_,_,_]){Sol91Check.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--jezero-traverse-check",_,_,_,_]){JezeroTraverseCheck.Run(Check,args[1],args[2],args[3],args[4]);return;}
if(args is ["--robot-mailbox-listen",_,_,_]){RobotMailboxCheck.Listen(args[1],args[2],args[3]);return;}
if(args is ["--robot-mailbox-check",_,_,_]){RobotMailboxCheck.Run(Check,args[1],args[2],args[3]);return;}
if(args is ["--live-cinema-check",_,_,_,_]){LiveCinemaCheck.Run(Check,args[1],args[2],args[3],args[4]);return;}
if(args is ["--mailbox-listen",_,_]){SceneMailboxCheck.Listen(args[1],args[2]);return;}
if(args is ["--mailbox-check",_] or ["--mailbox-check",_,_])
{
    SceneMailboxCheck.Run(Check,args[1],args.ElementAtOrDefault(2));return;
}

if (args.Length > 0 && args[0] is "--survey" or "--survey-selftest" or "--survey-plan") { SectorSurvey.RunCli(args); return; }

if (args is ["--close-rock-detail"] or ["--close-rock-detail", _])
{
    CloseRockDetailCheck.Run(Check, args.Length == 2 ? args[1] : null);
    return;
}
if (args is ["--natural-rock-flanks"] or ["--natural-rock-flanks", _])
{
    NaturalRockFlankCheck.Run(Check, args.Length == 2 ? args[1] : null);
    return;
}

if(args is ["--wheel-pbr",_,_,_])
{
    WheelPbrGeometryCheck.Run(args[1],args[2],args[3],Check);
    return;
}
if (args is ["--flight-pbr", _, _])
{
    var stage = TerrainTile.Load(args[2]).GroundLevelStage();
    var robot = new RobotPilot(args[1], stage);
    var flat = robot.FlightLocalParts();
    var material = robot.FlightMaterialParts(args[1]);
    Check("3 nonempty original flight parts", flat.Length == 3 && material.Length == 3 && flat.Zip(material).All(pair=>pair.First.Length>0&&pair.First.Length==pair.Second.Length), string.Join(",",flat.Select(x=>x.Length)));
    Check("position and normal exactly preserved in all material parts", flat.Zip(material).All(pair=>pair.First.Zip(pair.Second).All(v=>v.First.Position==v.Second.Position&&v.First.Normal==v.Second.Normal)), $"{flat.Sum(x=>x.Length)} vertices");
    var layers = material.SelectMany(part=>part).Select(v=>(int)v.Color.Z).Distinct().Order().ToArray();
    Check("actual source layers, no swatch", layers.SequenceEqual(Enumerable.Range(0,10)), string.Join(",",layers));
    Check("source solar-panel, foil and rotor layers exist", layers.Contains(7)&&layers.Contains(9)&&material.Skip(1).SelectMany(part=>part).Any(v=>v.Color.Z==6), "chopper_sp, foil_silver, blades");
    var repeat = robot.FlightMaterialParts(args[1]);
    Check("material replay deterministic", material.Zip(repeat).All(pair=>pair.First.SequenceEqual(pair.Second)), "identical local source UVs and poses");
    var scratch=Directory.CreateTempSubdirectory("planetary-flight-pbr-").FullName;
    try
    {
        foreach(var file in Directory.GetFiles(args[1],"ingenuity-pbr-*.f32").Append(Path.Combine(args[1],"ingenuity-materials.json")))
            File.Copy(file,Path.Combine(scratch,Path.GetFileName(file)));
        var part=Path.Combine(scratch,"ingenuity-pbr-body.f32");
        var bytes=File.ReadAllBytes(part);
        void Refuse(string name)
        {
            var rejected=false;
            try { _=robot.FlightMaterialParts(scratch); } catch(InvalidDataException) { rejected=true; }
            Check(name,rejected,"source stream mutation");
        }
        var changed=bytes.ToArray();
        BitConverter.GetBytes(10f).CopyTo(changed,8*sizeof(float)); // rejected diagnostic swatch
        File.WriteAllBytes(part,changed);
        Refuse("refuse diagnostic material layer in flight");
        changed=bytes.ToArray();
        BitConverter.GetBytes(BitConverter.ToSingle(bytes)+1f).CopyTo(changed,0);
        File.WriteAllBytes(part,changed);
        Refuse("refuse changed source geometry");
    }
    finally { Directory.Delete(scratch,true); } // the new scratch directory only
    return;
}
if (args is ["--rover", _, _])
{
    RoverDriveCheck.Run(args[1], args[2], Check); // <robot assets folder> <terrain tile json>
    return;
}
if(args is ["--metal-pbr",_,_,_])
{
    MetalPbrGeometryCheck.Run(args[1],args[2],args[3],Check);
    return;
}
if (args is ["--telescope-replay"] or ["--telescope-replay", _, _])
{
    TelescopeReplayCheck.Run(Check, args.ElementAtOrDefault(1), args.ElementAtOrDefault(2)); // [<robot assets folder> <terrain tile json>]
    return;
}
if(args is ["--body-pbr",_,_,_])
{
    BodyPbrGeometryCheck.Run(args[1],args[2],args[3],Check);
    return;
}

if(args is ["--moon-surface",_]){MoonSurfaceCheck.Run(args[1],Check);return;}
if(args is ["--moon-survey-shading",_]){MoonSurveyNormalsCheck.Run(args[1],Check);return;}

// Fast CPU witness: synthetic ridge, and optionally the actual Deimos shape cache. Never opens a window.
if (args is ["--deimos-normals"] or ["--deimos-normals", _])
{
    DeimosNormalsCheck.Run(Check, args.Length == 2 ? args[1] : null);
    return;
}

if (args is ["--coupon"] or ["--coupon", _] or ["--coupon", _, _] or ["--coupon", _, _, _])
{
    // The source folder, then the folder with its stereo points, then a new folder for the mask and meshes.
    Sol3CouponCheck.Run(Check, args.Length >= 2 ? args[1] : null, args.Length >= 3 ? args[2] : null, args.Length == 4 ? args[3] : null);
    return;
}

if (args is ["--margin"] or ["--margin", _, _, _])
{
    MarginCheck.Run(Check, args.Length >= 4 ? args[1] : null, args.Length >= 4 ? args[2] : null, args.Length >= 4 ? args[3] : null);
    return;
}

if (args is ["--beauty"] or ["--beauty", _, _, _])
{
    BeautyCheck.Run(Check, args.Length >= 4 ? args[1] : null, args.Length >= 4 ? args[2] : null, args.Length >= 4 ? args[3] : null);
    return;
}

if (args is ["--sector"] or ["--sector", _, _, _] or ["--sector", _, _, _, _])
{
    // The Sol 3 tile folder, the folder with its stereo points, the HiRISE tile, then a file for the contact receipt.
    SectorCheck.Run(Check, args.Length >= 4 ? args[1] : null, args.Length >= 4 ? args[2] : null, args.Length >= 4 ? args[3] : null, args.Length == 5 ? args[4] : null);
    return;
}

if (args is ["--ridge"] or ["--ridge", _] or ["--ridge", _, _])
{
    RidgePatchCheck.Run(Check, args.Length >= 2 ? args[1] : null, args.Length == 3 ? args[2] : null);
    return;
}
if (args is ["--weathered-sides"])
{
    CheckWeatheredSlabSides();
    return;
}
if (args is ["--nonradial-caps"])
{
    CheckNonRadialCaps();
    return;
}
if (args is ["--rock-faces"])
{
    CheckSol4FracturedFaces();
    return;
}
// Export only on explicit request; ordinary CI is unchanged. A receipt is written after rock checks complete.
string? observationPath = null;
RockGeometryObservations? observations = null;
if (args is ["--rock-observations", var path, ..])
{
    observationPath = Path.GetFullPath(path);
    if (File.Exists(observationPath)) throw new IOException("Refusing to overwrite rock observations.");
    observations = new RockGeometryObservations();
    args = args[2..];
}

const float Frame = 1 / 60f;
const float Tolerance = 0.01f;

// A 40 m square of sloping ground with a 4 m hole in its data, 5 to 9 m north of the start.
static float? Ground(float east, float north) =>
    MathF.Abs(east) > 20 || MathF.Abs(north) > 20 || (MathF.Abs(east) < 2 && north is > 5 and < 9) ? null : 0.1f * east;

static Stage Facing(float east, float north, Func<float, float, float?>? ground) => new(
    "check",
    Eye: Geometry.World(0, 0, WalkCamera.EyeHeight),
    Target: Geometry.World(east, north, WalkCamera.EyeHeight - 0.3f),
    ViewDistance: 100,
    ShadowCenter: Vector3.Zero,
    ShadowRadius: 10,
    BuildMesh: _ => new([]),
    ground);

static WalkCamera Walked(Stage stage, int forward, int right, float seconds, bool fast = false)
{
    var camera = new WalkCamera(stage);
    for (var i = 0; i < (int)MathF.Round(seconds / Frame); i++)
    {
        camera.Walk(forward, right, Frame, fast);
    }

    return camera;
}

var north = Facing(0, 10, Ground);
var east = Facing(10, 0, Ground);
var northEast = Facing(10, 10, Ground);

// Where one second of walking, at 3 m/s, ends: metres east and north. The eye stays 2 m above the ground there.
CheckPlace("forward, facing north", Walked(north, 1, 0, 1), 0, 3);
CheckPlace("back, facing north", Walked(north, -1, 0, 1), 0, -3);
CheckPlace("right, facing north", Walked(north, 0, 1, 1), 3, 0);
CheckPlace("left, facing north", Walked(north, 0, -1, 1), -3, 0);
CheckPlace("forward, facing east", Walked(east, 1, 0, 1), 3, 0);
CheckPlace("right, facing east", Walked(east, 0, 1, 1), 0, -3);
CheckPlace("forward and right is no faster", Walked(north, 1, 1, 1), 2.121f, 2.121f);
CheckPlace("fast", Walked(north, 1, 0, 0.25f, fast: true), 0, 3);
CheckPlace("stops before missing data", Walked(north, 1, 0, 5), 0, 5, within: 0.06f);
CheckPlace("stops at the edge", Walked(east, 1, 0, 30), 20, 0, within: 0.06f);
CheckPlace("slides along the edge", Walked(Facing(10, 1, Ground), 1, 0, 30), 20, 8.95f, within: 0.2f);
CheckPlace("slides into the corner", Walked(northEast, 1, 0, 30), 20, 20, within: 0.06f);

var stalled = new WalkCamera(north);
stalled.Walk(1, 0, seconds: 10, fast: true);
CheckPlace("a 10 s stall is not a leap", stalled, 0, 1.2f);

var looking = new WalkCamera(north);
looking.Look(MathF.PI / 2, 0);
looking.Walk(1, 0, 0.1f);
CheckPlace("walks where it looks", looking, 0.3f, 0);
looking.Look(0, 10);
Check("looking up stops at 85 degrees", MathF.Abs(looking.Direction.Y - MathF.Sin(85 * MathF.PI / 180)) < 1e-4f, $"{looking.Direction}");
looking.Walk(1, 0, 0.1f);
CheckPlace("looking up walks level and as fast", looking, 0.6f, 0);
looking.Reset();
Check("reset restores the exact view", looking.Eye == north.Eye && looking.Target == north.Target, $"{looking.Eye} {looking.Target}");

var view = Facing(0, 10, ground: null);
var still = Walked(view, 1, 1, 1);
still.Look(1, 1);
Check("a stage without ground stays fixed", still.Eye == view.Eye && still.Target == view.Target, $"{still.Eye}");

CheckNeighborLifetime();
CheckEmptyNeighbor();
CheckFractalSeeds();
RockGeometryObservations.CheckContract(Check);
PebbleShapeCheck.Run(Check, observations);
PebbleVolumeCheck.Run(Check, observations);
if (observationPath is not null) observations!.Save(observationPath);
PebbleLodCheck.Run(Check);
CloseRockDetailCheck.Run(Check,null);
CheckSol4Foreground();
CheckSol4FracturedFaces();
CheckNonRadialCaps();
CheckWeatheredSlabSides();
TelescopeReplayCheck.Run(Check);
DustDevilGroundCheck.Run(Check);
MoonGroundCheck.Run(Check);
DeimosNormalsCheck.Run(Check);
MoonRegolithCheck.Run(Check);
if (args is ["--moons", var shapes, var native, ..])
{
    MoonGroundCheck.RunMeasured(shapes, native, Check);
    MoonRegolithCheck.RunMeasured(shapes, Check);    args = args[3..];
}

static void CheckSol4Foreground()
{
    static float? Slope(float east, float north) => 0.05f * east - 0.03f * north;
    static List<Vertex> Build(bool sol4)
    {
        var built = new List<Vertex>();
        ClusteredRocks.AddTo(built, Slope, sol4);
        return built;
    }

    var mesh = Build(true);
    Check("sol4 foreground is deterministic", mesh.SequenceEqual(Build(true)), $"{mesh.Count / 3} triangles");
    Check("sol4 foreground differs from clustered", !mesh.SequenceEqual(Build(false)), "compared");

    // Independently compare stable piece IDs with mesh connectivity, not colour or nearest centre.
    // The first twelve are the two halves of six slabs; the next twenty-four are cobbles.
    var spans = new List<ClusteredRocks.RockPieceRange>();
    var withRanges = new List<Vertex>();
    ClusteredRocks.AddTo(withRanges, Slope, sol4: true, pieceRanges: spans);
    Check("sol4 identity collection changes no vertex", mesh.SequenceEqual(withRanges), $"{withRanges.Count} vertices");
    Check("sol4 piece IDs are unique and cover fixed placements",
        spans.Select(r => r.Id).SequenceEqual(Enumerable.Range(1,36)), $"{spans.Count} pieces");
    Check("sol4 spans partition the large-piece prefix on triangle boundaries",
        spans.Count == 36 && spans[0].FirstVertex == 0 &&
        spans.All(r => r.VertexCount > 0 && r.VertexCount % 3 == 0 && r.FirstVertex % 3 == 0) &&
        spans.Zip(spans.Skip(1)).All(p => p.First.FirstVertex + p.First.VertexCount == p.Second.FirstVertex) &&
        spans[^1].FirstVertex + spans[^1].VertexCount < mesh.Count, "terrain and gravel not tagged");
    var offsetMesh = new List<Vertex> { default, default, default };
    var offsetSpans = new List<ClusteredRocks.RockPieceRange>();
    ClusteredRocks.AddTo(offsetMesh, Slope, sol4: true, pieceRanges: offsetSpans);
    Check("sol4 piece identity survives a different buffer offset",
        offsetMesh.Skip(3).SequenceEqual(mesh) &&
        offsetSpans.SequenceEqual(spans.Select(r => r with { FirstVertex = r.FirstVertex + 3 })), "same IDs, shifted ranges");

    var idMesh = offsetMesh.ToList();
    RockPieceIdMask.Apply(idMesh, offsetSpans);
    var firstUnassigned = offsetSpans[^1].FirstVertex+offsetSpans[^1].VertexCount;
    Check("piece ID mask changes only fixed range colours",
        idMesh.Take(3).SequenceEqual(offsetMesh.Take(3)) &&
        idMesh.Skip(firstUnassigned).SequenceEqual(offsetMesh.Skip(firstUnassigned)) &&
        idMesh.Zip(offsetMesh).All(p=>p.First.Position==p.Second.Position && p.First.Normal==p.Second.Normal) &&
        offsetSpans.All(r=>idMesh.Skip(r.FirstVertex).Take(r.VertexCount).All(v=>v.Color==new Vector3(-2,r.Id,-2))),
        $"{offsetSpans.Count} encoded ranges");
    var duplicate = offsetSpans.ToArray();
    duplicate[1] = duplicate[1] with { Id=duplicate[0].Id };
    var unchanged = offsetMesh.ToList();
    bool refused = false;
    try { RockPieceIdMask.Apply(unchanged,duplicate); }
    catch(InvalidDataException) { refused=true; }
    Check("piece ID mask rejects duplicate before writing any colour",refused && unchanged.SequenceEqual(offsetMesh),"duplicate");
    // A stone is a set of triangles that share corners. Each must reach below the ground.
    var parent = new Dictionary<Vector3, Vector3>();
    Vector3 Root(Vector3 p)
    {
        while (parent[p] != p) p = parent[p];
        return p;
    }

    foreach (var vertex in mesh) parent.TryAdd(vertex.Position, vertex.Position);
    for (var i = 0; i < mesh.Count; i += 3)
        for (var j = 1; j < 3; j++)
            parent[Root(mesh[i + j].Position)] = Root(mesh[i].Position);

    var stones = parent.Keys.GroupBy(Root).ToList();
    var roots = spans.Select(r => mesh.Skip(r.FirstVertex).Take(r.VertexCount).Select(v => Root(v.Position)).Distinct().ToArray()).ToArray();
    Check("sol4 every labelled piece matches one independent connected component",
        roots.All(r => r.Length == 1) && roots.Select(r => r[0]).Distinct().Count() == spans.Count &&
        spans.Zip(roots).All(p => stones.Single(s => s.Key == p.Second[0]).Count() ==
            mesh.Skip(p.First.FirstVertex).Take(p.First.VertexCount).Select(v => v.Position).Distinct().Count()),
        $"{roots.Length} connected components");
    var floating = stones.Count(stone => stone.All(p => p.Y >= Slope(p.X, -p.Z)!.Value));
    Check("every sol4 stone reaches into the ground", stones.Count > 30 && floating == 0, $"{stones.Count} stones, {floating} floating");
}

static void CheckSol4FracturedFaces()
{
    static float? Ground(float east, float north) => .05f*east-.03f*north;
    static (List<Vertex> Mesh, List<ClusteredRocks.RockPieceRange> Pieces) Build(bool fractured)
    {
        var mesh = new List<Vertex>();
        var pieces = new List<ClusteredRocks.RockPieceRange>();
        ClusteredRocks.AddTo(mesh, Ground, sol4:true, pieceRanges:pieces, fracturedFaces:fractured);
        return (mesh,pieces);
    }
    var a = Build(false);
    var b = Build(true);
    var repeat = Build(true);
    Check("fractured faces repeat exactly", b.Mesh.SequenceEqual(repeat.Mesh) && b.Pieces.SequenceEqual(repeat.Pieces), $"{b.Mesh.Count/3} triangles");
    Check("fractured faces preserve all fixed rock IDs", a.Pieces.Select(p=>p.Id).SequenceEqual(b.Pieces.Select(p=>p.Id)), $"{b.Pieces.Count} rocks");
    Check("fractured faces preserve gravel exactly", a.Mesh.Skip(a.Pieces[^1].FirstVertex+a.Pieces[^1].VertexCount).SequenceEqual(
        b.Mesh.Skip(b.Pieces[^1].FirstVertex+b.Pieces[^1].VertexCount)), "untouched chips");
    var changes = 0;
    var extra = 0;
    foreach (var (before,after) in a.Pieces.Zip(b.Pieces))
    {
        var av = a.Mesh.GetRange(before.FirstVertex,before.VertexCount);
        var bv = b.Mesh.GetRange(after.FirstVertex,after.VertexCount);
        // The legacy cap is one triangle per 15 vertices; the four side triangles are exact.
        var count = av.Count/15;
        if (av.Count%15 != 0 || bv.Count != count*21) throw new Exception("Unexpected fracture topology");
        for (var i=0;i<count;i++)
        {
            if (!av.Skip(i*15).Take(12).SequenceEqual(bv.Skip(i*21).Take(12)))
                throw new Exception("Fracture changed the existing side mesh");
            var oldNormal = av[i*15+12].Normal;
            if (bv.Skip(i*21+12).Take(9).Any(v => Vector3.Dot(v.Normal,oldNormal)<.99f)) changes++;
        }
        extra += (bv.Count-av.Count)/3;
        // The new interior vertices stay inside the original horizontal bounds and below its peak.
        var bounds = new Vector3(av.Max(v=>v.Position.X),av.Max(v=>v.Position.Y),av.Max(v=>v.Position.Z));
        var lower = new Vector3(av.Min(v=>v.Position.X),av.Min(v=>v.Position.Y),av.Min(v=>v.Position.Z));
        if (bv.Any(v=> v.Position.X<lower.X-1e-5f || v.Position.X>bounds.X+1e-5f ||
                v.Position.Z<lower.Z-1e-5f || v.Position.Z>bounds.Z+1e-5f ||
                v.Position.Y<lower.Y-1e-5f || v.Position.Y>bounds.Y+1e-5f))
            throw new Exception("Fracture exceeded piece bounds");
        for(var i=0;i<bv.Count;i+=3)
        {
            var cross=Vector3.Cross(bv[i+1].Position-bv[i].Position,bv[i+2].Position-bv[i].Position);
            if(!float.IsFinite(cross.LengthSquared()) || cross.LengthSquared()<=1e-14f)
                throw new Exception("Degenerate fracture triangle");
        }
    }
    Check("fractured faces preserve sides and bounds while creating new normals", changes>0 && extra>0 && extra<2000,
        $"{changes} changed cap sectors, {extra} extra triangles");
}

static void CheckNonRadialCaps()
{
    static float? Ground(float east,float north) => .05f*east-.03f*north;
    static (List<Vertex> Mesh,List<ClusteredRocks.RockPieceRange> Ranges) Build(ClusteredRocks.CapStyle style)
    {
        var mesh = new List<Vertex>();
        var ranges = new List<ClusteredRocks.RockPieceRange>();
        ClusteredRocks.AddTo(mesh,Ground,sol4:true,pieceRanges:ranges,capStyle:style);
        return (mesh,ranges);
    }
    var a = Build(ClusteredRocks.CapStyle.MatchedFan);
    var b = Build(ClusteredRocks.CapStyle.NonRadial);
    var replay = Build(ClusteredRocks.CapStyle.NonRadial);
    Check("nonradial caps deterministic", b.Mesh.SequenceEqual(replay.Mesh) && b.Ranges.SequenceEqual(replay.Ranges), $"{b.Mesh.Count/3} triangles");
    Check("nonradial caps preserve IDs and gravel",
        a.Ranges.Select(r=>r.Id).SequenceEqual(b.Ranges.Select(r=>r.Id)) &&
        a.Mesh.Skip(a.Ranges[^1].FirstVertex+a.Ranges[^1].VertexCount).SequenceEqual(
        b.Mesh.Skip(b.Ranges[^1].FirstVertex+b.Ranges[^1].VertexCount)), $"{b.Ranges.Count} pieces");
    var totalExtra = 0;
    var changed = 0;
    foreach(var (ar,br) in a.Ranges.Zip(b.Ranges))
    {
        var av = a.Mesh.GetRange(ar.FirstVertex,ar.VertexCount);
        var bv = b.Mesh.GetRange(br.FirstVertex,br.VertexCount);
        var count = av.Count/15;
        if(av.Count%15!=0) throw new Exception("Unexpected matched fan topology");
        if(!av.Take(12*count).SequenceEqual(bv.Take(12*count))) throw new Exception("A side triangle changed");
        var ac = av.Skip(12*count).ToArray();
        var bc = bv.Skip(12*count).ToArray();
        if(ac.Select(v=>v.Color).Distinct().Count()!=1 || bc.Any(v=>v.Color!=ac[0].Color))
            throw new Exception("A cap colour changed");
        if(!Boundary(ac).SetEquals(Boundary(bc))) throw new Exception("Cap boundary mismatch");
        var oldArea = Area(ac);
        var newArea = Area(bc);
        if(Math.Abs(oldArea-newArea)>Math.Max(1e-8,oldArea*1e-5)) throw new Exception($"Cap area {oldArea} != {newArea}");
        if(bc.Max(v=>v.Position.Y)>av.Max(v=>v.Position.Y)+1e-5f || bc.Min(v=>v.Position.Y)<av.Min(v=>v.Position.Y)-1e-5f)
            throw new Exception("Cap height exceeded original bound");
        var normals = ac.Select(v=>v.Normal).ToArray();
        changed += bc.Chunk(3).Count(t=>normals.All(n=>Vector3.Dot(n,t[0].Normal)<.99f));
        totalExtra += (bv.Count-av.Count)/3;
    }
    Check("nonradial caps preserve side, boundary, projected area and material",
        changed>0 && totalExtra<2000, $"{changed} new-normal triangles, {totalExtra} net extra triangles");

    static double Area(Vertex[] mesh)
    {
        double area=0;
        foreach(var t in mesh.Chunk(3))
        {
            var cross=Vector3.Cross(t[1].Position-t[0].Position,t[2].Position-t[0].Position);
            if(!float.IsFinite(cross.LengthSquared()) || MathF.Abs(cross.Y)<1e-10f)
                throw new Exception("Degenerate cap triangle");
            area+=Math.Abs(cross.Y)*.5;
        }
        return area;
    }

    static HashSet<(Vector3,Vector3)> Boundary(Vertex[] mesh)
    {
        var edges = new Dictionary<(Vector3,Vector3),int>();
        foreach(var t in mesh.Chunk(3))
            for(var i=0;i<3;i++)
            {
                var x=t[i].Position;
                var y=t[(i+1)%3].Position;
                var order=(x.X,x.Y,x.Z).CompareTo((y.X,y.Y,y.Z));
                var key=order<0?(x,y):(y,x);
                edges[key]=edges.GetValueOrDefault(key)+1;
            }
        if(edges.Values.Any(n=>n>2))throw new Exception("Nonmanifold cap");
        return edges.Where(p=>p.Value==1).Select(p=>p.Key).ToHashSet();
    }
}

static void CheckWeatheredSlabSides()
{
    static float? Ground(float e,float n)=>.05f*e-.03f*n;
    static (List<Vertex> Mesh,List<ClusteredRocks.RockPieceRange> Ranges) Build(ClusteredRocks.CapStyle cap,bool slopes)
    {
        var mesh=new List<Vertex>();
        var ids=new List<ClusteredRocks.RockPieceRange>();
        ClusteredRocks.AddTo(mesh,Ground,sol4:true,pieceRanges:ids,capStyle:cap,weatheredSides:slopes);
        return (mesh,ids);
    }
    var fan=Build(ClusteredRocks.CapStyle.MatchedFan,false);
    var a=Build(ClusteredRocks.CapStyle.NonRadial,false);
    var b=Build(ClusteredRocks.CapStyle.NonRadial,true);
    var replay=Build(ClusteredRocks.CapStyle.NonRadial,true);
    Check("weathered sides repeat exactly", b.Mesh.SequenceEqual(replay.Mesh)&&b.Ranges.SequenceEqual(replay.Ranges), $"{b.Mesh.Count/3} triangles");
    Check("weathered sides preserve all fixed identities", a.Ranges.Select(r=>r.Id).SequenceEqual(b.Ranges.Select(r=>r.Id)), $"{b.Ranges.Count} pieces");
    Check("weathered sides leave all cobbles and gravel byte-identical",
        a.Mesh.Skip(a.Ranges[12].FirstVertex).SequenceEqual(b.Mesh.Skip(b.Ranges[12].FirstVertex)), "only twelve slab halves");
    double oldSlope=0,newSlope=0,oldArea=0,newArea=0;
    var changed=0;
    for(var j=0;j<12;j++)
    {
        var ar=a.Ranges[j]; var br=b.Ranges[j];
        var av=a.Mesh.GetRange(ar.FirstVertex,ar.VertexCount);
        var bv=b.Mesh.GetRange(br.FirstVertex,br.VertexCount);
        var sectors=fan.Ranges[j].VertexCount/15;
        var sideCount=sectors*12;
        if(!av.Take(sideCount).Select(v=>v.Color).SequenceEqual(bv.Take(sideCount).Select(v=>v.Color)) ||
           bv.Skip(sideCount).Any(v=>v.Color!=av[sideCount].Color))
            throw new Exception("Side or cap material changed");
        for(var i=0;i<sectors;i++)
        {
            foreach(var k in new[]{0,1,3})
                if(av[i*12+k].Position!=bv[i*12+k].Position)throw new Exception("Buried perimeter changed");
            if(!av.Skip(i*12).Take(12).SequenceEqual(bv.Skip(i*12).Take(12)))changed++;
        }
        foreach(var t in av.Take(sideCount).Chunk(3)) Observe(t,ref oldSlope,ref oldArea);
        foreach(var t in bv.Take(sideCount).Chunk(3)) Observe(t,ref newSlope,ref newArea);
        foreach(var t in bv.Chunk(3))
        {
            var cross=Vector3.Cross(t[1].Position-t[0].Position,t[2].Position-t[0].Position);
            if(!float.IsFinite(cross.LengthSquared()) || cross.LengthSquared()<=1e-14f)throw new Exception("Degenerate eroded face");
        }
        // An entire rock's boundary is its unclosed buried ring; no new holes or nonmanifold edges.
        if(!Boundary(av).SetEquals(Boundary(bv)))throw new Exception("Eroded shell boundary changed");
        if(bv.Max(v=>v.Position.X)!=av.Max(v=>v.Position.X)||bv.Min(v=>v.Position.X)!=av.Min(v=>v.Position.X)||
           bv.Max(v=>v.Position.Z)!=av.Max(v=>v.Position.Z)||bv.Min(v=>v.Position.Z)!=av.Min(v=>v.Position.Z))
            throw new Exception("Slab footprint bounds changed");
    }
    Check("weathered sides incline more without changing buried footprints or materials",
        changed>0 && newSlope/newArea-oldSlope/oldArea>.10 && Math.Abs(b.Mesh.Count-a.Mesh.Count)/3<600,
        $"{changed} side sectors, area-weighted abs Ny {oldSlope/oldArea:F3} -> {newSlope/newArea:F3}, triangle delta {(b.Mesh.Count-a.Mesh.Count)/3}");
    static void Observe(Vertex[] t,ref double slope,ref double area)
    {
        var c=Vector3.Cross(t[1].Position-t[0].Position,t[2].Position-t[0].Position);
        slope+=Math.Abs(c.Y); area+=c.Length();
    }
    static HashSet<(Vector3,Vector3)> Boundary(List<Vertex> mesh)
    {
        var edges=new Dictionary<(Vector3,Vector3),int>();
        foreach(var t in mesh.Chunk(3))
            for(var i=0;i<3;i++)
            {
                var x=t[i].Position; var y=t[(i+1)%3].Position;
                var key=(x.X,x.Y,x.Z).CompareTo((y.X,y.Y,y.Z))<0?(x,y):(y,x);
                edges[key]=edges.GetValueOrDefault(key)+1;
            }
        if(edges.Values.Any(n=>n>2))throw new Exception("Nonmanifold eroded shell");
        return edges.Where(p=>p.Value==1).Select(p=>p.Key).ToHashSet();
    }
}

static void CheckFractalSeeds()
{
    Vector2[] outline = [new(-1,-1), new(1,-1), new(1,1), new(-1,1)];
    var seed = FractalSlabOutline.PieceSeed(1729, slabIndex: 0, part: 0);
    var contours = FractalSlabOutline.Build(outline, seed);
    Check("same fractal seed gives the same outline",
        contours.Length > outline.Length && contours.SequenceEqual(FractalSlabOutline.Build(outline, seed)),
        $"{contours.Length} vertices");
    var other = FractalSlabOutline.PieceSeed(1729, slabIndex: 0, part: 1);
    Check("different slab pieces have different seeded outlines",
        seed != other && !contours.SequenceEqual(FractalSlabOutline.Build(outline, other)), $"{seed}, {other}");
}

if (args.Length > 0)
{
    var stage = TerrainTile.Load(args[0]).GroundLevelStage();
    DustDevilGroundCheck.RunMeasured(stage.Ground!, Check);
    foreach (var (name, turn) in new[] { ("ahead", 0f), ("right", MathF.PI / 2), ("behind", MathF.PI), ("left", -MathF.PI / 2) })
    {
        var camera = new WalkCamera(stage);
        camera.Look(turn, 0);
        for (var i = 0; i < 60 * 120; i++)
        {
            camera.Walk(1, 0, Frame, fast: true);
        }

        var ground = stage.Ground!(camera.Eye.X, -camera.Eye.Z);
        var far = MathF.Max(MathF.Abs(camera.Eye.X), MathF.Abs(camera.Eye.Z));
        Check($"tile edge, {name}", far > 240 && ground is { } g && MathF.Abs(camera.Eye.Y - g - WalkCamera.EyeHeight) < 1e-4f, $"{camera.Eye}");
    }
}

if (args.Length > 1)
{
    const float join = -254.5134f; // metres north of the landing reference
    var landing = TerrainTile.Load(args[0]);
    var alone = landing.GroundLevelStage();
    var joined = landing.JoinedTo(TerrainTile.Load(args[1]));
    var both = joined.Extend(alone);

    var camera = new WalkCamera(alone);
    camera.Look(-15 * MathF.PI / 180, 0); // due south
    WalkAhead(camera, 60);
    Check("alone, stops at the edge", -camera.Eye.Z is > join and < join + 0.2f, $"{camera.Eye}");
    var (eye, target) = (camera.Eye, camera.Target);
    camera.Ground = both.Ground;
    Check("the new ground moves nothing", camera.Eye == eye && camera.Target == target, $"{camera.Eye}");
    var rise = WalkAhead(camera, 1);
    Check("joined, walks on without a jump", -camera.Eye.Z < join - 11 && rise < 0.1f, $"{camera.Eye}, at most {rise:F3} m up or down in a frame");
    camera.Look(MathF.PI, 0);
    WalkAhead(camera, 2);
    Check("and comes back", -camera.Eye.Z > join + 11, $"{camera.Eye}");
    camera.Look(MathF.PI, 0);
    WalkAhead(camera, 60);
    Check("stops at the neighbor's far edge", -camera.Eye.Z is > join - 511.01f and < join - 510.8f, $"{camera.Eye}");
    camera.Reset();
    Check("reset returns to the landing view", camera.Eye == alone.Eye && camera.Target == alone.Target, $"{camera.Eye}");

    var worst = 0f;
    for (var x = -243f; x < 241; x += 0.37f)
    {
        worst = MathF.Max(worst, MathF.Abs(alone.Ground!(x, join + 0.001f)!.Value - both.Ground!(x, join - 0.001f)!.Value));
    }

    Check("the ground is as high on both sides of the join", worst < 0.005f, $"{worst:F4} m within 2 mm");

    // Both meshes place and light the join's corners alike, once the neighbor's strip covers the loaded one.
    var mesh = joined.BuildNeighborMesh();
    var strip = mesh[..(511 * 6)];
    var rest = mesh[(511 * 6)..(511 * 12)].ToHashSet();
    var loaded = alone.BuildMesh(new(0, 0)).Vertices.Select(v => v.Position).ToHashSet();
    var shared = strip.Where(v => rest.Contains(v)).Distinct().Count();
    Check("the meshes share every corner of the join", shared == 512 && strip.All(v => loaded.Contains(v.Position)), $"{shared} corners");

    // Neighbors that are not usable. Each is a small change to the real one.
    Refused("missing", "Could not find", null);
    Refused("altered", "do not match their description", (_, samples) => samples[5000] += 1, sign: false);
    Refused("a truncated file", "do not match their description", (tile, _) => tile["rows"] = 513);
    Refused("not a number", "not numbers", (_, samples) => samples[5000] = float.NaN);
    Refused("another edge height", "edge does not match", (_, samples) => samples[200] += 0.01f);
    Refused("a missing edge sample", "edge does not match", (tile, samples) => samples[200] = (float)tile["noData"]!);
    Refused("another elevation model", "same elevation model", (tile, _) => tile["source"]!["productId"] = "OTHER");
    Refused("one row further", "whole edge", (tile, _) => tile["source"]!["firstRow"] = (int)tile["source"]!["firstRow"]! + 1);
    Refused("another datum", "local frame", (tile, _) => tile["anchor"]!["elevationMeters"] = -2570);
    Refused("moved", "local frame", (tile, _) => tile["localFrame"]!["firstPixelEast"] = 0);

    // Missing data inside a valid neighbor: the walk stops at the last measured ground.
    var hole = landing.JoinedTo(TerrainTile.Load(Changed((tile, samples) => samples.AsSpan(2 * 512, 512).Fill((float)tile["noData"]!)))).Extend(alone);
    camera = new WalkCamera(hole);
    camera.Look(-15 * MathF.PI / 180, 0);
    WalkAhead(camera, 60);
    Check("stops before the neighbor's missing data", -camera.Eye.Z is > join - 1.001f and < join - 0.8f, $"{camera.Eye}");

    foreach (var file in Directory.GetFiles(Path.GetTempPath(), "planetary-neighbor-check.*"))
    {
        File.Delete(file);
    }

    void Refused(string name, string reason, Action<JsonNode, float[]>? change, bool sign = true)
    {
        try
        {
            landing.JoinedTo(TerrainTile.Load(change is null ? Path.Combine(Path.GetTempPath(), "no-such-tile.json") : Changed(change, sign)));
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Check($"refused, {name}", e.Message.Contains(reason), e.Message);
            return;
        }

        Check($"refused, {name}", false, "accepted");
    }

    // A changed copy of the neighbor, with its checksum made right again unless told otherwise.
    string Changed(Action<JsonNode, float[]> change, bool sign = true)
    {
        var tile = JsonNode.Parse(File.ReadAllText(args[1]))!;
        var samples = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.ChangeExtension(args[1], ".f32"))).ToArray();
        change(tile, samples);
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        if (sign)
        {
            tile["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        var copy = Path.Combine(Path.GetTempPath(), "planetary-neighbor-check.json");
        File.WriteAllText(copy, tile.ToJsonString());
        File.WriteAllBytes(Path.ChangeExtension(copy, ".f32"), bytes);
        return copy;
    }
}

static void CheckNeighborLifetime()
{
    var pending = new PendingLoad<object>();
    var completed = new object();
    var fail = new InvalidOperationException("frame failed");
    var cleanupFailure = new IOException("worker failed");
    var mayComplete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var frameExiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int released = 0;
    var owningLoop = Task.Run(() =>
    {
        try
        {
            pending.RunWithDrain(
                () =>
                {
                    pending.Start(() =>
                    {
                        mayComplete.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                        return completed;
                    });
                    frameExiting.SetResult();
                    throw fail;
                },
                item =>
                {
                    if (!ReferenceEquals(item, completed))
                        throw new InvalidOperationException("Wrong resource retired.");
                    released++;
                },
                error => throw new InvalidOperationException("Unexpected cleanup error.", error));
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error, fail))
        {
            return;
        }
        throw new InvalidOperationException("The frame fault did not escape.");
    });

    frameExiting.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    Check("frame fault stays in scope while the upload owns resources", !owningLoop.IsCompleted, "worker paused");
    mayComplete.SetResult();
    owningLoop.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    Check("frame failure joins and releases the unadopted upload", released == 1 && !pending.IsPending, $"released {released}");

    pending.RunWithDrain(() =>
    {
        pending.Start(() => completed);
        object? winner = null;
        if (!SpinWait.SpinUntil(() => (winner = pending.TakeIfCompleted()) is not null, TimeSpan.FromSeconds(10)) ||
            !ReferenceEquals(winner, completed))
            throw new InvalidOperationException("No upload was adopted.");
    }, _ => released++, error => throw new InvalidOperationException("Unexpected cleanup error.", error));
    Check("adopted upload is not released twice", released == 1 && !pending.IsPending, $"released {released} once");

    Exception? reported = null;
    Exception? observed = null;
    try
    {
        pending.RunWithDrain(() =>
        {
            pending.Start(() => throw cleanupFailure);
            throw fail;
        }, _ => released++, error => reported = error);
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("worker fault cannot replace the original frame fault", ReferenceEquals(observed, fail) &&
        ReferenceEquals(reported, cleanupFailure) && !pending.IsPending, "frame fault propagated, worker fault reported");

    observed = null;
    try
    {
        pending.RunWithDrain(() =>
        {
            pending.Start(() => throw cleanupFailure);
            throw fail;
        }, _ => released++, _ => throw new IOException("stderr unavailable"));
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("secondary diagnostic failure cannot replace the frame fault",
        ReferenceEquals(observed, fail), "frame fault propagated");

    observed = null;
    try
    {
        pending.RunWithDrain(() => pending.Start(() => throw cleanupFailure), _ => released++, _ => { });
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("worker fault propagates on normal loop exit", ReferenceEquals(observed, cleanupFailure) &&
        !pending.IsPending, "worker fault propagated");
}

static void CheckEmptyNeighbor()
{
    const float noData = -9999f;
    var folder = Directory.CreateTempSubdirectory("planetary-empty-neighbor-");
    string primary = Path.Combine(folder.FullName, "primary.json");
    string empty = Path.Combine(folder.FullName, "empty.json");
    try
    {
        var primarySamples = Enumerable.Repeat(10f, 16).ToArray();
        primarySamples.AsSpan(12, 4).Fill(noData);
        Save(primary, primarySamples, firstRow: 0, firstNorth: 40);
        Save(empty, Enumerable.Repeat(noData, 16).ToArray(), firstRow: 3, firstNorth: -50);
        var firstTile = TerrainTile.Load(primary);
        var primaryStage = firstTile.GroundLevelStage();
        Check("distant mesh at stride 1 omits cells touching nodata",
            firstTile.BuildDistantMesh(1).Length == 36, "six drawable cells");
        Check("distant mesh at stride 2 takes a two-sample step",
            firstTile.BuildDistantMesh(2).Length == 6, "one drawable cell");
        var invalidStride = false;
        try { _ = firstTile.BuildDistantMesh(0); }
        catch (ArgumentOutOfRangeException) { invalidStride = true; }
        Check("distant mesh rejects zero stride", invalidStride, "invalid argument");
        var emptyMesh = false;
        try { _ = TerrainTile.Load(empty).BuildDistantMesh(1); }
        catch (InvalidDataException) { emptyMesh = true; }
        Check("distant mesh rejects an entirely missing tile", emptyMesh, "no geometry");
        var joined = firstTile.JoinedTo(TerrainTile.Load(empty));
        Exception? observed = null;
        try
        {
            _ = joined.BuildNeighborMesh();
        }
        catch (InvalidDataException error)
        {
            observed = error;
        }

        Check("fully missing neighbor is rejected before Vulkan upload",
            observed?.Message.Contains("no drawable terrain", StringComparison.Ordinal) == true &&
            primaryStage.Ground!(0, 0) == 0,
            observed?.Message ?? "empty geometry was accepted");
    }
    finally
    {
        foreach (var file in new[] { primary, empty, Path.ChangeExtension(primary, ".f32"), Path.ChangeExtension(empty, ".f32") })
            File.Delete(file);
        folder.Delete();
    }

    static void Save(string path, float[] samples, int firstRow, int firstNorth)
    {
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        File.WriteAllBytes(Path.ChangeExtension(path, ".f32"), bytes);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            columns = 4, rows = 4, noData, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            source = new { productId = "fixture", firstColumn = 0, firstRow },
            anchor = new { latitudeDeg = 0, longitudeDegEast = 0, elevationMeters = 10 },
            localFrame = new { firstPixelEast = -40, firstPixelNorth = firstNorth, eastPerColumn = 30, northPerRow = -30 }
        }));
    }
}

// Walks fast for some seconds and returns the largest height change in one frame.
static float WalkAhead(WalkCamera camera, float seconds)
{
    var most = 0f;
    for (var i = 0; i < seconds / Frame; i++)
    {
        var before = camera.Eye.Y;
        camera.Walk(1, 0, Frame, fast: true);
        most = MathF.Max(most, MathF.Abs(camera.Eye.Y - before));
    }

    return most;
}

static void CheckPlace(string name, WalkCamera camera, float east, float north, float within = Tolerance)
{
    var ground = Ground(camera.Eye.X, -camera.Eye.Z);
    var close = MathF.Abs(camera.Eye.X - east) <= within && MathF.Abs(-camera.Eye.Z - north) <= within;
    Check(name, close && ground is { } g && MathF.Abs(camera.Eye.Y - g - WalkCamera.EyeHeight) < 1e-4f, $"{camera.Eye}");
}

static void Check(string name, bool ok, string state)
{
    if (!ok)
    {
        throw new InvalidOperationException($"{name}: got {state}");
    }

    Console.WriteLine($"PASS {name}: {state}");
}

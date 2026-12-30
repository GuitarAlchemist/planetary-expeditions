// A camera-only place, without a window: what it refuses, that it offers no ground, where its camera may go, and its seams.
// Usage: dotnet run --project experiments/camera-place-check [-- PLACE.json ...]. Without a file it checks a made-up square only.
// The places on hold are known here, and only here: the app itself does not open them.
// Heights are read again here from the files, and the camera's limits are written here again, not taken from the app.
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int Side = 257;
const double Clear = 5, Top = 150, Edge = 10;
var (passed, failed) = (0, 0);
var folder = Directory.CreateTempSubdirectory("planetary-camera-place-").FullName;
try
{
    var path = Path.Combine(folder, "place.json");
    var known = MadeUp(path);
    Refusals(path, known);
    known = MadeUp(path);
    Everything("made up", path, known);
}
finally
{
    Directory.Delete(folder, true); // the new folder only
}

Check("the app opens Pangboche and nothing else", CameraPlace.Known is [{ Id: "olympus-pangboche" }], string.Join(", ", CameraPlace.Known.Select(k => k.Id)));
foreach (var file in args)
{
    ImmutableArray<CameraPlaceProfile> measured = [CameraPlaceProfile.Pangboche, CameraPlaceProfile.Hellas, CameraPlaceProfile.Argyre, CameraPlaceProfile.ArgyreFine, CameraPlaceProfile.HellasFine];
    var id = CameraPlace.LoadForChecks(file, measured).Place.Id;
    Everything(id, file, measured);
    if (id != CameraPlaceProfile.Pangboche.Id) Check($"{id}: the app refuses it, on hold", Fails(() => CameraPlace.Load(file), "knows no camera-only place"), "only the checks know it");
    Measured(file, measured.Single(k => k.Id == id), measured);
    if (measured.Single(k => k.Id == id) is { Refused.IsEmpty: false } holed) FalseHill(file, holed);
}

Console.WriteLine($"{passed} PASS, {failed} FAIL");
return failed == 0 ? 0 : 1;

void Check(string name, bool ok, string detail)
{
    (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
}

void Everything(string which, string path, ImmutableArray<CameraPlaceProfile> known)
{
    var place = CameraPlace.LoadForChecks(path, known);
    var raw = new Raw(path);
    NoGround(which, place);
    Relief(which, place, raw);
    Seams(which, place, raw);
    Camera(which, place, raw);
}

void NoGround(string which, CameraPlace place)
{
    var stage = place.Stage();
    var walker = new WalkCamera(stage);
    walker.Walk(1, 0, 1, fast: true);
    walker.Settle(1);
    var hopped = walker.Hop();
    Check($"{which}: the stage has no ground and nobody walks or hops on it", stage.Ground is null && stage.Contact is null && !walker.CanWalk && !hopped && walker.Eye == stage.Eye, "the walking camera stays where it is");
    Check($"{which}: it is its own place, not Jezero", Math.Abs(place.Place.Anchor.Longitude - 77.4508) > 10 && !stage.Title.Contains("Jezero", StringComparison.OrdinalIgnoreCase) && stage.Title.Contains("camera only", StringComparison.Ordinal), stage.Title);
}

void Relief(string which, CameraPlace place, Raw raw)
{
    var mesh = place.BuildSquare().Vertices;
    var worst = 0.0;
    foreach (var v in mesh)
    {
        var (c, r) = ((v.Position.X - raw.FirstEast) / raw.PerColumn, (-v.Position.Z - raw.FirstNorth) / raw.PerRow);
        worst = Math.Max(worst, Math.Max(Math.Abs(c - Math.Round(c)), Math.Max(Math.Abs(r - Math.Round(r)), Math.Abs(v.Position.Y - (raw.Tile[((int)Math.Round(r) * raw.Columns) + (int)Math.Round(c)] - raw.Elevation)))));
    }

    Check($"{which}: every drawn corner is a measured post", mesh.Length == (raw.Columns - 1) * (raw.Rows - 1) * 6 && worst < 0.01, $"{mesh.Length / 3} triangles, {worst:F4} at worst");
    Check($"{which}: normals are plain, so no shader adds grain or air", mesh.Concat(place.BuildAround()).All(v => Math.Abs(v.Normal.Length() - 1) < 1e-3), "length 1");
    var at = place.Elevation(0, 0, raw.Tile[(raw.AnchorRow * raw.Columns) + raw.AnchorColumn] - raw.Elevation);
    Check($"{which}: heights are given above the areoid", Math.Abs(at - raw.Elevation) < 0.02 && place.Elevation(10_000, 0, 0) - raw.Elevation is > 14 and < 15, $"{at:F2} m at the anchor, and the plane leaves the sphere by {place.Elevation(10_000, 0, 0) - raw.Elevation:F1} m after 10 km");

    // A post far from all those around it is no mountain: it is a hole in the source that was blended in.
    foreach (var (up, posts, step) in raw.Levels)
    {
        var most = 0.0;
        for (var r = 1; r < posts - 1; r++)
        {
            for (var c = 1; c < posts - 1; c++)
            {
                var (low, high) = (double.MaxValue, double.MinValue);
                for (var k = 0; k < 9; k++) if (k != 4) (low, high) = (Math.Min(low, up[((r - 1 + (k / 3)) * posts) + c - 1 + (k % 3)]), Math.Max(high, up[((r - 1 + (k / 3)) * posts) + c - 1 + (k % 3)]));
                var here = up[(r * posts) + c];
                most = Math.Max(most, Math.Max(low - here, here - high));
            }
        }

        // A grid of 2 m shows single blocks of a broken cliff: there, 2 m is allowed. A hole blended in stands far more out.
        Check($"{which}: no lone spike in the grid of {step} m", most < Math.Max(0.5 * step, 2), $"the loneliest post is {most:F1} m past its eight neighbours");
    }
}

void Seams(string which, CameraPlace place, Raw raw)
{
    // Every edge of the scenery belongs to two triangles, except along the outside and around the hole under the square.
    var mesh = place.BuildAround();
    var edges = new Dictionary<(Vector3, Vector3), int>(mesh.Length);
    for (var i = 0; i < mesh.Length; i += 3)
    {
        for (var k = 0; k < 3; k++)
        {
            var (a, b) = (mesh[i + k].Position, mesh[i + ((k + 1) % 3)].Position);
            var key = (a.X, a.Z, a.Y).CompareTo((b.X, b.Z, b.Y)) < 0 ? (a, b) : (b, a);
            CollectionsMarshal.GetValueRefOrAddDefault(edges, key, out _)++;
        }
    }

    var (_, outerPosts, outerStep) = raw.Levels[^1];
    var outer = (outerPosts - 1) / 2 * outerStep;
    var (open, triple, overlap) = (0, 0, double.MaxValue);
    foreach (var ((a, b), count) in edges)
    {
        if (count > 2) triple++;
        if (count != 1 || (Outside(a) && Outside(b))) continue;
        var inside = Math.Min(Math.Min(a.X - place.West, place.East - a.X), Math.Min(-a.Z - place.South, place.North + a.Z));
        if (inside > 0) overlap = Math.Min(overlap, inside);
        else open++;
    }

    Check($"{which}: no crack in the scenery around", open == 0 && triple == 0, $"{edges.Count} edges, {open} open, {triple} shared by more than two triangles");
    Check($"{which}: the scenery reaches under the square", overlap >= raw.Levels[0].Step && overlap < 1e6, $"at least {overlap:F0} m");
    bool Outside(Vector3 p) => Math.Abs(Math.Abs(p.X) - outer) < 0.01 || Math.Abs(Math.Abs(p.Z) - outer) < 0.01;
}

void Camera(string which, CameraPlace place, Raw raw)
{
    var camera = new PlaceCamera(place);
    var start = (camera.Eye, camera.Direction);
    var random = new Random(4);
    var (steps, moved, stops, lowest, nearest, highest) = (0, 0.0, 0, double.MaxValue, double.MaxValue, double.MinValue);
    var clean = true;
    for (var trip = 0; trip < 240; trip++)
    {
        camera.Reset();
        camera.Turn(trip * 0.7f, 0);
        var (forward, right, up) = (1, random.Next(-1, 2), random.Next(-1, 2));
        for (var i = 0; i < 400; i++, steps++)
        {
            if (i % 60 == 59) (forward, right, up) = (random.Next(-1, 2), random.Next(-1, 2), random.Next(-1, 2));
            camera.Turn((random.NextSingle() - 0.5f) * 0.2f, (random.NextSingle() - 0.5f) * 0.2f);
            var from = camera.Eye;
            camera.Move(forward, right, up, trip % 5 == 0 ? 30 : 1 / 24f, fast: trip % 2 == 0); // some frames stall for half a minute
            var (east, north) = ((double)camera.Eye.X, (double)-camera.Eye.Z);
            var step = Vector3.Distance(from, camera.Eye);
            moved += step;
            stops += camera.Stopped ? 1 : 0;
            lowest = Math.Min(lowest, camera.Eye.Y - raw.Drawn(east, north));
            highest = Math.Max(highest, camera.Eye.Y);
            nearest = Math.Min(nearest, Math.Min(Math.Min(east - raw.West, raw.East - east), Math.Min(north - raw.South, raw.North - north)));
            clean &= step < 4.01 && camera.Direction.Length() is > 0.999f and < 1.001f;
        }
    }

    Check($"{which}: the camera never leaves the measured square", nearest >= Edge - 0.01, $"{steps} moves, {moved / 1000:F1} km, never closer than {nearest:F1} m to its end");
    Check($"{which}: it never comes near the relief", lowest >= Clear - 0.02, $"{lowest:F2} m at the lowest, {stops} moves stopped");
    Check($"{which}: it never climbs past the ceiling", highest <= Top + 0.001, $"{highest:F1} m at the highest");
    Check($"{which}: a stalled frame is no leap", clean, "4 m in one move at most");

    // It does not follow the relief: a level move stays level.
    camera.Reset();
    for (var i = 0; i < 100; i++) camera.Move(0, 0, 1, 0.1f);
    var level = camera.Eye.Y;
    for (var i = 0; i < 200; i++) camera.Move(1, 0, 0, 0.1f);
    Check($"{which}: it flies level and does not follow the relief", camera.Eye.Y == level && Vector3.Distance(camera.Eye, start.Eye) > 100, $"{level:F1} m before and after {Vector3.Distance(camera.Eye with { Y = 0 }, start.Eye with { Y = 0 }):F0} m");
    foreach (var (name, bearing) in new[] { ("north", 0f), ("east", 90f), ("south", 180f), ("west", 270f) })
    {
        camera.Reset();
        for (var i = 0; i < 400; i++) camera.Move(0, 0, 1, 0.1f);
        camera.Turn(float.DegreesToRadians(bearing) - MathF.Atan2(camera.Direction.X, -camera.Direction.Z), 0);
        for (var i = 0; i < 2000; i++) camera.Move(1, 0, 0, 0.1f);
        var end = bearing switch { 0 => raw.North + camera.Eye.Z, 90 => raw.East - camera.Eye.X, 180 => -camera.Eye.Z - raw.South, _ => camera.Eye.X - raw.West };
        Check($"{which}: the {name} side stops it at 10 m and says so", end is >= Edge - 0.01 and < Edge + 1.01 && camera.Stopped, $"{end:F2} m from the end");
    }

    camera.Reset();
    Check($"{which}: it starts again exactly where it began", (camera.Eye, camera.Direction) == start && !camera.Stopped, $"{camera.AboveRelief:F1} m above the relief");
}

void Refusals(string path, ImmutableArray<CameraPlaceProfile> known)
{
    var good = known[0];
    Files(path, good);

    // Files changed and signed again in the profile: only what they say can refuse them now.
    Said("another name", path, o => o["id"] = "olympus-summit", "another place");
    Said("a place that says it can be walked", path, o => o["access"] = "walk", "not a camera-only place");
    Said("a square that says it can be walked", Tile(), o => o["access"] = "walk", "not a camera-only place");
    Said("the format of a walk", path, o => o["schema"] = "planetary.olympus-foot.v1", "not a camera-only place");
    Said("another sphere", path, o => o["radius"] = 3389500, "another sphere");
    Said("a missing grid", path, o => o["levels"]!.AsArray().RemoveAt(2), "a grid is missing");
    Said("two grids swapped", path, o => { var l = o["levels"]!.AsArray(); var first = l[0]!; l.RemoveAt(0); l.Insert(1, first); }, "is not the grid described");
    Said("a grid stretched", path, o => o["levels"]![1]!["postMeters"] = 200, "is not the grid described");
    Said("another mask", path, o => o["levels"]![1]!["sourceSha256"] = new string('0', 64), "is not the mask described");
    Said("a grid from another folder", path, o => o["levels"]![0]!["file"] = "../a.f32", "is not the grid described");
    Said("a square from another folder", path, o => o["tile"] = "../square.json", "another place");
    Said("another opening", path, o => o["opening"]!["upMeters"] = 200, "another opening");
    Said("an opening nobody described", path, o => o.AsObject().Remove("opening"), "knows no such opening");
    Said("another anchor", Tile(), o => o["anchor"]!["latitudeDeg"] = 18.4447, "another anchor");
    Said("another height for the anchor", Tile(), o => o["anchor"]!["elevationMeters"] = 20000, "another anchor");
    Said("another product", Tile(), o => o["source"]!["productId"] = "JEZ_any", "another product");
    Said("another window of the product", Tile(), o => o["source"]!["firstColumn"] = 1, "another product or another window");
    Said("a square with holes", Tile(), o => o["noDataPixels"] = 1, "another square");
    Said("a square that is not square", Tile(), o => (o["columns"], o["rows"]) = (Side * Side, 1), "another square");
    Said("another frame", Tile(), o => o["localFrame"]!["eastPerColumn"] = 1, "another frame");

    // Profile and description changed together, so that they agree: only the shape of a place can refuse them.
    Both("posts as far apart east as north", p => p with { EastPerColumn = 1 }, Tile(), o => o["localFrame"]!["eastPerColumn"] = 1, "not north up");
    Both("rows going north", p => p with { NorthPerRow = 1 }, Tile(), o => o["localFrame"]!["northPerRow"] = 1, "not north up");
    Both("a square moved a metre", p => p with { FirstNorth = p.FirstNorth + 1 }, Tile(), o => o["localFrame"]!["firstPixelNorth"] = (Side / 2) + 1, "anchor is not at zero");
    Both("an opening away from its post", p => p with { OpeningNorth = 5 }, path, o => o["opening"]!["northMeters"] = 5, "not over its post");
    Both("an opening outside the square", p => p with { OpeningRow = Side }, path, o => o["opening"]!["postRow"] = Side, "not over its post");
    Both("another height under the opening", p => p with { OpeningReliefElevation = 990 }, path, o => o["opening"]!["reliefElevationMeters"] = 990, "do not fit the anchor or the opening");
    Both("grids that do not end on each other", p => p with { Around = p.Around.SetItem(1, p.Around[1] with { PostMeters = 90 }) }, path, o => o["levels"]![1]!["postMeters"] = 90, "does not end on the posts");
    Both("a grid of another size", p => p with { Around = p.Around.SetItem(2, p.Around[2] with { Posts = 7 }) }, path, o => o["levels"]![2]!["posts"] = 7, "another size");
    Both("an opening that faces nowhere", p => p with { OpeningColumn = Side / 2, OpeningRow = Side / 2, OpeningEast = 0, OpeningNorth = 0, OpeningReliefElevation = 1000, Bearing = float.NaN }, path, o => o.AsObject().Remove("opening"), "no opening view");
    foreach (var (name, up) in new[] { ("at the 2 m of a walker", 2f), ("at 5 m", 5f), ("at 200 m", 200f) })
    {
        Both($"an opening {name}", p => p with { StartUp = up }, path, o => o["opening"]!["upMeters"] = up, "open air");
    }

    // What the place refuses of its product. First the files alone, then the profile with them.
    JsonNode Area(JsonNode o) => o["sources"]!["refused"]![0]!;
    Said("a description silent on what is refused", path, o => o.AsObject().Remove("sources"), "does not say the same of what is refused");
    Said("a misspelt field for it", path, o => { var r = o["sources"]!["refused"]!.DeepClone(); o["sources"] = new JsonObject { ["refuses"] = r }; }, "does not say the same of what is refused");
    Said("an empty list of refused areas", path, o => o["sources"]!["refused"] = new JsonArray(), "does not say the same of what is refused");
    Said("null in place of the list", path, o => o["sources"]!["refused"] = null, "does not say the same of what is refused");
    Said("a second refused area nobody knows", path, o => o["sources"]!["refused"]!.AsArray().Add(Area(o).DeepClone()), "does not say the same of what is refused");
    foreach (var key in new[] { "productId", "firstRow", "lastRow", "firstColumn", "lastColumn", "posts", "reason" }) Said($"a refused area without its {key}", path, o => Area(o).AsObject().Remove(key), "cannot be read");
    Said("a field nobody knows in a refused area", path, o => Area(o)["except"] = 1, "cannot be read");
    Said("a refused area moved", path, o => Area(o)["firstRow"] = 379, "another refused area");
    Said("a refused area of another product", path, o => Area(o)["productId"] = "JEZ_any", "another refused area");
    Said("another reason", path, o => Area(o)["reason"] = "no", "another refused area");
    Said("another count of posts", path, o => Area(o)["posts"]![1] = 2, "another refused area");
    Alone("a profile that says nothing of it", p => p with { Provenance = ProvenanceStatement.Unstated }, "does not say what of its product is refused");
    Alone("a profile whose list was never set", p => p with { Refused = default }, "does not say what of its product is refused");
    Alone("a profile that says nothing is refused, and lists an area", p => p with { Provenance = ProvenanceStatement.NothingRefused }, "contradicts itself");
    Alone("a profile that refuses, and lists nothing", p => p with { Refused = [] }, "contradicts itself");
    Alone("a profile that says nothing is refused, against its description", p => p with { Provenance = ProvenanceStatement.NothingRefused, Refused = [] }, "does not say the same of what is refused");
    Alone("a statement that does not exist", p => p with { Provenance = (ProvenanceStatement)9 }, "does not say what of its product is refused");
    Again("an area the masks meet elsewhere", a => a with { FirstRow = 460, LastRow = 478 }, "does not meet the refused area");
    Again("a wrong count, said twice", a => a with { Posts = [0, 2, 0] }, "does not meet the refused area");
    Again("an area that no grid meets", a => a with { Posts = [0, 0, 0] }, "no grid meets");
    Again("a count for two grids only", a => a with { Posts = [0, 1] }, "no grid meets");
    Again("an area without a shape", a => a with { LastRow = 377 }, "without a shape");
    Again("an area before the product", a => a with { FirstColumn = -1 }, "without a shape");
    Again("an area over the measured square", a => a with { FirstRow = 200, FirstColumn = 200 }, "lies in a refused area");
    Again("an area of another product, said twice", a => a with { Product = "JEZ_any" }, "no known product");
    Again("an area for no reason", a => a with { Reason = " " }, "for no reason");

    void Again(string name, Func<RefusedArea, RefusedArea> change, string reason)
    {
        var a = change(good.Refused[0]);
        Both(name, p => p with { Refused = [a] }, path, o => o["sources"]!["refused"]![0] = JsonSerializer.SerializeToNode(new { productId = a.Product, firstRow = a.FirstRow, lastRow = a.LastRow, firstColumn = a.FirstColumn, lastColumn = a.LastColumn, posts = a.Posts, reason = a.Reason }), reason);
    }

    void Alone(string name, Func<Draft, Draft> profile, string reason) => Check($"refuses {name}", Fails(() => CameraPlace.LoadForChecks(path, CameraPlaceProfile.Forge(profile(good.Open()))), reason), reason);

    var other = MadeUp(path, off: 0.5f);
    Check("refuses other ground signed again under the same name", Fails(() => CameraPlace.LoadForChecks(path, known), "knows no camera-only place"), $"the app keeps the SHA-256 itself: {other[0].Square.Sha256[..8]} is not {good.Square.Sha256[..8]}");
    var hole = MadeUp(path, hole: true);
    Check("refuses a grid with a hole", Fails(() => CameraPlace.LoadForChecks(path, hole), "not a number"), "NaN");
    var mask = MadeUp(path, mask: 7);
    Check("refuses a mask that says 7", Fails(() => CameraPlace.LoadForChecks(path, mask), "nobody knows"), "0 or 1 only");
    var taken = MadeUp(path, takes: true);
    Check("refuses a mask that takes a post from a refused area", Fails(() => CameraPlace.LoadForChecks(path, taken), "takes a post from a refused area"), "one post of 100 m");
    var high = MadeUp(path, wall: true);
    Check("refuses an opening view inside the relief", Fails(() => new PlaceCamera(CameraPlace.LoadForChecks(path, high)), "open air"), "a wall at the start");

    string Tile() => Path.Combine(folder, "square.json");
    void Said(string name, string file, Action<JsonNode> change, string reason) => Both(name, p => p, file, change, reason);

    void Both(string name, Func<Draft, Draft> profile, string file, Action<JsonNode> change, string reason)
    {
        var bytes = File.ReadAllBytes(file);
        var node = JsonNode.Parse(bytes)!;
        change(node);
        File.WriteAllText(file, node.ToJsonString());
        Check($"refuses {name}, unsigned", Fails(() => CameraPlace.LoadForChecks(path, known), file == path ? "knows no camera-only place" : "is not the file the app knows"), "not the bytes known");
        var p = profile(good.Open());
        p = p with { Description = Sign(p.Description, "place.json"), SquareDescription = Sign(p.SquareDescription, "square.json") };
        Check($"refuses {name}, signed again", Fails(() => new PlaceCamera(CameraPlace.LoadForChecks(path, CameraPlaceProfile.Forge(p))), reason), reason);
        File.WriteAllBytes(file, bytes);
    }

    CameraPlaceFile Sign(CameraPlaceFile f, string at)
    {
        var bytes = File.ReadAllBytes(Path.Combine(folder, at));
        return f with { Bytes = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
    }
}

// One bit in the middle of each file, each file a byte short, each file absent. Works on a copy in the temporary folder.
void Files(string path, CameraPlaceProfile place)
{
    var from = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var to = Directory.CreateDirectory(Path.Combine(folder, $"copy-{place.Id}")).FullName;
    foreach (var f in place.Files) File.Copy(Path.Combine(from, f.Name), Path.Combine(to, f.Name));
    var at = Path.Combine(to, place.Description.Name);
    foreach (var f in place.Files)
    {
        var file = Path.Combine(to, f.Name);
        var bytes = File.ReadAllBytes(file);
        var flipped = (byte[])bytes.Clone();
        flipped[bytes.Length / 2] ^= 1;
        var refused = 0;
        foreach (var wrong in new[] { flipped, bytes[..^1], null })
        {
            if (wrong is null) File.Delete(file);
            else File.WriteAllBytes(file, wrong);
            try { CameraPlace.LoadForChecks(at, [place]); }
            catch (Exception e) when (wrong is null ? e is FileNotFoundException : e is InvalidDataException) { refused++; }
            catch (Exception e) { Console.WriteLine($"  {e.GetType().Name} is no refusal: {e.Message}"); }
        }

        File.WriteAllBytes(file, bytes);
        Check($"{place.Id}: refuses {f.Name} altered, cut or absent", refused == 3, $"{refused} of 3");
    }

    Check($"{place.Id}: takes the same files whole again", CameraPlace.LoadForChecks(at, [place]).Place == place, "the refusals above came from the changes");
}

// A measured place: its files one by one, the other place's profile on them, and the grids where they share a post.
void Measured(string path, CameraPlaceProfile place, ImmutableArray<CameraPlaceProfile> all)
{
    folder = Directory.CreateTempSubdirectory("planetary-camera-place-").FullName;
    try { Files(path, place); }
    finally { Directory.Delete(folder, true); } // the new folder only
    foreach (var other in all.Where(o => o != place)) Check($"{place.Id}: is not taken for {other.Id}", Fails(() => CameraPlace.LoadForChecks(path, [other]), "knows no camera-only place") && Fails(() => CameraPlace.LoadForChecks(path, CameraPlaceProfile.Forge(other.Open() with { Description = place.Description, SquareDescription = place.SquareDescription, Square = place.Square, Around = place.Around })), "another place"), "with that profile, and with that profile naming these files");
    var stage = CameraPlace.LoadForChecks(path, [place]).Stage();
    var (east, north) = (stage.Eye.X, -stage.Eye.Z);
    var raw = new Raw(path);
    Check($"{place.Id}: opens over its own post", Math.Abs(east - (raw.FirstEast + (place.OpeningColumn * raw.PerColumn))) < 1e-4 && Math.Abs(north - (raw.FirstNorth + (place.OpeningRow * raw.PerRow))) < 1e-4, $"{east:F2} m east, {north:F2} m north of the anchor, {stage.Eye.Y - raw.Drawn(east, north):F2} m above the relief");
    var here = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var (posts, apart, worst) = (0, 0, 0f);
    for (var i = 1; i < place.Around.Length; i++)
    {
        var (g, h, a, b) = (place.Around[i - 1], place.Around[i], raw.Levels[i - 1].Up, raw.Levels[i].Up);
        var (m, n) = (File.ReadAllBytes(Path.Combine(here, g.Source.Name)), File.ReadAllBytes(Path.Combine(here, h.Source.Name)));
        var (ratio, c) = ((int)(h.PostMeters / g.PostMeters), (h.Posts - 1) / 2);
        var half = (g.Posts - 1) / 2 / ratio;
        for (var y = -half; y <= half; y++)
        {
            for (var x = -half; x <= half; x++, posts++)
            {
                var (p, q) = (((((g.Posts - 1) / 2) + (y * ratio)) * g.Posts) + ((g.Posts - 1) / 2) + (x * ratio), ((c + y) * h.Posts) + c + x);
                // A grid of 2 m reads the product's own posts; the others read means of 16 x 16 of them. So here, and only here, two true heights differ.
                var single = g.PostMeters < 5;
                if (single) worst = Math.Max(worst, Math.Abs(a[p] - b[q]));
                if ((single ? Math.Abs(a[p] - b[q]) > 6 : a[p] != b[q]) || m[p] != n[q]) apart++;
            }
        }
    }

    Check($"{place.Id}: grids and masks are the same where they share a post", apart == 0, $"{posts} shared posts, {apart} apart{(worst > 0 ? FormattableString.Invariant($"; between single posts and means of 16, {worst:F2} m at worst, 6 allowed") : "")}");
}

// The hill that is not there: counted again here by another road, held against the description of the ground set, and put back to be refused.
void FalseHill(string path, CameraPlaceProfile place)
{
    var here = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var area = place.Refused.Single();
    var tour = JsonNode.Parse(File.ReadAllText(Path.Combine(here, "argyre-galle-tour.json")))!["sources"]!["refused"]!;
    Check($"{place.Id}: refuses what the ground set refuses", (string)tour["productId"]! == area.Product && (int)tour["firstRow"]! == area.FirstRow && (int)tour["lastRow"]! == area.LastRow && (int)tour["firstColumn"]! == area.FirstColumn && (int)tour["lastColumn"]! == area.LastColumn && (string)tour["reason"]! == area.Reason, $"rows {area.FirstRow} to {area.LastRow}, columns {area.FirstColumn} to {area.LastColumn}");
    var raw = new Raw(path);
    var (lat, count, taken, first) = (place.Anchor.Latitude * Math.PI / 180, new List<int>(), 0, (Level: -1, Post: -1));
    for (var level = 0; level < raw.Levels.Length; level++)
    {
        var (up, posts, step) = raw.Levels[level];
        var mask = File.ReadAllBytes(Path.Combine(here, place.Around[level].Source.Name));
        count.Add(0);
        for (var i = 0; i < up.Length; i++)
        {
            var (e, n, r) = (((i % posts) - (posts / 2)) * step, ((posts / 2) - (i / posts)) * step, 3_396_190 + place.ElevationMeters + up[i]);
            var (arc, way) = (Math.Atan2(Math.Sqrt((e * e) + (n * n)), r), Math.Atan2(e, n)); // along the great circle that leaves the anchor this way
            var there = Math.Asin((Math.Sin(lat) * Math.Cos(arc)) + (Math.Cos(lat) * Math.Sin(arc) * Math.Cos(way)));
            var turn = Math.Atan2(Math.Sin(way) * Math.Sin(arc) * Math.Cos(lat), Math.Cos(arc) - (Math.Sin(lat) * Math.Sin(there)));
            var (row, column) = (place.FirstRow + place.AnchorRow + ((lat - there) * 3_396_190 / -place.NorthPerRow), place.FirstColumn + place.AnchorColumn + (turn * 3_396_190 / -place.NorthPerRow));
            if (row < area.FirstRow || row > area.LastRow || column < area.FirstColumn || column > area.LastColumn) continue;
            count[^1]++;
            taken += mask[i];
            if (first.Level < 0) first = (level, i);
        }
    }

    Check($"{place.Id}: the masks leave that area out", taken == 0 && count.SequenceEqual(area.Posts), $"{string.Join(", ", count)} posts, finest grid first, none from the product");
    folder = Directory.CreateTempSubdirectory("planetary-camera-place-").FullName;
    try
    {
        foreach (var f in place.Files) File.Copy(Path.Combine(here, f.Name), Path.Combine(folder, f.Name));
        var name = place.Around[first.Level].Source.Name;
        var mask = File.ReadAllBytes(Path.Combine(folder, name));
        mask[first.Post] = 1;
        File.WriteAllBytes(Path.Combine(folder, name), mask);
        var at = Path.Combine(folder, place.Description.Name);
        Check($"{place.Id}: refuses one post of the hill put back", Fails(() => CameraPlace.LoadForChecks(at, [place]), "is not the file the app knows"), "by its bytes");
        var said = JsonNode.Parse(File.ReadAllText(at))!;
        var signed = place.Around[first.Level].Source with { Sha256 = Convert.ToHexStringLower(SHA256.HashData(mask)) };
        said["levels"]![first.Level]!["sourceSha256"] = signed.Sha256;
        File.WriteAllText(at, said.ToJsonString());
        var bytes = File.ReadAllBytes(at);
        var forged = CameraPlaceProfile.Forge(place.Open() with { Description = place.Description with { Bytes = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) }, Around = place.Around.SetItem(first.Level, place.Around[first.Level] with { Source = signed }) });
        Check($"{place.Id}: refuses it signed again too", Fails(() => CameraPlace.LoadForChecks(at, [forged]), "takes a post from a refused area"), "by where it lies");
    }
    finally { Directory.Delete(folder, true); } // the new folder only

    // The air under the opening, at the camera's nine places, and lower openings refused.
    var stage = CameraPlace.LoadForChecks(path, [place]).Stage();
    var camera = new PlaceCamera(CameraPlace.LoadForChecks(path, [place]));
    var (east, north) = ((double)stage.Eye.X, (double)-stage.Eye.Z);
    var least = Enumerable.Range(0, 9).Min(i => stage.Eye.Y - raw.Drawn(east + (i == 0 ? 0 : Math.Sin(i * Math.PI / 4)), north + (i == 0 ? 0 : Math.Cos(i * Math.PI / 4))));
    var edge = Math.Min(Math.Min(east - raw.West, raw.East - east), Math.Min(north - raw.South, raw.North - north));
    Check($"{place.Id}: opens at 14 m in the open air, and not at 2 m or 5 m", camera.Free(stage.Eye) && !camera.Free(stage.Eye with { Y = stage.Eye.Y - 12 }) && !camera.Free(stage.Eye with { Y = stage.Eye.Y - 9 }), $"{least:F4} m at the least of nine places, {edge:F2} m from the side");
}

static bool Fails(Action action, string reason)
{
    try { action(); }
    catch (InvalidDataException e) { return e.Message.Contains(reason, StringComparison.Ordinal); }
    catch (Exception e) { Console.WriteLine($"  {e.GetType().Name} is no refusal: {e.Message}"); }
    return false;
}

// Rolling ground with a 12 m boulder, under a name of its own.
ImmutableArray<CameraPlaceProfile> MadeUp(string path, float off = 0, bool hole = false, bool wall = false, byte mask = 1, bool takes = false)
{
    const float Base = 1000;
    const int Far = (7 * 9) + 6; // the post of 100 m that is 200 m east and 300 m south, in a refused area of the made-up product
    const int Column = 138, Row = 118; // the opening, away from the anchor at 128, 128
    var per = Math.Cos(10.5 * Math.PI / 180); // posts are closer together eastwards at this latitude
    var (E, N) = ((Column - (Side / 2)) * per, (double)((Side / 2) - Row));
    float Up(double e, double n) => (float)((4 * Math.Sin(e / 23)) + (3 * Math.Cos(n / 17)) - 3 + (12 * Math.Exp(-(((e - 40) * (e - 40)) + ((n - 30) * (n - 30))) / 40)) + (wall ? 60 * Math.Exp(-(((e - E - 1) * (e - E - 1)) + ((n - N) * (n - N))) / 0.2) : 0));
    var square = Save("square.f32", Side, 1);
    var under = Math.Round((double)Up(E, N) + off + Base, 2);
    PinnedGrid[] around = [.. new[] { ("a", 21, 20.0), ("b", 9, 100.0), ("c", 5, 400.0) }.Select(l => new PinnedGrid(Save(l.Item1 + ".f32", l.Item2, l.Item3), Write(l.Item1 + ".u8", [.. Enumerable.Range(0, l.Item2 * l.Item2).Select(i => l.Item1 == "b" && i == Far && !takes ? (byte)0 : mask)]), l.Item2, l.Item3))];
    var tile = Write("square.json", JsonSerializer.SerializeToUtf8Bytes(new
    {
        access = "camera-only", columns = Side, rows = Side, noData = -9999f, noDataPixels = 0, sha256 = square.Sha256, source = new { productId = "MADE_UP", firstColumn = 0, firstRow = 0 },
        anchor = new { latitudeDeg = 10.5, longitudeDegEast = 200.25, elevationMeters = Base, postColumn = Side / 2, postRow = Side / 2 }, localFrame = new { firstPixelEast = -(Side / 2) * per, firstPixelNorth = Side / 2, eastPerColumn = per, northPerRow = -1 },
    }));
    var description = Write(Path.GetFileName(path), JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "planetary.camera-place.v1", id = "made-up", access = "camera-only", radius = 3396190, tile = "square.json",
        opening = new { postRow = Row, postColumn = Column, eastMeters = E, northMeters = N, reliefElevationMeters = under, upMeters = 14, bearingDeg = 90, climbDeg = -5 },
        levels = around.Select(g => new { file = g.Heights.Name, sha256 = g.Heights.Sha256, posts = g.Posts, postMeters = g.PostMeters, source = g.Source.Name, sourceSha256 = g.Source.Sha256 }),
        sources = new { refused = new[] { new { productId = "MADE_UP", firstRow = 378, lastRow = 478, firstColumn = 281, lastColumn = 382, posts = new[] { 0, 1, 0 }, reason = "made up" } } },
    }));
    return [CameraPlaceProfile.Forge(new("made-up", "MADE UP", "MADE_UP", description, tile, square, [.. around], 0, 0, Side, Side, Side / 2, Side / 2, new(10.5, 200.25), Base, -(Side / 2) * per, Side / 2, per, -1, Column, Row, E, N, under, StartUp: 14, Bearing: 90, Climb: -5, ProvenanceStatement.Refuses, [new("MADE_UP", 378, 478, 281, 382, [0, 1, 0], "made up")]))];

    CameraPlaceFile Write(string name, byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(folder, name), bytes);
        return new(name, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    CameraPlaceFile Save(string name, int posts, double step)
    {
        var values = new float[posts * posts];
        for (var i = 0; i < values.Length; i++) values[i] = Up(((i % posts) - (posts / 2)) * step * (name == "square.f32" ? per : 1), ((posts / 2) - (i / posts)) * step) + off + (name == "square.f32" ? Base : (float)step * 0.05f); // the grids disagree where they meet, as real ones may
        if (hole && name == "b.f32") values[7] = float.NaN;
        return Write(name, MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
    }
}

/// <summary>The files read apart from the app.</summary>
internal sealed class Raw
{
    public Raw(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var file = JsonNode.Parse(File.ReadAllText(path))!;
        var name = (string)file["tile"]!;
        var tile = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, name)))!;
        var frame = tile["localFrame"]!;
        (Columns, Rows, Elevation) = ((int)tile["columns"]!, (int)tile["rows"]!, (float)tile["anchor"]!["elevationMeters"]!);
        (FirstEast, FirstNorth, PerColumn, PerRow) = ((double)frame["firstPixelEast"]!, (double)frame["firstPixelNorth"]!, (double)frame["eastPerColumn"]!, (double)frame["northPerRow"]!);
        Tile = Floats(Path.ChangeExtension(name, ".f32"));
        Levels = [.. file["levels"]!.AsArray().Select(l => (Floats((string)l!["file"]!), (int)l["posts"]!, (double)l["postMeters"]!))];

        float[] Floats(string of) => MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(folder, of))).ToArray();
    }

    public int Columns { get; }
    public int Rows { get; }
    public float Elevation { get; }
    public double FirstEast { get; }
    public double FirstNorth { get; }
    public double PerColumn { get; }
    public double PerRow { get; }
    public float[] Tile { get; }
    public (float[] Up, int Posts, double Step)[] Levels { get; }
    public double West => FirstEast;
    public double East => FirstEast + ((Columns - 1) * PerColumn);
    public double North => FirstNorth;
    public double South => FirstNorth + ((Rows - 1) * PerRow);
    public int AnchorColumn => (int)Math.Round(-FirstEast / PerColumn);
    public int AnchorRow => (int)Math.Round(-FirstNorth / PerRow);

    public double Drawn(double east, double north)
    {
        var (x, y) = ((east - FirstEast) / PerColumn, (north - FirstNorth) / PerRow);
        var (c, r) = ((int)x, (int)y);
        (x, y) = (x - c, y - r);
        double a = Tile[(r * Columns) + c], b = Tile[(r * Columns) + c + 1], d = Tile[((r + 1) * Columns) + c + 1], e = Tile[((r + 1) * Columns) + c];
        return (x >= y ? a + ((b - a) * x) + ((d - b) * y) : a + ((d - e) * x) + ((e - a) * y)) - Elevation;
    }
}

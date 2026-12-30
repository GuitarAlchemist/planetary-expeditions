// A real place on foot, without a window: its ground, the brightness taken from a picture, the walker and the slope stop.
// Usage: dotnet run --project experiments/place-walk-check [-- FOLDER]. Without a folder it checks a made-up ground only.
// Heights, slopes and tones are read again here from the files, not through the app.
// What the app keeps of each place (hashes, sizes, posts, frame, product) is what the refusals below try to get round.
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const float Frame = 1 / 24f;
const double Steepest = 30; // degrees, written here again so that the app cannot loosen it unseen
var (passed, failed) = (0, 0);
var folder = Directory.CreateTempSubdirectory("planetary-place-walk-").FullName;
var outside = Directory.CreateTempSubdirectory("planetary-place-walk-").FullName;
try
{
    var path = Path.Combine(folder, "place.json");
    var made = MadeUp(path);
    Refusals(path, made);
    Paths(made);
    Everything("made up", path, made);
}
finally
{
    Directory.Delete(folder, true); // the two new folders only
    Directory.Delete(outside, true);
}

if (args.Length > 0) Everything("measured", Path.Combine(Path.GetFullPath(args[0]), MeasuredPlace.Candor.Description.Name), MeasuredPlace.Candor);
Console.WriteLine($"{passed} PASS, {failed} FAIL");
return failed == 0 ? 0 : 1;

void Check(string name, bool ok, string detail)
{
    (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
}

void Everything(string which, string path, KnownPlace known)
{
    var raw = new Raw(path);
    var foot = MeasuredPlace.Load(Path.GetDirectoryName(path)!, known);
    var walk = new PlaceWalk(foot);
    Start(which, raw, walk);
    Tone(which, raw, foot, walk);
    Seams(which, foot, walk);
    Walker(which, raw, walk);
}

void Start(string which, Raw raw, PlaceWalk walk)
{
    var eye = walk.Stage.Eye;
    Check($"{which}: it opens at the start described", Math.Abs(eye.X - raw.StartEast) < 0.001 && Math.Abs(-eye.Z - raw.StartNorth) < 0.001 && Math.Abs(eye.Y - 2 - raw.Up(eye.X, -eye.Z)) < 0.001, $"{eye.X:F1} m east, {-eye.Z:F1} m north, eye 2 m up");
    var pinned = walk.Place;
    Check($"{which}: the limit is 30 degrees, in the app and in the words", pinned.SteepestDegrees == Steepest && walk.Said.Contains("above 30 degrees", StringComparison.Ordinal), $"{pinned.SteepestDegrees:F0} degrees");
    Check($"{which}: each file of the place is known by its length and its hash", pinned.Files.Length == 4 + raw.Grids && pinned.Files.All(f => f.Forms.Length == 1 && f.Forms[0].Sha256.Length == 64), $"{pinned.Files.Length} files");
    Check($"{which}: every drawn corner is a measured post at its own height", raw.Same([.. walk.Mesh.Vertices]), $"{walk.Mesh.Vertices.Length} corners");
    Check($"{which}: the grids around reach as far as they were made for", Math.Abs(walk.PlainAround.Max(v => v.Position.X) - raw.Reach) < 0.01 && Math.Abs(walk.PlainAround.Min(v => v.Position.Z) + raw.Reach) < 0.01, $"{raw.Reach:F0} m each way");
    Check($"{which}: all of it asks for the air of its own height", walk.Mesh.Vertices.Concat(walk.PlainAround).All(v => Math.Abs(v.Normal.Length() - 3) < 0.001), "normals of length 3");
    Check($"{which}: the start is no steep place", raw.Slope(eye.X, -eye.Z) < 15, $"{raw.Slope(eye.X, -eye.Z):F1} degrees");
}

void Tone(string which, Raw raw, MeasuredPlace foot, PlaceWalk walk)
{
    var (plain, toned) = (foot.BuildGround(tone: false), foot.BuildGround(tone: true));
    var (moved, wrong, seen) = (0, 0, new HashSet<int>());
    for (var i = 0; i < plain.Length; i++)
    {
        if (plain[i].Position != toned[i].Position || plain[i].Normal != toned[i].Normal) moved++;
        if (i % 7 != 0) continue;
        var (row, column) = raw.Post(plain[i].Position.X, -plain[i].Position.Z);
        var tone = raw.Tone[(row * raw.Columns) + column];
        seen.Add(tone);
        if (Vector3.Distance(toned[i].Color, tone == 0 ? plain[i].Color : plain[i].Color * tone / 128) > 1e-4f) wrong++;
    }

    Check($"{which}: the picture moves no ground", moved == 0 && plain.Length == toned.Length, $"{plain.Length} corners, same places and slopes");
    Check($"{which}: each corner has the brightness of its own sample", wrong == 0 && seen.Count > 20, $"{seen.Count} tones met, {wrong} corners wrong");
    var (around, aroundToned) = (walk.PlainAround, walk.TonedAround);
    Check($"{which}: the picture moves nothing around either", around.Length == aroundToned.Length && around.Zip(aroundToned).All(p => p.First.Position == p.Second.Position && p.First.Normal == p.Second.Normal) && around.Zip(aroundToned).Any(p => p.First.Color != p.Second.Color), $"{around.Length} corners");
    walk.ToggleTone();
    var off = walk.Mesh.Vertices.AsSpan().SequenceEqual(plain) && walk.Lines[^1].Contains("ILLUSTRATIVE: colors", StringComparison.Ordinal);
    walk.ToggleTone();
    Check($"{which}: without the picture the words say so", off && walk.Mesh.Vertices.AsSpan().SequenceEqual(toned) && walk.Lines[^1].Contains("REAL BRIGHTNESS", StringComparison.Ordinal), "plain ground, plain words");
}

// Every edge between two triangles is shared, except at the outer border and in the hole that the tile covers.
void Seams(string which, MeasuredPlace foot, PlaceWalk walk)
{
    var mesh = walk.PlainAround;
    var once = new HashSet<(Vector3, Vector3)>();
    for (var i = 0; i < mesh.Length; i++)
    {
        var (p, q) = (mesh[i].Position, mesh[i % 3 == 2 ? i - 2 : i + 1].Position);
        var edge = p.X < q.X || (p.X == q.X && p.Z < q.Z) ? (p, q) : (q, p);
        if (!once.Remove(edge)) once.Add(edge);
    }

    var limit = mesh.Max(v => v.Position.X);
    var hidden = once.Count(e => Under(e.Item1) && Under(e.Item2));
    var open = once.Count(e => !(Under(e.Item1) && Under(e.Item2)) && !(Border(e.Item1) && Border(e.Item2)));
    Check($"{which}: no slit between the grids", open == 0 && hidden > 20, $"{mesh.Length / 3} triangles, {open} edges open to the sky");
    var steps = foot.BuildGround(tone: false).Where(v => foot.Grid.At(v.Position.X * 1.01f, -v.Position.Z * 1.01f) is null).Select(v => Math.Abs(foot.Around(v.Position.X, -v.Position.Z)!.Value - v.Position.Y)).Order().ToList();
    Check($"{which}: the tile ends on the ground around it", steps.Count > 100 && steps[steps.Count * 95 / 100] < 1, $"95 % within {steps[steps.Count * 95 / 100] * 100:F0} cm");

    bool Under(Vector3 p) => foot.Grid.At(p.X, -p.Z) is not null;
    bool Border(Vector3 p) => Math.Abs(p.X) == limit || Math.Abs(p.Z) == limit;
}

void Walker(string which, Raw raw, PlaceWalk walk)
{
    walk.Restart();
    for (var i = 0; i < 240; i++) walk.Advance(Frame, default, 1, 0, false);
    Check($"{which}: a walker's pace", Math.Abs(walk.Walked - 15) < 0.05, $"{walk.Walked:F2} m in 10 s");
    var (steepest, low, high, steps, told, nearest, crossed) = (0.0, 9.0, 0.0, 0, 0, double.MaxValue, 0.0);
    for (var way = 0; way < 36; way++)
    {
        walk.Restart();
        walk.Advance(Frame, new(way * MathF.Tau / 36, 0), 0, 0, false);
        var said = false;
        for (var i = 0; i < 24 * 100; i++, steps++)
        {
            var before = walk.Camera.Eye;
            walk.Advance(Frame, default, 1, 0, true);
            var eye = walk.Camera.Eye;
            // Read every 5 mm, the way itself is never too steep either.
            for (var k = 0; k <= 50 && eye != before; k++) crossed = Math.Max(crossed, raw.Slope(before.X + ((eye.X - (double)before.X) * k / 50), -(before.Z + ((eye.Z - (double)before.Z) * k / 50))));
            var (east, north) = (eye.X, -eye.Z);
            var above = eye.Y - raw.Up(east, north);
            (low, high) = (Math.Min(low, above), Math.Max(high, above));
            steepest = Math.Max(steepest, raw.Slope(east, north));
            nearest = Math.Min(nearest, raw.ToEdge(east, north));
            said |= walk.TooSteep && walk.Lines[^1].StartsWith("TOO STEEP", StringComparison.Ordinal);
        }

        if (said) told++;
    }

    Check($"{which}: nobody ever stands where it is too steep", steepest <= Steepest, $"{steps} fast steps in 36 directions, at most {steepest:F2} degrees underfoot");
    Check($"{which}: nobody ever crosses what is too steep", crossed <= Steepest, $"at most {crossed:F2} degrees on the way, read every 5 mm");
    Check($"{which}: some are stopped by a slope, and told", told > 0, $"{told} directions of 36");
    Check($"{which}: the eye follows the ground", low > 1.5 && high < 2.5, $"{low:F2} to {high:F2} m above it, at 6 m/s");
    Check($"{which}: the walk stops before the measured ground does", nearest is >= 19 and < 25, $"{nearest:F1} m from the end at the nearest");
    for (var i = 0; i < 48; i++) walk.Advance(Frame, default, 0, 0, false);
    var still = walk.Camera.Eye;
    Check($"{which}: standing still, the eye is 2 m up", Math.Abs(still.Y - raw.Up(still.X, -still.Z) - 2) < 0.001 && !walk.TooSteep, "after 2 s");
    walk.Restart();
    Check($"{which}: it starts again at the same place", walk.Camera.Eye == walk.Stage.Eye && walk.Walked == 0, "same view");
}

// Twice each: as it is, and signed again as if the app itself knew the changed description. Both must be refused.
void Refusals(string path, KnownPlace made)
{
    var files = Directory.GetFiles(folder).ToDictionary(f => f, File.ReadAllBytes);
    Refused("a place the app does not know", j => j["id"] = "somewhere", "not the description of made-up");
    Refused("a file meant for a camera", j => j["access"] = "camera-only", "not the description of made-up");
    Refused("a file without an access", j => j.AsObject().Remove("access"), "access");
    Refused("another ground under a known name", j => j["anchor"]!["latitudeDeg"] = -6.6, "is not where");
    Refused("another height for the anchor", j => j["anchor"]!["elevationMeters"] = 925.0, "is not where");
    Refused("another planet's radius", j => j["radius"] = 3389500.0, "is not where");
    Refused("another start", j => j["start"]!["eastMeters"] = 12.0, "another start");
    Refused("a ground stretched to the east", _ => Tile(t => t["localFrame"]!["eastPerColumn"] = 1.5), "not the one measured");
    Refused("a ground moved", _ => Tile(t => t["localFrame"]!["firstPixelNorth"] = 210.0), "not the one measured");
    Refused("a ground of another product", _ => Tile(t => t["source"]!["productId"] = "DTEEC_OTHER"), "not the one measured");
    Refused("a ground that admits to holes", _ => Tile(t => t["noDataPixels"] = 4), "not the one measured");
    Refused("a ground with other samples", _ => Tile(t => t["sha256"] = new string('0', 64)), "not the one measured");
    Refused("grids stretched twice", j => { foreach (var l in j["levels"]!.AsArray()) l!["postMeters"] = 2 * (double)l["postMeters"]!; }, "is not made-up's");
    Refused("the far grid stretched twice", j => j["levels"]![1]!["postMeters"] = 40.0, "is not made-up's");
    Refused("a grid fewer", j => j["levels"]!.AsArray().RemoveAt(1), "other grids");
    Refused("a grid with other samples", j => j["levels"]![1]!["sha256"] = new string('0', 64), "is not made-up's");
    Refused("a tone with other samples", j => j["tileToneSha256"] = new string('0', 64), "is not made-up's");
    Refused("a grid's tone with other samples", j => j["levels"]![0]!["toneSha256"] = new string('0', 64), "is not made-up's");
    Refused("a tone without a hash", j => j.AsObject().Remove("tileToneSha256"), "tileToneSha256");
    Refused("a grid without its tone", j => j["levels"]![0]!.AsObject().Remove("tone"), "is not made-up's");
    Refused("a tone taken elsewhere", j => j["tileTone"] = "../tone.u8", "is not made-up's");
    Refused("a grid taken elsewhere", j => j["levels"]![0]!["file"] = "../a.f32", "is not made-up's");
    Refused("a ground taken elsewhere", j => j["tile"] = "../tile.json", "is not made-up's");
    foreach (var name in made.Files.Select(f => f.Name))
    {
        Changed($"a changed bit in {name}", name, b => b[^4] ^= 1);
        Changed($"a byte more in {name}", name, _ => { }, more: 1);
        Changed($"a byte fewer in {name}", name, _ => { }, more: -1);
    }

    File.Delete(Path.Combine(folder, "b.u8"));
    Check("refuses a missing file", Said(made).Contains("b.u8", StringComparison.Ordinal), "b.u8 is not there");
    Restore();
    // 64 MB that hold nothing: refused by its length, before a byte is set aside for it.
    using (var huge = new FileStream(Path.Combine(folder, "a.f32"), FileMode.Create)) huge.SetLength(64 << 20);
    var before = GC.GetAllocatedBytesForCurrentThread();
    var why = Said(made);
    var used = GC.GetAllocatedBytesForCurrentThread() - before;
    Check("refuses a file of 64 MB without room for it", why.Contains("67108864 bytes", StringComparison.Ordinal) && used < 4 << 20, $"{used / 1024} KB used");
    Restore();
    // These are mistakes in what the app itself says.
    Mistaken("a start in the air", made with { Start = (made.Start.East, made.Start.North, 950) }, j => j["start"]!["elevationMeters"] = 950.0, "not on the ground");
    Mistaken("a start outside", made with { Start = (5000, made.Start.North, made.Start.Elevation) }, j => j["start"]!["eastMeters"] = 5000.0, "not on the ground");
    Mistaken("a start on a steep side", made with { Start = (70, 20, Field(70, 20)) }, j => { j["start"]!["eastMeters"] = 70.0; j["start"]!["northMeters"] = 20.0; j["start"]!["elevationMeters"] = Field(70, 20); }, "nobody can stand at the start");
    Mistaken("grids that do not meet", made with { Around = [made.Around[0], made.Around[1] with { PostMeters = 30 }] }, j => j["levels"]![1]!["postMeters"] = 30.0, "does not end on the posts");
    Mistaken("a grid of a size nobody made", made with { Around = [made.Around[0], made.Around[1] with { Posts = 40001 }] }, _ => { }, "an unlikely size");
    Check("and the untouched files open", Said(made) == "accepted", "after all these");

    void Restore()
    {
        foreach (var (file, bytes) in files) File.WriteAllBytes(file, bytes);
    }

    void Tile(Action<JsonNode> spoil)
    {
        var tile = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "tile.json")))!;
        spoil(tile);
        File.WriteAllText(Path.Combine(folder, "tile.json"), tile.ToJsonString());
    }

    void Changed(string name, string file, Action<byte[]> spoil, int more = 0)
    {
        var bytes = files[Path.Combine(folder, file)].ToArray();
        spoil(bytes);
        Array.Resize(ref bytes, bytes.Length + more);
        File.WriteAllBytes(Path.Combine(folder, file), bytes);
        var said = Said(made);
        Check($"refuses {name}", said.StartsWith($"{file} is not the file the app knows", StringComparison.Ordinal) && said.EndsWith("bytes", StringComparison.Ordinal) == (more != 0), said);
        Restore();
    }

    void Refused(string name, Action<JsonNode> spoil, string reason)
    {
        Spoil(spoil);
        var said = Said(made);
        Check($"refuses {name}", said.Contains("is not the file the app knows", StringComparison.Ordinal), said);
        Restore();
        Mistaken($"{name}, signed again", made, spoil, reason);
    }

    void Mistaken(string name, KnownPlace known, Action<JsonNode> spoil, string reason)
    {
        Spoil(spoil);
        var said = Said(known with { Description = Pin("place.json"), TileDescription = Pin("tile.json") });
        Check($"refuses {name}", said.Contains(reason, StringComparison.Ordinal), said);
        Restore();
    }

    void Spoil(Action<JsonNode> spoil)
    {
        var json = JsonNode.Parse(files[path])!;
        spoil(json);
        File.WriteAllText(path, json.ToJsonString());
    }
}

string Said(KnownPlace known, string? at = null)
{
    try { _ = new PlaceWalk(MeasuredPlace.Load(at ?? folder, known)); }
    catch (Exception e) when (e is InvalidDataException or JsonException or IOException) { return e.Message; }
    return "accepted";
}

PinnedFile Pin(string name)
{
    var bytes = File.ReadAllBytes(Path.Combine(folder, name));
    return new(name, new PinnedForm(bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))));
}

// The one way into the capture: one word, one setting, folders that are what they seem, and a new one to write in.
void Paths(KnownPlace made)
{
    var good = CandorCapture.Plan([CandorCapture.Argument, "essai-1"], ["PATH", CandorCapture.Variable, "PLANETARY_REAL_TEXT", "PLANETARY_TEXT_LANG"], "1", outside);
    Check("the capture has its own folders", good == new CandorCapture(Path.Combine(outside, "data", "cache", "valles-candor"), Path.Combine(outside, "data", "cache"), Path.Combine(outside, "artifacts", "candor-capture", "run-essai-1")) && !Directory.Exists(Path.Combine(outside, "artifacts")), "and planning it writes nothing");
    foreach (var allowed in new[] { null, "", "0", "true", " 1", "11" }) No($"the setting {allowed ?? "absent"}", ["essai-1"], allowed, "is not 1");
    foreach (var run in new[] { "", "..", "a/b", @"a\b", "C:", "nul:", "a.b", "Essai", "a b", new string('a', 41), "é" }) No($"a run called \"{run}\"", [run], "1", "Usage");
    No("no run", [], "1", "Usage");
    No("a second word", ["essai-1", "--live"], "1", "Usage");
    No("a folder to write in", ["essai-1", "--capture-dir", outside], "1", "Usage");
    foreach (var name in new[] { "PLANETARY_TEXT_FONT", "PLANETARY_ATMOSPHERE", "planetary_pipeline_cache" }) No($"the setting {name}", ["essai-1"], "1", "takes no such setting", name);
    No("a network folder", ["essai-1"], "1", "not a plain path", from: @"\\server\share");
    No("a folder from here", ["essai-1"], "1", "not a plain path", from: "here");
    No("a roundabout folder", ["essai-1"], "1", "not a plain path", from: Path.Combine(outside, "..", Path.GetFileName(outside)));
    good.Create();
    Check("the capture makes its folder", Directory.Exists(good.Output) && !Directory.EnumerateFileSystemEntries(good.Output).Any(), "new and empty");
    No("a run that has a folder", ["essai-1"], "1", "already has a folder");
    Check("refuses to make it twice", Fails(good.Create).Contains("already has a folder", StringComparison.Ordinal), "even if planned before");
    try
    {
        Links(made);
    }
    catch (Exception e) when (e is UnauthorizedAccessException or IOException)
    {
        Console.WriteLine($"SKIP links: this account may not make one ({e.Message})");
    }

    void No(string name, string[] words, string? allowed, string reason, string? variable = null, string? from = null)
    {
        var said = Fails(() => CandorCapture.Plan([CandorCapture.Argument, .. words], [CandorCapture.Variable, .. variable is null ? Array.Empty<string>() : [variable]], allowed, from ?? outside));
        Check($"refuses {name}", said.Contains(reason, StringComparison.Ordinal), said.Split('.')[0]);
    }
}

void Links(KnownPlace made)
{
    var link = Path.Combine(outside, "link");
    Directory.CreateSymbolicLink(link, folder);
    Check("refuses a folder that is a link", Said(made, link).Contains("is a link", StringComparison.Ordinal), Said(made, link));
    Directory.CreateDirectory(Path.Combine(folder, "inner"));
    foreach (var f in made.Files) File.Copy(Path.Combine(folder, f.Name), Path.Combine(folder, "inner", f.Name));
    Check("refuses a folder under a link", Said(made, Path.Combine(link, "inner")).Contains("is a link", StringComparison.Ordinal), Said(made, Path.Combine(link, "inner")));
    Check("opens the same folder by its own path", Said(made, Path.Combine(folder, "inner")) == "accepted", "so the link alone is refused");
    File.Delete(Path.Combine(folder, "inner", "b.f32"));
    File.CreateSymbolicLink(Path.Combine(folder, "inner", "b.f32"), Path.Combine(folder, "b.f32"));
    Check("refuses a file that is a link", Said(made, Path.Combine(folder, "inner")) == "b.f32 is a link or a junction", Said(made, Path.Combine(folder, "inner")));
    Directory.Delete(Path.Combine(folder, "inner"), true);
    Check("refuses to start under a link", Fails(() => CandorCapture.Plan([CandorCapture.Argument, "a"], [], "1", link)).Contains("is a link", StringComparison.Ordinal), "the folder it starts from");
    var elsewhere = Path.Combine(outside, "elsewhere");
    Directory.CreateDirectory(elsewhere);
    var start = Path.Combine(outside, "start");
    Directory.CreateDirectory(start);
    Directory.CreateSymbolicLink(Path.Combine(start, "artifacts"), elsewhere);
    var plan = CandorCapture.Plan([CandorCapture.Argument, "a"], [], "1", start);
    Check("refuses to write through a link", Fails(plan.Create).Contains("is a link", StringComparison.Ordinal) && !Directory.EnumerateFileSystemEntries(elsewhere).Any(), "and nothing is written behind it");
    Directory.CreateSymbolicLink(Path.Combine(outside, "artifacts", "candor-capture", "run-b"), Path.Combine(outside, "nowhere"));
    Check("refuses a run that is a link to nowhere", Fails(() => CandorCapture.Plan([CandorCapture.Argument, "b"], [], "1", outside)).Contains("already has a folder", StringComparison.Ordinal), "run-b");
}

static string Fails(Action act)
{
    try { act(); }
    catch (Exception e) when (e is InvalidDataException or IOException) { return e.Message; }
    return "accepted";
}

// Rolling ground with one hill of 45 degrees.
static double Field(double e, double n) => 924 + (2 * Math.Sin(e / 40) * Math.Cos(n / 35)) + Math.Max(0, 40 - Math.Sqrt(Math.Pow(e - 90, 2) + Math.Pow(n - 20, 2)));

// That ground, and what an app that knows it would say of it.
KnownPlace MadeUp(string path)
{
    const int posts = 401;
    var (up, tone) = (new float[posts * posts], new byte[posts * posts]);
    for (var i = 0; i < up.Length; i++)
    {
        var (c, r) = (i % posts, i / posts);
        (up[i], tone[i]) = ((float)Field(c - 200, 200 - r), (byte)(((c * 7) + (r * 13)) % 251));
    }

    var real = MeasuredPlace.Candor;
    KnownGrid[] around = [Level("a", 201, 4), Level("b", 101, 20)];
    var place = real with
    {
        Id = "made-up", Title = "MADE UP", Product = "MADE_UP", ElevationMeters = 924, Posts = posts, Frame = new(-200, 200, 1, -1),
        Tile = new("tile.f32", Save("tile.f32", MemoryMarshal.AsBytes(up.AsSpan()))), TileTone = new("tone.u8", Save("tone.u8", tone)), Around = around, Start = (-20, -10, Field(-20, -10)),
    };
    var anchor = new { latitudeDeg = place.Anchor.Latitude, longitudeDegEast = place.Anchor.Longitude, elevationMeters = place.ElevationMeters };
    File.WriteAllText(Path.Combine(folder, "tile.json"), JsonSerializer.Serialize(new { sha256 = place.Tile.Sha256, columns = posts, rows = posts, noData = -3.4e38f, noDataPixels = 0, source = new { productId = place.Product, firstColumn = 0, firstRow = 0 }, anchor, localFrame = new { firstPixelEast = -200.0, firstPixelNorth = 200.0, eastPerColumn = 1.0, northPerRow = -1.0 } }));
    File.WriteAllText(path, JsonSerializer.Serialize(new
    {
        schema = MeasuredPlace.Schema, id = place.Id, access = "walk", radius = 3396190.0, anchor, tile = "tile.json",
        start = new { eastMeters = place.Start.East, northMeters = place.Start.North, elevationMeters = place.Start.Elevation }, tileTone = "tone.u8", tileToneSha256 = place.TileTone.Sha256,
        levels = around.Select(g => new { file = g.Up.File, sha256 = g.Up.Sha256, posts = g.Posts, postMeters = g.PostMeters, tone = g.Tone!.File, toneSha256 = g.Tone.Sha256 }),
    }));
    return place with { Description = Pin("place.json"), TileDescription = Pin("tile.json") };

    KnownGrid Level(string name, int count, double step)
    {
        var (heights, tones) = (new float[count * count], new byte[count * count]);
        for (var i = 0; i < heights.Length; i++) (heights[i], tones[i]) = ((float)(Field(((i % count) - (count / 2)) * step, ((count / 2) - (i / count)) * step) - 924), (byte)(i % 200));
        return new(count, step, new($"{name}.f32", Save($"{name}.f32", MemoryMarshal.AsBytes(heights.AsSpan()))), new($"{name}.u8", Save($"{name}.u8", tones)));
    }

    string Save(string name, ReadOnlySpan<byte> bytes)
    {
        File.WriteAllBytes(Path.Combine(folder, name), bytes);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}

/// <summary>The files read again, with the triangles as they are drawn: cut from the north-west to the south-east.</summary>
internal sealed class Raw
{
    private readonly float[] _up;
    private readonly double _east, _north, _perColumn, _perRow, _anchor;

    public Raw(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var place = JsonNode.Parse(File.ReadAllText(path))!;
        var tile = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, (string)place["tile"]!)))!;
        (Columns, Rows, _anchor) = ((int)tile["columns"]!, (int)tile["rows"]!, (double)tile["anchor"]!["elevationMeters"]!);
        var f = tile["localFrame"]!;
        (_east, _north, _perColumn, _perRow) = ((double)f["firstPixelEast"]!, (double)f["firstPixelNorth"]!, (double)f["eastPerColumn"]!, -(double)f["northPerRow"]!);
        _up = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(folder, Path.ChangeExtension((string)place["tile"]!, ".f32")))).ToArray();
        Tone = File.ReadAllBytes(Path.Combine(folder, (string)place["tileTone"]!));
        Grids = place["levels"]!.AsArray().Sum(l => l!["tone"] is null ? 1 : 2);
        var far = place["levels"]!.AsArray()[^1]!;
        Reach = ((int)far["posts"]! - 1) / 2 * (double)far["postMeters"]!;
        (StartEast, StartNorth) = ((double)place["start"]!["eastMeters"]!, (double)place["start"]!["northMeters"]!);
    }

    public int Columns { get; }

    public int Rows { get; }

    public byte[] Tone { get; }

    public double StartEast { get; }

    public double StartNorth { get; }

    /// <summary>How many files the grids around take.</summary>
    public int Grids { get; }

    /// <summary>How far the last grid goes, from its own description.</summary>
    public double Reach { get; }

    public bool Same(Vertex[] mesh) => mesh.Length == 6 * (Columns - 1) * (Rows - 1) && mesh.All(v =>
    {
        var (row, column) = Post(v.Position.X, -v.Position.Z);
        return Math.Abs(v.Position.X - (_east + (column * _perColumn))) < 0.0001 && Math.Abs(-v.Position.Z - (_north - (row * _perRow))) < 0.0001 && Math.Abs(v.Position.Y - At(column, row)) < 0.0002;
    });

    public (int Row, int Column) Post(double east, double north) => ((int)Math.Round((_north - north) / _perRow), (int)Math.Round((east - _east) / _perColumn));

    public double ToEdge(double east, double north) => Math.Min(Math.Min(east - _east, _east + ((Columns - 1) * _perColumn) - east), Math.Min(_north - north, north - _north + ((Rows - 1) * _perRow)));

    public double Up(double east, double north)
    {
        var (a, dx, dy, x, y) = Face(east, north);
        return a + (dx * x) + (dy * y);
    }

    public double Slope(double east, double north)
    {
        var (_, dx, dy, _, _) = Face(east, north);
        return double.RadiansToDegrees(Math.Atan(Math.Sqrt(Math.Pow(dx / _perColumn, 2) + Math.Pow(dy / _perRow, 2))));
    }

    private (double A, double Dx, double Dy, double X, double Y) Face(double east, double north)
    {
        var (x, y) = ((east - _east) / _perColumn, (_north - north) / _perRow);
        var (c, r) = (Math.Clamp((int)x, 0, Columns - 2), Math.Clamp((int)y, 0, Rows - 2));
        double a = At(c, r), b = At(c + 1, r), d = At(c + 1, r + 1), e = At(c, r + 1);
        return x - c >= y - r ? (a, b - a, d - b, x - c, y - r) : (a, d - e, e - a, x - c, y - r);
    }

    private double At(int column, int row) => _up[(row * Columns) + column] - _anchor;
}

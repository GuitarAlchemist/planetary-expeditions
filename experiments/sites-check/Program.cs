using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlanetaryExpeditions;

/// <summary>
/// The list of places, without a window or a GPU. Alone: the list itself, its keys, the low camera and the rock registry.
/// With the folder of the places, and Jezero's tile and bricks: every place read as the app reads it, and flown.
/// With a built app's shaders folder last: what the shaders of the bricks read, against what is bound.
/// </summary>
internal static class SitesCheck
{
    private static int _passed, _failed;

    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--pins", var made])
        {
            ForgedCheck.Print(made);
            return 0;
        }

        // Only what the descriptions count, in a minute or two: --counts FOLDER.
        if (args is ["--counts", var counted])
        {
            CountsCheck.Places(counted, Check);
            return Done("the counts of the places", 1);
        }

        // The real shaders with settings nobody measured, so that a machine without any place still reads them: --shaders <a built app's folder>.
        if (args is ["--shaders", var built])
        {
            SiteShaders.MadeUp(Path.GetFullPath(built), Check);
            return Done("the shaders of the places", 1);
        }

        List();
        Keys();
        LowCamera();
        Registry();
        SeamCheck.Rules(Check);
        QuietCheck.Rules(Check);
        ForgedCheck.Rules(Check);
        Stopped();
        ReaderCheck.Rules(Check);
        DressingCheck.Rules(Check);
        if (args.Length > 0) foreach (var entry in SiteCatalog.All) Place(entry, args[0]);
        if (args.Length > 0) SiteDressCheck.Place(Path.Combine(args[0], "valles-candor"), args.Length > 3 ? args[3] : null, Check);
        if (args.Length > 0) SeamCheck.Hellas(Path.Combine(args[0], "hellas-rubans"), Check);
        if (args.Length > 0) ForgedCheck.Places(args[0], Check);
        if (args.Length > 0) DetailCheck.Place(Path.Combine(args[0], "jezero-sol-709"), Check);
        if (args.Length > 0) ReaderCheck.Places(args[0], Check);
        if (args.Length > 0) DressingCheck.Places(args[0], Check);
        if (args.Length > 0) CountsCheck.Places(args[0], Check);
        if (args.Length > 0) QuietCheck.Argyre(Path.Combine(args[0], "argyre-galle"), Check);
        if (args.Length > 0) QuietCheck.Hellas(Path.Combine(args[0], "hellas-rubans"), Check);
        if (args.Length > 1) OnlyJezero(args[0], args[1]);
        if (args.Length > 2) BricksStones(args[1], args[2]);
        if (args.Length > 3)
        {
            foreach (var entry in SiteCatalog.All) if (entry.Load(Path.Combine(args[0], entry.Folder)) is { Bricks: { } site } scene) SiteShaders.Check(entry.Id, site.Glsl, Path.GetFullPath(args[3]), Check, scene.Measured?.Glsl);
            SiteShaders.Check("jezero", SiteBricks.Load(args[2], TerrainTile.Load(args[1]).SamplesSha256).Glsl, Path.GetFullPath(args[3]), Check);
            SiteShaders.MadeUp(Path.GetFullPath(args[3]), Check);
            DunesCheck.Ledges(args[0], Check);
            DunesCheck.Gale(args[0], Check);
        }

        return Done($"the places{(args.Length > 0 ? "" : "; the measured places need their folder")}", 1);
    }

    private static int Done(string what, int least)
    {
        var good = _failed == 0 && _passed >= least;
        Console.WriteLine($"{(good ? "PASS" : "FAIL")} {_passed} of {_passed + _failed} checks of {what}.");
        return good ? 0 : 1;
    }

    // The list opens on the app's own Jezero and nowhere else: neither on another anchored tile, nor on one that only says it is Jezero.
    private static void OnlyJezero(string places, string tile)
    {
        var (told, samples) = (File.ReadAllText(tile), File.ReadAllBytes(Path.ChangeExtension(tile, ".f32")));
        TerrainTile Read(string description, byte[] bytes) => TerrainTile.Load(System.Text.Encoding.UTF8.GetBytes(description), bytes);
        Check("Jezero's own tile is Jezero", Read(told, samples).IsJezeroLanding);
        byte[] moved = [.. samples];
        moved[0] ^= 1;
        var again = Regex.Replace(told, "(\"sha256\"\\s*:\\s*\")[0-9a-f]{64}", m => m.Groups[1].Value + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(moved)));
        Check("the same words over one other sample are not", again != told && Read(again, moved) is { IsNativeJezeroLandingTile: true, IsJezeroLanding: false });
        foreach (var name in new[] { "firstPixelEast", "firstPixelNorth", "elevationMeters", "latitudeDeg", "longitudeDegEast", "eastPerColumn", "northPerRow" })
        {
            var off = Regex.Replace(told, $"(\"{name}\"\\s*:\\s*-?)([0-9.eE+-]+)", m => m.Groups[1].Value + (double.Parse(m.Groups[2].Value) + (name == "elevationMeters" ? .0005 : 1e-9)).ToString("R"));
            Check($"nor is the tile with its {name} a hair off", off != told && !Read(off, samples).IsJezeroLanding);
        }

        // The picture of the ground and the holes in it come from more than the samples: each of these would change one or the other.
        foreach (var (what, from, to) in new[]
        {
            ("one of its own heights taken for a missing sample", "\"noData\"\\s*:\\s*-3.4028227E\\+38", "\"noData\": -2568.94091796875"), ("another column of the mosaic", "\"firstColumn\"\\s*:\\s*13250", "\"firstColumn\": 13251"),
            ("another row of the mosaic", "\"firstRow\"\\s*:\\s*13057", "\"firstRow\": 13056"), ("another mosaic", "_blend40\"", "_blend41\""), ("a word that it is only for the eye", "^\\{", "{ \"visualOnly\": true,"),
        })
        {
            var off = Regex.Replace(told, from, to);
            Check($"nor is the tile with {what}", off != told && !Read(off, samples).IsJezeroLanding);
        }

        var others = Directory.EnumerateFiles(places, "*.json", SearchOption.AllDirectories).Where(f => File.Exists(Path.ChangeExtension(f, ".f32"))).Select(f => { try { return TerrainTile.Load(f); } catch (Exception e) when (e is InvalidDataException or JsonException) { return null; } }).OfType<TerrainTile>().ToArray();
        Check("nor is the tile of any other place, though each has an anchor", others.Length > 0 && !others.Any(t => t.IsJezeroLanding), $"{others.Length} tiles");
    }

    private static void Check(string what, bool passed, string detail = "")
    {
        _ = passed ? _passed++ : _failed++;
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}");
    }

    private static void List()
    {
        var all = SiteCatalog.All;
        Check("no place is on the list twice", all.Select(e => e.Id).Distinct().Count() == all.Count && all.Select(e => e.Folder).Distinct().Count() == all.Count, $"{all.Count} places beside Jezero");
        Check("each says its name and its limit in both languages", all.All(e => new[] { e.Name.En, e.Name.Fr, e.Limit.En, e.Limit.Fr }.All(t => !string.IsNullOrWhiteSpace(t))));
        Check("each limit is told as it was decided", all.All(e => e.Access == SiteAccess.LookOnly ? e.Limit.Fr.Contains("regarder seulement") : e.Limit.Fr.Contains("caméra seule")));
        LandersCheck.List(Check);
        LandersCheck.Smoothed(Check);
    }

    // Nobody needs the files for this: a place that is given up before it begins must not look for any of them.
    private static void Stopped()
    {
        var nowhere = Path.Combine(Path.GetTempPath(), "planetary-no-such-place");
        var looked = SiteCatalog.All.Where(e =>
        {
            try { e.Load(nowhere, new CancellationToken(true)); }
            catch (OperationCanceledException) { return false; }
            catch (Exception) { return true; }
            return true;
        }).Select(e => e.Id).ToArray();
        Check("a place given up before it begins reads nothing", looked.Length == 0, looked.Length == 0 ? $"{SiteCatalog.All.Count} places" : "still looked for its files: " + string.Join(", ", looked));
    }

    // Read in the sources: what a person presses must mean one thing.
    private static void Keys([CallerFilePath] string here = "")
    {
        var app = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/PlanetaryExpeditions"));
        var key = SiteGuide.MenuKey.ToString();
        var users = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories).Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]") && Regex.IsMatch(File.ReadAllText(f), $@"\bGlfwKey\.{key}\b")).Select(Path.GetFileName).ToArray();
        Check($"{key} opens the list and does nothing else in the app", users is ["SiteGuide.cs"], string.Join(", ", users));
        var guide = File.ReadAllText(Path.Combine(app, "Sites", "SiteGuide.cs"));
        SiteDressCheck.Copies(app, Check);
        Check("the keys kept for later use stay free: P X K J N", "PXKJN".All(k => !Regex.IsMatch(guide, $@"\bGlfwKey\.{k}\b")));
    }

    private static void LowCamera()
    {
        static float? Hills(float east, float north) => MathF.Abs(east) > 100 || MathF.Abs(north) > 100 ? null : (3 * MathF.Sin(east / 7)) + (2 * MathF.Cos(north / 5)) + (east * .2f);
        var view = new TileView(Hills, new(-100, -100), new(100, 100), new(0, 8, 0), new(0, 0, -1), 60, .75f);
        var (random, lowest, outside, highest, moved) = (new Random(7), float.MaxValue, 0f, 0f, 0f);
        for (var i = 0; i < 60_000; i++)
        {
            if (i % 60 == 0) view.Turn((random.NextSingle() - .5f) * 3, (random.NextSingle() - .5f) * .6f);
            var before = view.Eye;
            view.Move(random.Next(-1, 2), random.Next(-1, 2), random.Next(-1, 2), .1f, random.Next(2) == 0);
            moved += Vector3.Distance(before, view.Eye);
            (lowest, outside, highest) = (MathF.Min(lowest, view.AboveRelief), MathF.Max(outside, MathF.Max(MathF.Abs(view.Eye.X), MathF.Abs(view.Eye.Z))), MathF.Max(highest, view.Eye.Y));
        }

        Check("the low camera never touches the relief, the edge or its ceiling", lowest >= TileView.Clearance && outside <= 100 - TileView.EdgeMeters && highest <= 60, $"{moved / 1000:F1} km flown at random, lowest {lowest:F2} m, farthest {outside:F1} m, highest {highest:F1} m");
        view.Reset();
        var direction = view.Direction;
        for (var i = 0; i < 10_000; i++) view.Turn(0, 0);
        Check("an eye left alone does not creep", view.Direction == direction);
        Check("an opening view inside the ground is refused", Refused(() => new TileView(Hills, new(-100, -100), new(100, 100), new(0, 1, 0), new(0, 0, -1), 60, .75f)));
    }

    private static readonly Vector3[] Wheels = [new(-1.1f, 0, -1.2f), new(-1.1f, 0, 0), new(-1.1f, 0, 1.1f), new(1.1f, 0, -1.2f), new(1.1f, 0, 0), new(1.1f, 0, 1.1f)];

    private static RoverDrive Drive(SolidRocks rocks, Func<float, float, float?> ground, Vector3 at)
    {
        var parts = new IReadOnlyList<Vector3>[] { [.. Box(new(-1, .3f, -1.4f), new(1, 1, 1.4f))] }.Concat(Wheels.Select(w => (IReadOnlyList<Vector3>)[.. Box(w + new Vector3(-.15f, 0, -.2f), w + new Vector3(.15f, .5f, .2f))]));
        var drive = new RoverDrive(at, Wheels, ground, null, new([.. parts])) { Rocks = rocks };
        drive.Enter(default);
        return drive;
    }

    private static void Registry()
    {
        SolidRocks Stone(float z) => SolidRocks.From([.. Box(new(.85f, -.08f, z - .25f), new(1.35f, .2f, z + .25f))], (_, _) => 0);
        var both = Stone(4).And(Stone(9));
        Check("two sources of stones make one list, numbered once", both.Rocks.Count == 2 && both.Rocks.Select(r => r.Id).Distinct().Count() == 2);
        float Stop(SolidRocks rocks, Vector3 from)
        {
            var drive = Drive(rocks, (_, _) => 0, from);
            for (var i = 0; i < 1500; i++) drive.Tick(new(1, 0));
            return drive.Blocked == RoverBlock.Rock ? drive.Position.Z : float.NaN;
        }

        Check("the rover stops at the first source's stone", Stop(both, default) is > 2.42f and < 2.4751f, $"z {Stop(both, default):F3}");
        Check("and at the second's", Stop(both, new(0, 0, 5)) is > 7.42f and < 7.4751f, $"z {Stop(both, new(0, 0, 5)):F3}");
    }

    private static void Place(SiteEntry entry, string places)
    {
        var folder = Path.Combine(places, entry.Folder);
        var scene = entry.Load(folder);
        Check($"{entry.Id}: opens under its own name, with ground, and says what is real", scene.Id == entry.Id && scene.Near.Length > 3 && scene.Lines(true).Length == 4 && scene.Lines(false).Length == 4, string.Join(" | ", scene.Lines(true)));
        Check($"{entry.Id}: every corner is a number", scene.Near.Concat(scene.Around ?? []).All(v => float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z + v.Normal.X + v.Normal.Y + v.Normal.Z)));
        var (view, start, moved, lowest) = (scene.View, scene.View.Eye, 0f, float.MaxValue);
        var random = new Random(11);
        for (var i = 0; i < 20_000; i++)
        {
            if (i % 200 == 0) view.Turn((random.NextSingle() - .5f) * 4, (random.NextSingle() - .5f) * .3f);
            var before = view.Eye;
            view.Move(random.Next(4) == 0 ? -1 : 1, random.Next(-1, 2), random.Next(-1, 2), .05f, true);
            moved += Vector3.Distance(before, view.Eye);
            lowest = MathF.Min(lowest, view.AboveRelief);
        }

        if (entry.Access == SiteAccess.LookOnly) Check($"{entry.Id}: nothing moves the eye", view.Eye == start && moved == 0);
        else Check($"{entry.Id}: flies and stays clear of the relief", moved > 100 && lowest >= (scene.View is TileView ? TileView.Clearance : 5) - .001f, $"{moved / 1000:F1} km, lowest {lowest:F2} m");
        if (entry.Id == "olympus-pangboche" && scene.Bricks is { } boulders) Boulders(scene, boulders, folder);
        if (LandersCheck.Places.Contains(entry.Id))
        {
            LandersCheck.Place(scene, Check);
            LandersCheck.Damaged(entry, places, Check);
        }

        view.Reset();
        Check($"{entry.Id}: goes back to its first view", view.Eye == start);
        if (entry.Folder.Length > 0) Check($"{entry.Id}: a missing folder is refused", Refused(() => entry.Load(folder + "-absent")));
    }

    // Boulders taller than the camera's 5 m over the relief stand here: flown low on purpose, and measured against the stones themselves.
    private static void Boulders(SiteScene scene, SiteBricks site, string folder)
    {
        var tallest = site.Stones.Max(v => v.Position.Y);
        var tops = site.Stones.GroupBy(v => ((int)MathF.Floor(v.Position.X / 4), (int)MathF.Floor(v.Position.Z / 4))).ToDictionary(g => g.Key, g => g.Select(v => v.Position).ToArray());
        var (random, view, nearest, stopped) = (new Random(5), scene.View, float.MaxValue, 0);
        view.Reset();
        for (var i = 0; i < 40_000; i++)
        {
            if (i % 40 == 0) view.Turn((random.NextSingle() - .5f) * 3, 0);
            view.Move(1, 0, i % 3 == 0 ? -1 : 0, .05f, false);
            if (i % 6 == 0) view.Move(0, 0, view.Stopped ? 1 : 0, .1f, true);
            if (view.Stopped) stopped++;
            var eye = view.Eye;
            var (x, z) = ((int)MathF.Floor(eye.X / 4), (int)MathF.Floor(eye.Z / 4));
            for (var j = 0; j < 9; j++)
            {
                if (!tops.TryGetValue((x + (j % 3) - 1, z + (j / 3) - 1), out var near)) continue;
                foreach (var p in near) nearest = MathF.Min(nearest, Vector3.DistanceSquared(p, eye));
            }
        }

        Check("olympus-pangboche: the camera never flies into a boulder", MathF.Sqrt(nearest) >= .99f && stopped > 100, $"nearest {MathF.Sqrt(nearest):F2} m, stopped {stopped} times; the highest corner of a stone stands at {tallest:F1} m over the anchor");
        view.Reset();
        var low = scene.Shadow(view.Eye, 2048).Radius;
        for (var i = 0; i < 100; i++) view.Move(0, 0, 1, .1f, true);
        Check("olympus-pangboche: no dust is drawn in the air at 21 km; from high up the shadows cover the whole square", scene.ClearAir && low is > 100 and < 200 && scene.Shadow(view.Eye, 2048).Radius > 350 && view.AboveRelief > 60, $"{low:F0} m around the eye near the ground, {scene.Shadow(view.Eye, 2048).Radius:F0} m from {view.AboveRelief:F0} m up");
        var bare = Path.Combine(Path.GetTempPath(), "pangboche-bare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bare);
        foreach (var file in Directory.EnumerateFiles(folder)) File.Copy(file, Path.Combine(bare, Path.GetFileName(file)));
        var without = SiteCatalog.All.Single(e => e.Id == scene.Id).Load(bare);
        var quiet = Directory.Exists(Path.Combine(folder, QuietGround.Folder));
        Check("olympus-pangboche: without its bricks, the bare ground as before; the relief is the same either way", without.Bricks is null && without.Look == SiteLook.Plain && without.Near.AsSpan().SequenceEqual(scene.Near) != quiet && without.Around.AsSpan().SequenceEqual(scene.Around));
        if (quiet) QuietCheck.Pangboche(folder, without, scene, Check);
        Directory.Delete(bare, true);
    }

    private static void BricksStones(string tile, string bricks)
    {
        var terrain = TerrainTile.Load(tile);
        var ground = terrain.GroundLevelStage().Ground!;
        var site = SiteBricks.Load(bricks, terrain.SamplesSha256);
        var stones = SolidRocks.From([.. site.Stones.Select(v => v.Position)], ground);
        var stopping = stones.Rocks.Where(RoverDrive.Rocky.Stops).ToArray();
        Check("the bricks' stones are listed for the rover", stopping.Length > 0, $"{stones.Rocks.Count} listed, {stopping.Length} stop it, the highest {stones.Rocks.Max(r => r.Height) * 100:F0} cm");
        // Straight at stones within 60 m of the landing point, from 5 m before each, with the box rover.
        RoverDrive Go(SolidRocks? rocks, Vector3 from, float until)
        {
            var drive = Drive(rocks!, ground, from);
            for (var i = 0; i < 900 && drive.Blocked == RoverBlock.None && drive.Position.Z < until; i++) drive.Tick(new(1, 0));
            return drive;
        }

        (SolidRocks.Rock Rock, Vector3 Middle, RoverDrive With, RoverDrive Without)? witness = null;
        foreach (var rock in stopping.Where(r => new Vector2(r.Low.X, r.Low.Z).Length() < 60).Take(200))
        {
            var middle = (rock.Low + rock.High) / 2;
            var from = new Vector3(middle.X - 1.1f, 0, middle.Z - 5);
            from.Y = ground(from.X, -from.Z)!.Value;
            var drive = Go(stones, from, middle.Z);
            if (witness is null && drive.Blocked == RoverBlock.Rock && drive.Rock!.Value.Rock.Id == rock.Id && drive.Position.Z - from.Z > 2) witness = (rock, middle, drive, Go(null, from, middle.Z));
        }

        var (goal, with, without) = ((witness!.Value.Rock, witness.Value.Middle), witness.Value.With, witness.Value.Without);
        Check("a wheel stops at a stone of the bricks", with.Blocked == RoverBlock.Rock && with.Rock!.Value.Rock.Id == goal.Rock.Id, $"{with.Reason()}, {goal.Middle.Z - with.Position.Z:F2} m before its middle");
        Check("without the list the same way goes through it", without.Blocked == RoverBlock.None && without.Position.Z >= goal.Middle.Z);
        var straight = Go(stones, new(3, ground(3, 0)!.Value, 0), 200);
        DunesCheck.Run(bricks, terrain, ground, site, Check);
        Console.WriteLine($"     going straight from beside the landing point, the first stone of the bricks in the way is {straight.Position.Z:F1} m on");
    }

    private static bool Refused(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IOException) { return true; }
        return false;
    }

    private static IEnumerable<Vector3> Box(Vector3 low, Vector3 high)
    {
        Vector3 At(int i) => new((i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z);
        foreach (var (a, b, c, d) in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
            foreach (var i in new[] { a, b, c, a, c, d }) yield return At(i);
    }
}

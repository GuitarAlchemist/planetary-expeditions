using System.Diagnostics;
using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>The small dunes that a site draws over its ground: wheels go over them, Ingenuity lands beside them, the walker walks on them.</summary>
internal static partial class SolidRocksCheck
{
    // A dune across the way: a crest with two flanks that soften at the foot, in triangles of 10 cm.
    private static SolidRocks Dune(float height, float from, float width, float side = 6, Func<float, float, float?>? ground = null)
    {
        float Up(float z) => z <= from || z >= from + width ? -.02f : height * .5f * (1 - MathF.Cos(MathF.Tau * (z - from) / width));
        var corners = new List<Vector3>();
        for (var x = -side; x < side - .05f; x += .5f)
            for (var z = from - .1f; z < from + width + .1f; z += .1f)
            {
                Vector3 a = new(x, Up(z), z), b = new(x + .5f, Up(z), z), c = new(x, Up(z + .1f), z + .1f), d = new(x + .5f, Up(z + .1f), z + .1f);
                corners.AddRange([a, c, b, b, c, d]);
            }

        return SolidRocks.Dunes(corners, ground ?? ((_, _) => 0));
    }

    private static float Crest(SolidRocks dune) => dune.Rocks.Max(r => r.High.Y);

    private static void InventedDunes()
    {
        var low = Dune(.3f, 3, 4);
        Check("a dune is kept by the square metre, foot and all", low.Rocks.All(r => r.Sand && r.Width < 1.7f) && low.Rocks.Count > 40 && MathF.Abs(Crest(low) - .3f) < .002f && low.Rocks.Min(r => r.Height) < .2f, $"{low.Rocks.Count} pieces, {low.Rocks.Max(r => r.Width):F2} m wide, crest {Crest(low):F4} m, lowest {low.Rocks.Min(r => r.Height) * 100:F1} cm");
        foreach (var height in new[] { .05f, .3f, .40f })
            foreach (var stick in new[] { Ahead, Back })
            {
                var dune = Dune(height, stick.Forward > 0 ? 3 : -7, 4);
                var drive = Roller(dune);
                var deepest = 0f;
                var slip = 0f;
                float[] turned = new float[6], gone = new float[6];
                var pass = Over(drive, stick, 1500, i =>
                {
                    if (i % 10 == 0) deepest = MathF.Max(deepest, InSand(drive, dune));
                });
                var watched = Watch(Roller(dune), stick, 1500);
                for (var w = 0; w < 6; w++) slip = MathF.Max(slip, MathF.Abs((MathF.Abs(watched.Turned[w]) * BoxRadius) - watched.Gone[w]) / watched.Gone[w]);
                Check($"{(stick.Forward > 0 ? "ahead" : "backwards")}, it goes over a dune of {height * 100:F0} cm on its surface", !pass.Refused && MathF.Abs(pass.Highest - height) < .02f && deepest < .006f && slip < .02f && drive.Arms is null && pass.Gone > 11.5f,
                    $"highest wheel {pass.Highest * 100:F1} cm, {deepest * 1000:F1} mm in the sand, {pass.FastestRise * 1000:F0} mm a tick, leaning {pass.Lean:F0} degrees");
            }

        var drives = Roller(Dune(.3f, 3, 4));
        Over(drives, Ahead, 500);
        var up = drives.Lifts.Max();
        Over(drives, default, 200);
        Check("let go on a flank it stands there, on the sand", up > .1f && MathF.Abs(drives.Lifts.Max() - up) < .01f && drives.Blocked == RoverBlock.None, $"{drives.Lifts.Max() * 100:F0} cm up");

        var parked = Roller(null);
        var dune30 = Dune(.3f, -2, 5);
        parked.Rocks = dune30;
        var put = parked.Lifts.Max();
        var sunk = InSand(parked, dune30);
        Over(parked, Ahead, 1200);
        Check("parked where a dune is, it is put on the dune, and drives off it", put is > .25f and < .3f && sunk < .006f && parked.Lifts.Max() == 0 && parked.Position.Z > 9.5f && parked.Position.Y == 0, $"{put * 100:F0} cm up, {sunk * 1000:F1} mm in the sand; then {parked.Position.Z:F1} m");
        parked = Roller(null);
        parked.Rocks = Stones(Stone(1.06f, 1.1f, .3f)).And(Dune(.1f, -2, 5));
        Check("with a larger stone in its wheel too, it is still put on the dune", parked.Lifts.Max() is > .05f and < .12f);

        var leaping = Roller(Dune(.4f, 3, 4));
        Check("a leap of 12 m goes over a dune too, and no dune counts as a rock that always stops it", leaping.Move(new(0, 12), 0) == RoverBlock.None && leaping.Position.Z == 12 && leaping.Lifts.All(l => l == 0) && !leaping.Rocks!.Rocks.Any(RoverDrive.Stops), leaping.Reason());

        var tall = Roller(Dune(.8f, 3, 5));
        Over(tall, Ahead, 1500);
        Check("a dune of 80 cm stops it, by name", tall.Blocked == RoverBlock.Rock && tall.Reason().StartsWith("dune ", StringComparison.Ordinal) && tall.Reason(true).StartsWith("dune ", StringComparison.Ordinal) && tall.Position.Z < 5, $"{tall.Reason(true)} at z {tall.Position.Z:F1}");
        var plain = Climber(Dune(.3f, 3, 4), arms: false);
        Over(plain, Ahead, 1500);
        Check("without its arms it stops before the dune, as at a rock", plain.Blocked == RoverBlock.Rock && plain.Reason().StartsWith("dune ", StringComparison.Ordinal) && plain.Position.Z is > .5f and < 3);

        var both = Stones(Stone(1.1f, 5, .45f, .3f)).And(Dune(.3f, 3, 4));
        var half = Roller(both);
        Over(half, Ahead, 1500);
        Check("a rock half buried in a dune still stops it if it is too high", half.Blocked == RoverBlock.Rock && half.Reason().StartsWith("rock 45", StringComparison.Ordinal), half.Reason());

        // Ingenuity, over the crest of a dune 4 m wide, then of one 9 m wide.
        var flight = Fly(null);
        flight.Launch();
        Run(flight, 1.5f);
        flight.Rocks = Dune(.3f, -2, 4);
        var landing = flight.Land();
        var why = flight.Reason(true);
        Run(flight, 25);
        Check("Ingenuity lands beside a dune, not in it", landing && !flight.Active && why.StartsWith("dune ", StringComparison.Ordinal) && MathF.Abs(flight.Position.Z) is > 1f and < 3.2f && flight.Position.Y < .01f, $"{MathF.Abs(flight.Position.Z):F2} m aside: {why}");
        flight = Fly(null);
        flight.Launch();
        Run(flight, 1.5f);
        flight.Rocks = Dune(.4f, -5, 10);
        Check("or refuses, in the air, if the dune is too wide", !flight.Land() && flight.Active && flight.Reason().StartsWith("dune ", StringComparison.Ordinal), flight.Reason());

        // The walker.
        foreach (var height in new[] { .1f, .44f })
        {
            var dune = Dune(height, -7, 4);
            var (walker, off, highest, jump) = (Walker(dune), 0f, 0f, 0f);
            var stopped = false;
            for (var i = 0; i < 600; i++)
            {
                var was = walker.Eye;
                Walk(walker, 1);
                stopped |= walker.Stopped is not null;
                var sand = MathF.Max(0, dune.Top(walker.Eye.X, walker.Eye.Z) ?? 0);
                off = MathF.Max(off, MathF.Abs(walker.Eye.Y - WalkCamera.EyeHeight - sand));
                highest = MathF.Max(highest, walker.Eye.Y - WalkCamera.EyeHeight);
                jump = MathF.Max(jump, MathF.Abs(walker.Eye.Y - was.Y));
            }

            Check($"the walker walks over a dune of {height * 100:F0} cm, on its surface", !stopped && off < 1e-3f && MathF.Abs(highest - height) < .01f && walker.Eye.Z < -8, $"{highest * 100:F0} cm up, {jump * 1000:F0} mm a frame at most");
        }

        var stone = Walker(Stones(Stone(0, -5, .7f, .6f)).And(Dune(.3f, -7, 4)));
        Walk(stone, 600);
        Check("a stone on the dune still stops the walker", stone.Eye.Z > -4.9f && stone.Eye.Z < -3, $"z {stone.Eye.Z:F2}, {stone.Reason()}");
    }

    // How deep the sand is in a wheel, by the rim's own corners against the drawn surface.
    private static float InSand(RoverDrive drive, SolidRocks dune)
    {
        if (drive.Motion is null) return 0;
        var deepest = 0f;
        for (var w = 0; w < 6; w++)
            foreach (var corner in Drum(new(BoxArms.Middles[w].X, BoxArms.Middles[w].Z)))
            {
                var p = Vector3.Transform(corner, PartOf(drive, w));
                if (dune.Top(p.X, p.Z) is { } top) deepest = MathF.Max(deepest, top - p.Y);
            }

        return deepest;
    }

    private static void BricksDunes(string assets, Stage stage, SolidRocks stones, SiteBricks site)
    {
        if (site.Dunes.Length == 0) return;
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "1");
        var ground = stage.Ground!;
        var began = Stopwatch.GetTimestamp();
        var dunes = SolidRocks.Dunes([.. site.Dunes.Select(v => v.Position)], ground);
        var listing = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        var all = stones.And(dunes);
        Environment.SetEnvironmentVariable(SiteStones.DunesVariable, null);
        SiteStones.Found(site);
        var given = SiteStones.With(SolidRocks.From([], ground), ground)!;
        Check("dunes: the app gives them to the robots with the stones, when they are switched on", given.Rocks.Count(r => r.Sand) == dunes.Rocks.Count && stones.Rocks.All(r => !r.Sand));
        Check("dunes: every drawn corner over the ground is in the list", site.Dunes.All(v => ground(v.Position.X, -v.Position.Z) is not { } g || v.Position.Y <= g || dunes.Top(v.Position.X, v.Position.Z) >= v.Position.Y - .001f || Close(v.Position)), $"{dunes.Rocks.Count} square metres, {dunes.Rocks.Max(r => r.Height) * 100:F0} cm at most, listed in {listing:F0} ms");
        bool Close(Vector3 p) => new[] { (.002f, 0f), (-.002f, 0f), (0f, .002f), (0f, -.002f) }.Any(o => dunes.Top(p.X + o.Item1, p.Z + o.Item2) >= p.Y - .01f);

        // Across the highest dunes with the drawn rover, from eight sides each.
        var robots = new RobotPilot(assets, stage);
        var mesh = robots.RoverMesh();
        var crests = new List<SolidRocks.Rock>();
        foreach (var piece in dunes.Rocks.OrderByDescending(r => r.Height))
            if (crests.Count < 12 && crests.All(c => Vector2.Distance(Middle(c), Middle(piece)) > 12) && Middle(piece).Length() < 150) crests.Add(piece);
        var (over, stopped, deepest, looks, highest, red) = (0, new List<string>(), 0f, 0, 0f, 0f);
        foreach (var crest in crests)
            for (var way = 0; way < 4; way++)
            {
                var heading = way * MathF.PI / 2;
                var ahead = new Vector2(-MathF.Sin(heading), MathF.Cos(heading));
                foreach (var known in new[] { stones, all })
                {
                    var drive = robots.CreateRoverDrive(stage, null)!;
                    drive.Enter(default);
                    if (drive.Move(Middle(crest) - (ahead * 6), MathF.IEEERemainder(heading, MathF.Tau)) != RoverBlock.None) break;
                    drive.Rocks = known;
                    if (ReferenceEquals(known, all) && drive.Lifts.Max() == 0 && dunes.Rocks.Any(r => Vector2.Distance(Middle(r), Middle(drive.Position)) < 1)) Console.WriteLine($"     {crests.IndexOf(crest)} {way}: not lifted, {drive.Reason()}");
                    var pass = Over(drive, Ahead, 1440, i =>
                    {
                        if (i < 120 || i % 180 != 0) return;
                        var worst = 0f;
                        foreach (var run in robots.Suspension!.Runs.Where(r => r.Wheel >= 0))
                            for (var v = run.First; v < run.First + run.Count; v += 4)
                            {
                                var p = Drawn(robots, drive, run, mesh[v].Position);
                                if (dunes.Top(p.X, p.Z) is { } top && top > ground(p.X, -p.Z)) worst = MathF.Max(worst, top - p.Y);
                            }

                        if (ReferenceEquals(known, stones)) red = MathF.Max(red, worst);
                        else (deepest, looks) = (MathF.Max(deepest, worst), looks + 1);
                    });
                    if (ReferenceEquals(known, stones)) continue;
                    highest = MathF.Max(highest, pass.Highest);
                    if (pass.Refused) stopped.Add(drive.Reason() is { Length: > 0 } why ? why : drive.Blocked.ToString());
                    else over++;
                }
            }

        Check("dunes RED and GREEN: the drawn wheels went through them, and now roll on them", red > .2f && deepest < .02f && looks > 100, $"{red * 100:F0} cm in the sand before, {deepest * 1000:F0} mm now in {looks} looks; {over} ways of 12 m over the highest dunes, {stopped.Count} stopped ({string.Join("; ", stopped.Distinct().Take(6))}); highest wheel {highest * 100:F0} cm");

        // The walker, over the same dunes.
        var (off, before, steepest) = (0f, 0f, 0f);
        foreach (var crest in crests)
        {
            var eye = Middle(crest) + new Vector2(0, 6);
            if (ground(eye.X, -eye.Y) is not { } feet) continue;
            var start = new Vector3(eye.X, feet + WalkCamera.EyeHeight, eye.Y);
            var walker = new WalkCamera(stage with { Eye = start, Target = start - Vector3.UnitZ }) { Rocks = all };
            for (var i = 0; i < 900; i++)
            {
                var was = walker.Eye;
                walker.Walk(1, 0, 1f / 60);
                if (walker.Eye == was) continue;
                var g = ground(walker.Eye.X, -walker.Eye.Z)!.Value;
                var surface = MathF.Max(g, dunes.Top(walker.Eye.X, walker.Eye.Z) ?? g);
                off = MathF.Max(off, MathF.Abs(walker.Eye.Y - WalkCamera.EyeHeight - surface));
                before = MathF.Max(before, surface - g);
                if (i > 0) steepest = MathF.Max(steepest, MathF.Abs(walker.Eye.Y - was.Y) / new Vector2(walker.Eye.X - was.X, walker.Eye.Z - was.Z).Length());
            }
        }

        Check("dunes: the walker's feet stay on the surface that is drawn", off < .002f && before > .2f, $"at most {off * 1000:F1} mm off; {before * 100:F0} cm of sand over the feet before; steepest {float.RadiansToDegrees(MathF.Atan(steepest)):F0} degrees");

        var (beside, refused, inSand) = (0, 0, 0f);
        foreach (var crest in crests)
        {
            var place = Middle(crest);
            var floor = ground(place.X, -place.Y)!.Value;
            var flight = new DroneFlight(new(place.X, floor, place.Y), new(1000, 0, 1000), ground) { Underside = robots.HelicopterUnderside(), Rocks = all };
            if (!flight.CanStand(place, out var hit) && hit?.Rock.Sand == true) beside++;
            else refused++;
        }

        Check("dunes: Ingenuity does not stand in one", beside == crests.Count, $"{beside} of {crests.Count} crests refused as a place to stand");

        // And wherever it is asked to land around its first place.
        var random = new Random(22);
        var (there, aside, no, bad) = (0, 0, 0, 0);
        for (var i = 0; i < 150; i++)
        {
            var place = new Vector2((random.NextSingle() - .5f) * 120, (random.NextSingle() - .5f) * 120);
            if (ground(place.X, -place.Y) is not { } floor) continue;
            var flight = new DroneFlight(new(place.X, floor, place.Y), new(1000, 0, 1000), ground) { Underside = robots.HelicopterUnderside(), Rocks = all };
            flight.Launch();
            Run(flight, 2);
            if (!flight.Land()) { no++; continue; }
            Run(flight, 25);
            if (flight.Active || all.Deepest(flight.Underside!, Standing(flight), DroneFlight.Rocky) is not null) bad++;
            else if (Vector2.Distance(place, Middle(flight.Position)) > .01f) aside++;
            else there++;
        }

        Check("dunes: wherever it lands, Ingenuity stands clear of sand and stones", bad == 0 && there + aside > 100, $"{there} times where it was, {aside} times aside, {no} times refused");

        var samples = new List<double>();
        var timed = robots.CreateRoverDrive(stage, null)!;
        timed.Enter(default);
        timed.Move(Middle(crests[0]) - new Vector2(0, 5), 0);
        timed.Rocks = all;
        for (var i = 0; i < 4000; i++)
        {
            began = Stopwatch.GetTimestamp();
            timed.Tick(i / 1200 % 2 == 0 ? Ahead : Back);
            samples.Add(Stopwatch.GetElapsedTime(began).TotalMicroseconds);
        }

        samples.Sort();
        Check("dunes: a tick on one stays far below a frame", samples[3800] < 4000, $"p50 {samples[2000]:F0} us, p95 {samples[3800]:F0} us, p99 {samples[3960]:F0} us, this processor only");
    }
}

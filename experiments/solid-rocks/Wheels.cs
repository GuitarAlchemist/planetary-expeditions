using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>The wheels turn as far as they go, and the corner ones are steered along their way.</summary>
internal static partial class SolidRocksCheck
{
    private const float BoxRadius = .2634f;

    private static RoverDrive Roller(SolidRocks? rocks, bool steering = true, Func<float, float, float?>? ground = null)
    {
        var plain = Climber(null, ground);
        var drive = new RoverDrive(Vector3.Zero, [.. BoxArms.Middles.Select(m => m with { Y = 0 })], ground ?? ((_, _) => 0), null, BoxRover()) { Suspension = plain.Suspension, Rolling = BoxArms, Steering = steering, Rocks = rocks };
        drive.Enter(default);
        return drive;
    }

    // Ticks, and what each wheel has turned in all, its middle has covered, and gone sideways to its own plane.
    private static (float[] Turned, float[] Gone, float[] Aside, bool Back) Watch(RoverDrive drive, RoverDrive.Stick stick, int ticks, int skip = 0)
    {
        var (turned, gone, aside, back) = (new float[6], new float[6], new float[6], false);
        for (var i = 0; i < ticks; i++)
        {
            float[] was = [.. drive.Rolls ?? new float[6]];
            Vector3[] from = [.. Enumerable.Range(0, 6).Select(w => MiddleOf(drive, w))];
            drive.Tick(stick);
            for (var w = 0; w < 6; w++)
            {
                if (i < skip || drive.Rolls is null) continue;
                var by = MathF.IEEERemainder(drive.Rolls[w] - was[w], MathF.Tau);
                var d = MiddleOf(drive, w) - from[w];
                turned[w] += by;
                gone[w] += d.Length();
                aside[w] += MathF.Abs(Vector3.Dot(d, Vector3.TransformNormal(Vector3.UnitX, PartOf(drive, w))));
                back |= by * stick.Forward < -1e-5f;
            }
        }

        return (turned, gone, aside, back);
    }

    private static Matrix4x4 PartOf(RoverDrive drive, int wheel) => RoverSuspension.Neck(wheel) is >= 0 and var neck && drive.Necks is { } necks ? necks[neck]
        : drive.Arms?[(wheel / 3 * 2) + (wheel % 3 == 2 ? 0 : 1)] ?? drive.Motion ?? Matrix4x4.Identity;

    private static Vector3 MiddleOf(RoverDrive drive, int wheel) => Vector3.Transform(BoxArms.Middles[wheel], PartOf(drive, wheel));

    private static void InventedWheels()
    {
        foreach (var stick in new[] { Ahead, Back })
        {
            var flat = Watch(Roller(Stones()), stick, 1200);
            Check($"{(stick.Forward > 0 ? "ahead" : "backwards")} on even ground each wheel turns once for each time around it", flat.Turned.All(t => MathF.Abs((t * stick.Forward) - (10 / BoxRadius)) < .02f), $"{flat.Turned[0] / MathF.Tau:F2} turns in 10 m, {10 / BoxRadius / MathF.Tau:F2} expected");
        }

        foreach (var stick in new[] { Ahead, Back })
        {
            var rocks = Stones(Stone(1.1f, 4 * stick.Forward, .3f));
            var drive = Roller(rocks);
            var over = Watch(drive, stick, 1500);
            var on = Enumerable.Range(0, 6).All(w => MathF.Abs(MathF.Abs(over.Turned[w] * BoxRadius) - over.Gone[w]) < .02f * over.Gone[w]);
            Check($"{(stick.Forward > 0 ? "ahead" : "backwards")} over a 30 cm rock no wheel slips or turns the wrong way", on && !over.Back && over.Gone[3] > over.Gone[0] + .2f && over.Gone[5] > over.Gone[2] + .2f,
                $"left {over.Gone[5]:F2} m and {MathF.Abs(over.Turned[5]) * BoxRadius:F2} m turned, right {over.Gone[2]:F2} m and {MathF.Abs(over.Turned[2]) * BoxRadius:F2} m");
        }

        var stopped = Roller(Stones(Stone(1.1f, 4, .5f)));
        Over(stopped, Ahead, 900);
        float[] held = [.. stopped.Rolls!];
        Over(stopped, Ahead, 60);
        Over(stopped, default, 60);
        Check("refused or let go, every wheel stands still", stopped.Rolls!.SequenceEqual(held));

        var halfway = Roller(Stones(Stone(1.1f, 4, .35f)));
        for (var i = 0; i < 1500 && halfway.Lifts[5] < .15f; i++) halfway.Tick(Ahead);
        var sinking = Watch(halfway, default, 120);
        Check("let go halfway up a rock's face, the wheel rolls back down", halfway.Lifts[5] == 0 && sinking.Turned[5] < -.3f, $"{float.RadiansToDegrees(sinking.Turned[5]):F0} degrees");
        halfway = Roller(Stones(Stone(1.1f, 4, .35f)));
        for (var i = 0; i < 1500 && halfway.Lifts[5] < .355f; i++) halfway.Tick(Ahead);
        Over(halfway, default, 60);
        held = [.. halfway.Rolls!];
        Over(halfway, default, 60);
        Check("let go on top, it stands still there", halfway.Rolls!.SequenceEqual(held) && halfway.Lifts[5] > .34f, $"{halfway.Lifts[5] * 100:F1} cm up");

        var spot = Roller(Stones(), steering: false);
        var scraped = Watch(spot, Right, 300);
        Check("turning right on the spot, the left wheels go ahead and the right ones back", scraped.Turned.Select((t, w) => w < 3 ? -t : t).All(t => t > 1) && spot.Steers.All(s => s == 0) && spot.Necks is null);
        spot = Roller(Stones());
        var steered = Watch(spot, Right, 300, skip: 60);
        Check("steered, the corner wheels no longer scrape sideways", Enumerable.Range(0, 6).Where(w => w % 3 != 1).All(w => steered.Aside[w] < .02f * steered.Gone[w]) && scraped.Aside[0] > .5f * scraped.Gone[0]
            && MathF.Abs(MathF.Abs(steered.Turned[5]) * BoxRadius / steered.Gone[5] - 1) < .02f && spot.Steers[1] == 0 && spot.Steers[4] == 0,
            $"aside {steered.Aside[5] / steered.Gone[5] * 100:F1} % of the way, {scraped.Aside[5] / scraped.Gone[5] * 100:F0} % unsteered; {string.Join(" ", spot.Steers.Select(s => $"{float.RadiansToDegrees(s):F0}"))} degrees");

        spot = Roller(Stones());
        var quickest = 0f;
        for (var i = 0; i < 120; i++)
        {
            float[] had = [.. spot.Steers];
            spot.Tick(Right);
            quickest = MathF.Max(quickest, spot.Steers.Select((s, w) => MathF.Abs(s - had[w])).Max());
        }

        Check("they take their time to turn that far", quickest is > 0 and < .04f, $"at most {float.RadiansToDegrees(quickest) * 60:F0} degrees a second");

        var leap = Roller(Stones(Stone(1.1f, 4, .3f), Stone(-1.1f, 6, .5f)));
        Check("a refused leap leaves the wheels as they were", leap.Move(new(0, 8), 0) == RoverBlock.Rock && leap.Rolls is null or [0, 0, 0, 0, 0, 0] && leap.Steers.All(s => s == 0) && leap.Necks is null);
        Over(leap, Ahead, 60);
        held = [.. leap.Rolls!];
        Check("also once they have turned", leap.Move(new(0, 8), .1f) == RoverBlock.Rock && leap.Rolls!.SequenceEqual(held) && leap.Steers.All(s => s == 0));

        foreach (var turn in new[] { new RoverDrive.Stick(1, 1), new(1, -1), new(-1, 1) })
        {
            var bend = Watch(Roller(Stones()), turn, 600, skip: 120);
            var outer = turn.Turn * turn.Forward > 0 ? 3 : 0; // to the right the left wheels have the longer way; backwards the other way round
            Check($"in a bend ({turn.Forward}, {turn.Turn}) the outer wheels turn faster, each along its way", Enumerable.Range(0, 3).All(k => MathF.Abs(bend.Turned[outer + k]) > 1.5f * MathF.Abs(bend.Turned[3 - outer + k]))
                && Enumerable.Range(0, 6).Where(w => w % 3 != 1).All(w => bend.Aside[w] < .02f * bend.Gone[w] && MathF.Abs(MathF.Abs(bend.Turned[w]) * BoxRadius - bend.Gone[w]) < .02f * bend.Gone[w]),
                $"outer front {MathF.Abs(bend.Turned[outer + 2]) / MathF.Tau:F1} turns, inner {MathF.Abs(bend.Turned[5 - outer]) / MathF.Tau:F1}");
        }

        var last = Roller(Stones());
        Over(last, Right, 100);
        var before = last.Steers.ToArray();
        Over(last, default, 60);
        var kept = last.Steers.SequenceEqual(before);
        Over(last, Ahead, 120);
        Check("standing, the wheels keep their steering; driving straight, they come straight", kept && last.Steers.All(s => s == 0) && last.Necks is null);

        // The way, the heights and the refusals do not depend on any of it, as long as nothing is steered.
        float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));
        RoverDrive was = Climber(SolidRocks.From([], Hills), Hills), now = Roller(SolidRocks.From([], Hills), ground: Hills);
        SolidRocks field = Stones([.. Enumerable.Range(0, 30).Select(i => Stone(((i * 37) % 11 * .35f) - 1.8f, 3 + (i * .8f), .06f + ((i * 13) % 10 * .025f), .3f))]);
        RoverDrive wasRocky = Climber(field), nowRocky = Roller(field);
        var (same, sameRocky) = (true, true);
        for (var i = 0; i < 2000; i++)
        {
            RoverDrive.Stick stick = new(i % 700 < 500 ? 1 : -1, i % 300 < 90 ? 1 : 0), straight = new(i % 900 < 700 ? 1 : -1, 0);
            was.Tick(stick);
            now.Tick(stick);
            same &= was.Motion == now.Motion && was.Blocked == now.Blocked;
            wasRocky.Tick(straight);
            nowRocky.Tick(straight);
            sameRocky &= wasRocky.Motion == nowRocky.Motion && wasRocky.Blocked == nowRocky.Blocked && wasRocky.Lifts.SequenceEqual(nowRocky.Lifts);
        }

        Check("the route over open ground is the same to the last bit", same);
        Check("and so is every contact with a rock while it drives straight", sameRocky && nowRocky.Lifts.Count == 6 && nowRocky.Position.Z > 3, $"z {nowRocky.Position.Z:F1}");
    }

    // Where a vertex of the parked mesh is drawn: what the vertex stage and the push constants do together.
    private static Vector3 Drawn(RobotPilot robots, RoverDrive drive, RoverSuspension.Run run, Vector3 at)
    {
        if (run.Wheel >= 0 && drive.Rolls is { } rolls && robots.RoverAxles is { } axles)
            at = axles.Middles[run.Wheel] + Vector3.Transform(at - axles.Middles[run.Wheel], Quaternion.CreateFromAxisAngle(axles.Axle, rolls[run.Wheel]));
        var part = run.Part;
        return Vector3.Transform(at, part == 0 ? drive.Motion!.Value : part <= RoverSuspension.Arms ? drive.Arms?[part - 1] ?? drive.Motion!.Value
            : drive.Necks?[part - 1 - RoverSuspension.Arms] ?? drive.Arms?[((part - 1 - RoverSuspension.Arms) / 2 * 2) + (1 - ((part - 1) % 2))] ?? drive.Motion!.Value);
    }

    private static void EngineWheels(string assets, string terrain)
    {
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "1");
        var stage = TerrainTile.Load(terrain).GroundLevelStage();
        var robots = new RobotPilot(assets, stage);
        var (mesh, arms, axles) = (robots.RoverMesh(), robots.Suspension!, robots.RoverAxles!.Value);
        var wheels = Enumerable.Range(0, 6).Select(w => arms.Runs.Where(r => r.Wheel == w).SelectMany(r => Enumerable.Range(r.First, r.Count)).Select(v => mesh[v].Position - axles.Middles[w]).ToArray()).ToArray();
        Check("what turns are the six treads with their spokes, and nothing of the arms", wheels.All(w => w.Length == 34_008) && arms.Runs.Where(r => r.Wheel >= 0).All(r => r.First >= 394_515) && arms.Runs.Where(r => r.Wheel < 0).All(r => r.First + r.Count <= 394_515));

        // A wheel turned by a sixth covers itself, and its rim keeps its distance: both say where its middle really is.
        var worst = 0f;
        var round = 0f;
        foreach (var wheel in wheels)
        {
            float Far(Vector3 p) => (p - (axles.Axle * Vector3.Dot(p, axles.Axle))).Length();
            var rim = wheel.Where(p => Far(p) > .262f).ToArray();
            var ahead = Vector3.Normalize(Vector3.Cross(axles.Axle, Vector3.UnitY));
            var up = Vector3.Cross(ahead, axles.Axle);
            var sectors = rim.GroupBy(p => (int)((MathF.Atan2(Vector3.Dot(p, ahead), Vector3.Dot(p, up)) + MathF.PI) / MathF.Tau * 24) % 24).Select(g => g.Max(Far)).ToArray();
            round = MathF.Max(round, sectors.Length == 24 ? sectors.Max() - sectors.Min() : 9);
            var known = wheel.Select(Cell).ToHashSet();
            var sixth = Quaternion.CreateFromAxisAngle(axles.Axle, MathF.PI / 3);
            worst = MathF.Max(worst, wheel.Where(p => Far(p) > .1f).Count(p => !Near(known, Vector3.Transform(p, sixth))) / (float)wheel.Length);
        }

        Check("they turn around their own middle", round < .0005f && worst < .01f, $"the rim is round to {round * 1000:F2} mm; {worst * 100:F1} % of a wheel has no twin a sixth of a turn on");

        // Bends and turns on the spot among the rocks, seen in the drawn mesh.
        var rocks = stage.BuildMesh(new LandingMarker(0, 0)).Rocks!;
        var (deepest, looks, raised, lowest, highest) = (0f, 0, 0, 9f, -9f);
        var random = new Random(5);
        for (var start = 0; start < 12; start++)
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Enter(default);
            var near = rocks.Rocks.Where(r => r.Height < .38f).OrderByDescending(r => r.Height).ElementAt(start);
            if (drive.Move(Middle(near) - new Vector2(1.06f, 2.2f), 0) != RoverBlock.None) continue;
            drive.Rocks = rocks;
            for (var i = 0; i < 700; i++)
            {
                RoverDrive.Stick stick = new(i % 240 < 180 ? 1 : 0, (i / 80 % 3) - 1);
                drive.Tick(stick);
                if (i % 70 != 35 || i < 100) continue;
                looks++;
                if (drive.Arms is not null) raised++;
                foreach (var run in arms.Runs.Where(r => r.Wheel >= 0))
                    for (var v = run.First; v < run.First + run.Count; v += 2)
                    {
                        var p = Drawn(robots, drive, run, mesh[v].Position);
                        if (rocks.Top(p.X, p.Z) is { } top) deepest = MathF.Max(deepest, top - p.Y);
                    }
                for (var w = 0; w < 6; w++)
                {
                    // The lowest corner of a drawn wheel that stands on the ground.
                    if (drive.Lifts[w] > .001f) continue;
                    var low = arms.Runs.Where(r => r.Wheel == w).SelectMany(r => Enumerable.Range(r.First, r.Count).Where(v => v % 5 == 0).Select(v => Drawn(robots, drive, r, mesh[v].Position))).MinBy(p => p.Y);
                    var gap = low.Y - stage.Ground!(low.X, -low.Z)!.Value;
                    (lowest, highest) = (MathF.Min(lowest, gap), MathF.Max(highest, gap));
                }
            }
        }

        Check("steered and turning, no corner of a drawn wheel is in a rock", raised > 10 && deepest < .012f, $"at most {deepest * 1000:F1} mm in {looks} looks, {raised} of them with a wheel up");
        Check("and they stand on the ground as close as before", lowest > -.06f && highest < .085f, $"{lowest * 1000:F0} to {highest * 1000:F0} mm");

        Check("wheel and angle come through one number", Enumerable.Range(0, 6).All(w => new[] { -MathF.PI, -1, 0, 1e-3f, 3.14159f }.All(a => PilotShaderSources.RolledWheel(w, a) is var code && (int)(code / 16) == w && MathF.Abs((code % 16) - 8 - a) < 1e-5f)));

        (int, int, int) Cell(Vector3 p) => ((int)MathF.Round(p.X * 1000), (int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000));
        bool Near(HashSet<(int, int, int)> known, Vector3 p)
        {
            var (x, y, z) = Cell(p);
            for (var a = -1; a <= 1; a++)
                for (var b = -1; b <= 1; b++)
                    for (var c = -1; c <= 1; c++)
                        if (known.Contains((x + a, y + b, z + c))) return true;
            return false;
        }
    }
}

using System.Diagnostics;
using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>Perseverance going over rocks with its own rockers and bogies.</summary>
internal static partial class SolidRocksCheck
{
    // Round wheels where the model has them, plain arms high over them, and a body at 65 cm.
    private static readonly RoverSuspension BoxArms = RoverSuspension.Of(
        [[.. Box(new(-.6f, .65f, -1.4f), new(.6f, 1, 1.3f))], Beam(-.7f, .21f, 1.1f), Beam(-.8f, -1.17f, -.09f), Beam(.7f, .21f, 1.1f), Beam(.8f, -1.17f, -.09f)],
        [.. new[] { new Vector2(-1.06f, -1.165f), new(-1.18f, -.09f), new(-1.06f, 1.095f), new(1.06f, -1.165f), new(1.18f, -.09f), new(1.06f, 1.095f) }.Select(Drum)]);

    private static IReadOnlyList<Vector3> Beam(float x, float from, float to) => [.. Box(new(x - .04f, .6f, from), new(x + .04f, .7f, to))];

    private static Vector3[] Drum(Vector2 at) => [.. Enumerable.Range(0, 48).SelectMany(i =>
    {
        Vector3 Rim(int k, float side) => new(at.X + (side * .168f), .2634f - (.2634f * MathF.Cos(MathF.Tau * k / 48)), at.Y + (.2634f * MathF.Sin(MathF.Tau * k / 48)));
        return new[] { Rim(i, -1), Rim(i, 1), Rim(i + 1, 1), Rim(i, -1), Rim(i + 1, 1), Rim(i + 1, -1) };
    })];

    private static RoverDrive Climber(SolidRocks? rocks, Func<float, float, float?>? ground = null, bool arms = true)
    {
        Vector3[] contacts = [new(-1.06f, 0, -1.165f), new(-1.18f, 0, -.09f), new(-1.06f, 0, 1.095f), new(1.06f, 0, -1.165f), new(1.18f, 0, -.09f), new(1.06f, 0, 1.095f)];
        var drive = new RoverDrive(Vector3.Zero, contacts, ground ?? ((_, _) => 0), null, BoxRover()) { Suspension = arms ? BoxArms : null, Rocks = rocks };
        drive.Enter(default);
        return drive;
    }

    private readonly record struct Pass(float Highest, float FastestRise, float Lean, float Gone, bool Refused);

    private static Pass Over(RoverDrive drive, RoverDrive.Stick stick, int ticks, Action<int>? each = null)
    {
        var (highest, rise, lean, refused, start) = (0f, 0f, 1f, false, drive.Position);
        for (var i = 0; i < ticks; i++)
        {
            var before = drive.Lifts.ToArray();
            drive.Tick(stick);
            refused |= drive.Blocked != RoverBlock.None;
            for (var w = 0; w < before.Length; w++) rise = MathF.Max(rise, drive.Lifts[w] - before[w]);
            highest = MathF.Max(highest, drive.Lifts.Max());
            if (drive.Motion is { } motion) lean = MathF.Min(lean, motion.M22);
            each?.Invoke(i);
        }

        return new(highest, rise, float.RadiansToDegrees(MathF.Acos(MathF.Min(1, lean))), Vector3.Distance(start, drive.Position), refused);
    }

    private static void InventedClimb()
    {
        // The arms alone.
        var random = new Random(40);
        var (off, open) = (0f, 0f);
        Vector3[] rest = [.. BoxArms.Solve(new float[6]).Middles];
        for (var i = 0; i < 400; i++)
        {
            var lifts = Enumerable.Range(0, 6).Select(_ => random.NextSingle() * .4f).ToArray();
            var shape = BoxArms.Solve(lifts);
            for (var w = 0; w < 6; w++) off = MathF.Max(off, MathF.Abs(shape.Middles[w].Y - rest[w].Y - lifts[w]));
            for (var side = 0; side < 2; side++)
            {
                var (hub, joint) = (new Vector3(side == 0 ? -.7f : .7f, .89f, .21f), new Vector3(side == 0 ? -.8f : .8f, .665f, -.54f));
                open = MathF.Max(open, Vector3.Distance(Vector3.Transform(hub, shape.Body), Vector3.Transform(hub, shape.Arms[side * 2])));
                open = MathF.Max(open, Vector3.Distance(Vector3.Transform(joint, shape.Arms[side * 2]), Vector3.Transform(joint, shape.Arms[(side * 2) + 1])));
            }
        }

        Check("the arms put each wheel at any height up to 40 cm, and stay joined", off < 1e-4f && open < 1e-4f, $"at most {off * 1000:F2} mm off, joints open {open * 1000:F3} mm");
        var one = BoxArms.Solve([0, 0, .2f, 0, 0, 0]);
        Check("one front wheel 20 cm up leans the body, but far less", Vector3.Transform(new(0, .89f, .21f), one.Body).Y - .89f is > .02f and < .1f && one.Axle.Y is < -.02f and > -.09f, $"the hubs' middle {(Vector3.Transform(new(0, .89f, .21f), one.Body).Y - .89f) * 100:F1} cm up, {float.RadiansToDegrees(MathF.Asin(-one.Axle.Y)):F1} degrees of roll");

        // Over a rock, whatever its height up to the limit.
        foreach (var height in new[] { .031f, .1f, .2f, .3f, .399f })
            foreach (var stick in new[] { Ahead, Back })
            {
                var rocks = Stones(Stone(1.1f, 4 * stick.Forward, height));
                var drive = Climber(rocks);
                var deepest = 0f;
                var pass = Over(drive, stick, 1500, _ => deepest = MathF.Max(deepest, InWheels(drive, rocks)));
                Check($"{(stick.Forward > 0 ? "ahead" : "backwards")}, it goes over a {height * 100:F0} cm rock: each wheel up, across and down again",
                    !pass.Refused && MathF.Abs(pass.Highest - height) < .02f && pass.Gone > 9 && drive.Arms is null && drive.Lifts.All(l => l == 0) && deepest <= SolidRocks.Touch && pass.FastestRise < .02f,
                    $"{pass.Gone:F1} m, highest wheel {pass.Highest * 100:F1} cm, {deepest * 1000:F1} mm in the rock, {pass.FastestRise * 1000:F0} mm a tick, leaning {pass.Lean:F0} degrees");
            }

        var stopped = Climber(Stones(Stone(1.1f, 4, .41f)));
        var refusal = Over(stopped, Ahead, 900);
        Check("a 41 cm rock stops it at the first touch", stopped.Blocked == RoverBlock.Rock && stopped.Reason() == "rock 41 cm, front left wheel" && refusal.Highest == 0 && stopped.Position.Z is > 2.36f and < 2.41f, $"z {stopped.Position.Z:F3}, {stopped.Reason()}");
        Still("a refused step", stopped, Ahead);
        Over(stopped, Back, 60);
        Check("and it can back away", stopped.Blocked == RoverBlock.None);

        var ledge = Climber(Stones((new(-3, -.1f, 3), new(3, .25f, 9))));
        var up = Over(ledge, Ahead, 900);
        Check("it climbs a 25 cm ledge with all six wheels, and the body is level on it again", !up.Refused && ledge.Lifts.All(l => MathF.Abs(l - .25f) < .002f) && ledge.Motion!.Value.M22 > .99999f && MathF.Abs(ledge.Motion.Value.M42 - .25f) < .003f, $"body {ledge.Motion!.Value.M42 * 100:F1} cm up, leaning at most {up.Lean:F0} degrees");
        var perched = Over(ledge, default, 60);
        Check("standing still up there, it stays", ledge.Lifts.All(l => MathF.Abs(l - .25f) < .002f) && perched.Gone == 0);
        ledge.Rocks = ledge.Rocks!.Over((_, _) => 0);
        Over(ledge, Ahead, 30);
        Check("also when the ground around grows meanwhile", ledge.Lifts.All(l => MathF.Abs(l - .25f) < .002f));

        ledge.Rocks = null;
        Check("and with the rocks gone it is on the ground again", ledge.Arms is null && ledge.Lifts.All(l => l == 0) && ledge.Motion!.Value.M42 == 0);

        // The keys let go halfway up.
        var halfway = Climber(Stones(Stone(1.1f, 4, .35f)));
        for (var i = 0; i < 1500 && halfway.Lifts[5] < .15f; i++) halfway.Tick(Ahead);
        Over(halfway, default, 120);
        var resting = halfway.Lifts[5];
        Check("with the keys let go, no wheel hangs in the air", halfway.Lifts.Where((_, w) => w != 5).All(l => l < .02f) && (resting == 0 || MathF.Abs(Vector2.Distance(Hub(halfway), Nearest(Hub(halfway), 3.75f, .35f)) - .2634f) < .004f), $"the wheel rests {resting * 100:F1} cm up");

        // What still stops it.
        var sand = Climber(Stones());
        sand.AddObstacle("sand", [.. Box(new(.5f, -.05f, 3), new(3, .05f, 5))]);
        var before = Over(sand, Ahead, 600);
        Check("a mission's 5 cm patch still stops it, by name", sand.Reason() == "sand, front left wheel" && before.Highest == 0, sand.Reason());
        var under = Climber(Stones(Stone(0, 4, .62f)));
        var free = Over(under, Ahead, 900);
        Check("between the wheels a rock lower than the body passes", !free.Refused && free.Highest == 0);
        under = Climber(Stones(Stone(0, 4, .68f)));
        Over(under, Ahead, 900);
        Check("and a higher one does not", under.Reason() == "rock 68 cm, body", under.Reason());
        // While a wheel is on one rock, the body comes down on another.
        const float grade = .4f;
        float? Side(float east, float north) => -east * grade;
        var lean = Matrix4x4.CreateRotationZ(-MathF.Atan(grade));
        var tipping = Climber(SolidRocks.From([.. Box(new(-1.4f, -.2f, 3), new(-.8f, .33f, 9)).Select(p => Vector3.Transform(p, lean))], Side), Side);
        var tip = Over(tipping, Ahead, 900);
        Check("on a 22 degree side slope it does not climb until it would lean more than 25", tipping.Blocked == RoverBlock.TooSteep && tip.Lean <= 25.01f, $"{tipping.Blocked}, at most {tip.Lean:F1} degrees");

        var edge = Climber(SolidRocks.From([.. Box(new(.8f, -.08f, 3), new(1.4f, .2f, 9))], (_, north) => north > -5 ? 0 : null));
        Over(edge, Ahead, 900);
        Check("up there too it stops where nobody looked for rocks", edge.Blocked == RoverBlock.UnknownRocks && edge.Lifts[5] > .15f, $"{edge.Blocked}, z {edge.Position.Z:F2}");

        // On the spot no wheel is steered in the drawing, so it does not go up a rock's side.
        var turning = Climber(Stones(Stone(.3f, 1.75f, .2f, .3f)));
        Over(turning, Right, 900);
        Check("turning on the spot it stops at a 20 cm rock", turning.Blocked == RoverBlock.Rock && turning.Heading is > .05f and < 1.5f, $"{float.RadiansToDegrees(turning.Heading):F0} degrees, {turning.Reason()}");
        turning = Climber(Stones(Stone(.3f, 1.75f, .06f, .3f)));
        var around = Over(turning, Right, 300);
        Check("and goes over a 6 cm one", !around.Refused && around.Highest is > .055f and < .07f, $"{around.Highest * 100:F1} cm");

        turning = Climber(Stones(Stone(1.4f, 1.3f, .15f, .3f)));
        around = Over(turning, Right, 900);
        Check("nor does a wheel go up the side of a 15 cm rock", turning.Blocked == RoverBlock.Rock && turning.Reason() == "rock 15 cm, rear left wheel" && around.Highest < .003f, $"{turning.Reason()}, highest wheel {around.Highest * 100:F1} cm");
        turning = Climber(Stones(Stone(.7f, 1.3f, .2f, .3f)));
        Over(turning, Right, 60);
        Check("and it names the rock", turning.Blocked == RoverBlock.Rock && turning.Rock is not null, turning.Reason());

        var leap = Climber(Stones(Stone(1.1f, 4, .3f)));
        Check("a leap of 8 m counts what lies in between, and ends on even ground", leap.Move(new(0, 8), 0) == RoverBlock.None && leap.Position.Z == 8 && leap.Arms is null);
        leap = Climber(Stones(Stone(1.1f, 4, .3f), Stone(-1.1f, 6, .5f)));
        Check("and is refused whole if one rock is too high", leap.Move(new(0, 8), 0) == RoverBlock.Rock && leap.Position == Vector3.Zero && leap.Motion is null && leap.Arms is null && leap.Lifts.All(l => l == 0));

        var inside = Climber(null);
        inside.Rocks = Stones(Stone(1.06f, 1.1f, .3f));
        Check("told of a 30 cm rock in its wheel, it stays as it is", inside.Arms is null && inside.Lifts.All(l => l == 0));
        Over(inside, Back, 200);
        var back = Over(inside, Ahead, 300);
        Check("it leaves the rock, and then goes over it", back.Highest is > .28f and < .32f, $"{back.Highest * 100:F0} cm");

        float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));
        RoverDrive was = Climber(SolidRocks.From([], Hills), Hills, arms: false), now = Climber(SolidRocks.From([], Hills), Hills);
        var same = true;
        for (var i = 0; i < 2000; i++)
        {
            RoverDrive.Stick stick = new(i % 700 < 500 ? 1 : -1, i % 300 < 90 ? 1 : 0);
            was.Tick(stick);
            now.Tick(stick);
            same &= was.Motion == now.Motion && was.Blocked == now.Blocked && now.Arms is null;
        }

        Check("without rocks the route is the same to the last bit, with or without arms", same && was.Motion is not null);
    }

    // The front left wheel's middle from the side, and the closest point of a rock with an upright face there.
    private static Vector2 Hub(RoverDrive drive)
    {
        var hub = Vector3.Transform(new(1.06f, .2634f, 1.095f), drive.Arms?[2] ?? drive.Motion!.Value);
        return new(hub.Z, hub.Y);
    }

    private static Vector2 Nearest(Vector2 p, float face, float top) => new(MathF.Max(p.X, face), MathF.Min(p.Y, top));

    // How deep a rock is in a wheel of the box rover as it stands. By the rim's own corners, not by what the drive uses.
    private static float InWheels(RoverDrive drive, SolidRocks rocks)
    {
        if (drive.Motion is not { } motion) return 0;
        var deepest = -9f;
        foreach (var rock in rocks.Rocks)
            for (var w = 0; w < 6; w++)
            {
                var arm = drive.Arms?[(w / 3 * 2) + (w % 3 == 2 ? 0 : 1)] ?? motion;
                foreach (var corner in Drum(new(w / 3 * 2 - 1 is var side && w % 3 == 1 ? 1.18f * side : 1.06f * side, w % 3 == 0 ? -1.165f : w % 3 == 1 ? -.09f : 1.095f)))
                {
                    var p = Vector3.Transform(corner, arm);
                    if (p.X > rock.Low.X && p.X < rock.High.X && p.Z > rock.Low.Z && p.Z < rock.High.Z) deepest = MathF.Max(deepest, rock.High.Y - p.Y);
                }
            }

        return MathF.Max(0, deepest);
    }

    // Told of stones where it already stands, as the app does right after the start.
    private static void InventedParked()
    {
        var pebble = Stones(Stone(1.06f, 1.095f, .04f, .2f));
        var drive = Climber(null);
        drive.Rocks = pebble;
        var (put, sunk) = (drive.Lifts[5], InWheels(drive, pebble));
        var deepest = 0f;
        var turned = Over(drive, Right, 60, _ => deepest = MathF.Max(deepest, InWheels(drive, pebble)));
        var off = Over(drive, Ahead, 240, _ => deepest = MathF.Max(deepest, InWheels(drive, pebble)));
        Check("parked on a pebble it stands on it, turns on it and leaves it", put is > .035f and < .05f && sunk < .006f && deepest < .01f && !turned.Refused && !off.Refused && drive.Lifts.All(l => l == 0) && drive.Position.Z > 1.5f, $"{put * 100:F1} cm up, at most {deepest * 1000:F1} mm in the wheel");
        drive = Climber(null);
        drive.Rocks = Stones(Stone(1.06f, 1.095f, .45f));
        var free = drive.Lifts.All(l => l == 0);
        Over(drive, Back, 300);
        Check("parked in a stone it would not go over, it stays down and may leave", free && drive.Blocked == RoverBlock.None && drive.Position.Z < -2, $"z {drive.Position.Z:F2}, {drive.Reason()}");
        drive = Climber(null);
        drive.AddObstacle("wall", Box(new(.9f, 0, .9f), new(1.2f, .06f, 1.2f)).ToArray());
        Check("a mission's obstacle under a wheel does not lift it", drive.Lifts.All(l => l == 0));
    }

    // ---------------------------------------------------------------- the engine's own rover, ground and rocks

    private static void EngineClimb(string assets, string terrain)
    {
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "1");
        var stage = TerrainTile.Load(terrain).GroundLevelStage();
        var ground = stage.Ground!;
        var robots = new RobotPilot(assets, stage);
        var arms = robots.Suspension!;
        var next = 0;
        var whole = arms.Runs.All(r => r.First == next && r.Count > 0 && r.Count % 3 == 0 && (next += r.Count) > 0) && next == robots.RoverMesh().Length;
        Check("every triangle of the drawn rover belongs to the body or to one arm", whole && arms.Runs.Select(r => r.Part).Distinct().Count() == 9, $"{arms.Runs.Length} runs; {string.Join(", ", arms.Runs.GroupBy(r => r.Part).OrderBy(g => g.Key).Select(g => $"{(g.Key == 0 ? "body" : g.Key <= RoverSuspension.Arms ? "arm " + g.Key : "neck " + (g.Key - RoverSuspension.Arms))} {g.Sum(r => r.Count) / 3}"))} triangles");
        // The rocker reaches from the bogie's joint to the front wheel, the bogie from the rear wheel to the middle one.
        var (drawn, at) = (robots.RoverMesh(), robots.CinemaAnchor!.Value);
        var ends = Enumerable.Range(1, 4).Select(part =>
        {
            var own = arms.Runs.Where(r => (r.Part == part || r.Part == RoverSuspension.Arms + 1 + ((part - 1) / 2 * 2) + (part % 2)) && r.First < 394_515).SelectMany(r => Enumerable.Range(r.First, r.Count)).Select(v => drawn[v].Position - at).ToArray();
            return (Low: own.Aggregate(Vector3.Min), High: own.Aggregate(Vector3.Max));
        }).ToArray();
        Check("each arm of the model is whole, and on its own side", ends.Select((e, i) => (e, i)).All(a => (a.i < 2 ? a.e.High.X < 0 : a.e.Low.X > 0)
            && (a.i % 2 == 0 ? a.e.Low.Z is > -.75f and < -.45f && a.e.High.Z > 1 : a.e.Low.Z < -1.05f && a.e.High.Z is > -.2f and < .15f)), string.Join("; ", ends.Select(e => $"z {e.Low.Z:F2} to {e.High.Z:F2}")));
        var rocks = stage.BuildMesh(new LandingMarker(0, 0)).Rocks!;

        var (over, refused, highest, deepest, looks) = OverEach(robots, stage, rocks, [.. rocks.Rocks.Where(r => r.Height >= .08f).OrderByDescending(r => r.Height).Take(24)]);
        Check("it goes over the rocks that stopped it", over > 25 && refused.Count <= over / 8 && !refused.Any(r => r.EndsWith(": Rock", StringComparison.Ordinal)), $"{over} ways over the rocks without a stop, {refused.Count} with one ({string.Join("; ", refused.Distinct())}); highest wheel {highest * 100:F0} cm");
        Check("and no corner of a drawn wheel is in a rock on the way", looks > 40 && deepest < .012f, $"at most {deepest * 1000:F1} mm in {looks} looks at the drawn mesh");

        // As it was, and now, over the same rock.
        var tall = rocks.Rocks.MaxBy(r => r.Height);
        float Go(bool climb)
        {
            Environment.SetEnvironmentVariable(RoverSuspension.Variable, climb ? "1" : "0");
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Enter(default);
            drive.Move(Middle(tall) - new Vector2(1.06f, 2.6f), 0);
            drive.Rocks = rocks;
            return Over(drive, Ahead, 700).Gone;
        }

        var (without, with) = (Go(false), Go(true));
        Check("RED and GREEN: the highest rock stopped it, and now it goes on", without < 1.6f && with > 4.5f, $"rock {tall.Height * 100:F0} cm: {without:F2} m before, {with:F2} m now");

        var (free, _) = EightWays(robots, stage, rocks);
        Check("from where it is parked it gets as far as when it went through rocks", free > 100, $"{free:F0} of 120 m in eight straight ways");

        // Where the scene parks it, a front wheel already is in a pebble.
        var parked = robots.CreateRoverDrive(stage, null)!;
        parked.Rocks = rocks;
        parked.Enter(default);
        var inside = InDrawnParts(parked, rocks);
        var (first, up) = (inside, parked.Lifts.Max());
        for (var i = 0; i < 60; i++)
        {
            parked.Tick(i < 28 ? Right : Ahead);
            inside = MathF.Max(inside, InDrawnParts(parked, rocks));
        }

        Check("where the scene parks it no stone is in a wheel, nor when it starts to turn", inside <= 2 * SolidRocks.Touch && up is > .003f and < .08f, $"parked {first * 1000:F1} mm, then at most {inside * 1000:F1} mm; {up * 1000:F0} mm up");
        float InDrawnParts(RoverDrive drive, SolidRocks known)
        {
            if (drive.Place(new(drive.Position.X, drive.Position.Z), drive.Heading, out var pose) != RoverBlock.None) return 9;
            var shape = arms.Solve([.. drive.Lifts], [.. drive.Steers]);
            return Enumerable.Range(0, RoverSuspension.Wheels).Max(w => arms.Rest(shape, w, pose, known, null) is (var rise, not null) ? rise : 0);
        }

        var samples = new List<double>();
        var timed = robots.CreateRoverDrive(stage, null)!;
        timed.Enter(default);
        timed.Move(Middle(tall) - new Vector2(1.06f, 2.6f), 0);
        timed.Rocks = rocks;
        for (var i = 0; i < 3000; i++)
        {
            var began = Stopwatch.GetTimestamp();
            timed.Tick(i / 700 % 2 == 0 ? Ahead : Back);
            samples.Add(Stopwatch.GetElapsedTime(began).TotalMicroseconds);
        }

        samples.Sort();
        Check("a tick stays far below a frame", samples[2850] < 2000, $"p50 {samples[1500]:F0} us, p95 {samples[2850]:F0} us, p99 {samples[2970]:F0} us going over the rock and back, this processor only");
    }

    // Before each of these rocks, in the track of an outer wheel, ahead and backwards.
    private static (int Over, List<string> Refused, float Highest, float Deepest, int Looks) OverEach(RobotPilot robots, Stage stage, SolidRocks rocks, SolidRocks.Rock[] each)
    {
        var (over, refused, highest, deepest, looks) = (0, new List<string>(), 0f, 0f, 0);
        var mesh = robots.RoverMesh();
        foreach (var rock in each)
            foreach (var (stick, side) in new[] { (Ahead, 1.06f), (Back, -1.06f) })
            {
                var drive = robots.CreateRoverDrive(stage, null)!;
                drive.Enter(default);
                if (drive.Move(Middle(rock) - new Vector2(side, stick.Forward * 2.6f), 0) != RoverBlock.None) continue;
                drive.Rocks = rocks;
                if (InMesh(drive) > 0) continue; // put on another rock to begin with
                var pass = Over(drive, stick, 700, i =>
                {
                    if (i % 60 != 0 || drive.Arms is null) return;
                    looks++;
                    deepest = MathF.Max(deepest, InMesh(drive));
                });
                highest = MathF.Max(highest, pass.Highest);
                if (pass.Refused) refused.Add($"{rock.Id}: {(drive.Reason() is { Length: > 0 } reason ? reason : drive.Blocked)}");
                else over++;
            }

        return (over, refused, highest, deepest, looks);

        // The wheels' own corners as they are drawn, against the rocks' triangles right above them.
        float InMesh(RoverDrive drive)
        {
            var worst = 0f;
            foreach (var run in robots.Suspension!.Runs.Where(r => r.Part > 0 && r.First >= 394_515))
                for (var v = run.First; v < run.First + run.Count; v++)
                {
                    var p = Drawn(robots, drive, run, mesh[v].Position);
                    if (rocks.Top(p.X, p.Z) is { } top) worst = MathF.Max(worst, top - p.Y);
                }

            return worst;
        }
    }

    // From where it is parked, 15 m each way.
    private static (float Metres, int Stopped) EightWays(RobotPilot robots, Stage stage, SolidRocks rocks)
    {
        var (free, stopped) = (0f, 0);
        for (var way = 0; way < 8; way++)
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Rocks = rocks;
            drive.Enter(default);
            var target = MathF.PI / 4 * (way <= 4 ? way : 8 - way);
            for (var i = 0; i < 1200 && MathF.Abs(drive.Heading) < target - .004f; i++) drive.Tick(way <= 4 ? Right : Left);
            free += Over(drive, Ahead, 1800).Gone;
            if (drive.Blocked != RoverBlock.None) stopped++;
        }

        return (free, stopped);
    }

    private static void BricksClimb(string assets, Stage stage, SolidRocks rocks)
    {
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "0");
        var (before, stoppedBefore) = EightWays(new(assets, stage), stage, rocks);
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "1");
        var robots = new RobotPilot(assets, stage);
        var (now, stopped) = EightWays(robots, stage, rocks);
        Check("bricks RED and GREEN: among the stones Perseverance now goes as far as the ground lets it", now > before + 5 && now > 90, $"{before:F0} m before, {stoppedBefore} of 8 ways stopped; {now:F0} m now, {stopped} stopped; 120 m at most");
        var tall = rocks.Rocks.OrderByDescending(r => r.Height).Take(400).Where((_, i) => i % 20 == 0).ToArray();
        var (over, refused, highest, deepest, looks) = OverEach(robots, stage, rocks, tall);
        Check("bricks: it goes over their tallest stones", over > refused.Count * 3 && !refused.Any(r => r.EndsWith(": Rock", StringComparison.Ordinal)), $"{over} ways without a stop over {tall.Min(r => r.Height) * 100:F0} to {tall.Max(r => r.Height) * 100:F0} cm, {refused.Count} with one ({string.Join("; ", refused)}); highest wheel {highest * 100:F0} cm");
        Check("bricks: and no corner of a drawn wheel is in a stone", looks > 40 && deepest < .012f, $"at most {deepest * 1000:F1} mm in {looks} looks");
    }
}

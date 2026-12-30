using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>
/// Rocks that stop the rover, the drone and the walker. Without arguments: invented stones on flat ground, no asset needed. With the robots' folder
/// and a terrain tile: the app's own rover, wheels, ground and stones; with the bricks' folder for that tile, their stones too.
/// No window or GPU.
/// </summary>
internal static partial class SolidRocksCheck
{
    private static readonly RoverDrive.Stick Ahead = new(1, 0), Back = new(-1, 0), Right = new(0, 1), Left = new(0, -1);
    private static int _passed, _failed;

    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--ride", _, _, ..])
        {
            Environment.SetEnvironmentVariable(RobotSwitches.All, "1");
            Ride(args[1], args[2], args[3..]);
            return 0;
        }

        AsBefore(args.Length > 1 ? args[0] : null, args.Length > 1 ? args[1] : null);
        Environment.SetEnvironmentVariable(RobotSwitches.All, "1"); // the rest is about the robots with everything on
        Invented();
        InventedFlight();
        InventedWalk();
        InventedClimb();
        InventedParked();
        InventedWheels();
        InventedDunes();
        if (args.Length is 2 or 3)
        {
            Environment.SetEnvironmentVariable("PLANETARY_ROBOT_ASSETS", Path.GetFullPath(args[0])); // as in the app: no diagnostic post and labels among the stones
            Engine(args[0], args[1]);
            EngineFlightAndWalk(args[0], args[1]);
            EngineClimb(args[0], args[1]);
            EngineWheels(args[0], args[1]);
            if (args.Length == 3) Bricks(args[0], args[1], args[2]);
        }

        Console.WriteLine($"{(_failed == 0 ? "PASS" : "FAIL")} {_passed} of {_passed + _failed} solid-rock checks{(args.Length > 1 ? "" : "; the engine's own rocks need the robots' folder and a terrain tile")}.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(string what, bool passed, string detail = "")
    {
        if (passed) _passed++;
        else _failed++;
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}");
    }

    // ---------------------------------------------------------------- a six-box rover among boxes, on flat ground

    private static readonly Vector3[] Wheels =
        [new(-1.1f, 0, -1.2f), new(-1.1f, 0, 0), new(-1.1f, 0, 1.1f), new(1.1f, 0, -1.2f), new(1.1f, 0, 0), new(1.1f, 0, 1.1f)];

    private static RobotUnderside BoxRover() => new(
        [[.. Box(new(-1, .3f, -1.4f), new(1, 1, 1.4f))], .. Wheels.Select(w => (IReadOnlyList<Vector3>)[.. Box(w + new Vector3(-.15f, 0, -.2f), w + new Vector3(.15f, .5f, .2f))])]);

    private static RoverDrive Drive(SolidRocks? rocks, Func<float, float, float?>? ground = null)
    {
        var drive = new RoverDrive(Vector3.Zero, Wheels, ground ?? ((_, _) => 0), null, BoxRover()) { Rocks = rocks };
        drive.Enter(default);
        return drive;
    }

    private static SolidRocks Stones(params (Vector3 Low, Vector3 High)[] boxes) => SolidRocks.From([.. boxes.SelectMany(b => Box(b.Low, b.High))], (_, _) => 0);

    // 20 cm high, half a metre wide by default, buried a little as the engine's stones are.
    private static (Vector3, Vector3) Stone(float x, float z, float height = .2f, float width = .5f) => (new(x - (width / 2), -.08f, z - (width / 2)), new(x + (width / 2), height, z + (width / 2)));

    private static void Invented()
    {
        var one = Stones(Stone(1.1f, 4));
        Check("a box is one rock with its real height", one.Rocks.Count == 1 && MathF.Abs(one.Rocks[0].Height - .2f) < 1e-6f && one.Scenery == 0);
        var many = Stones(Stone(0, 0), Stone(3, 0), Stone(6, 0, .029f), Stone(9, 0, .031f));
        Check("stones that share no corner are separate, and the lowest are scenery", many.Rocks.Count == 3 && many.Scenery == 1, $"{many.Rocks.Count} rocks, {many.Scenery} scenery");

        // Ahead: the left front wheel ends at z 1.3, the stone starts at 3.75.
        var drive = Drive(one);
        Steps(drive, Ahead, 900);
        Check("ahead, the wheel stops at the stone", drive.Blocked == RoverBlock.Rock && drive.Position.Z is > 2.42f and < 2.4751f, $"stopped at z {drive.Position.Z:F3}, the stone is touched at 2.450");
        Check("it says which wheel, and how high the rock is", drive.Reason() == "rock 20 cm, front left wheel" && drive.Reason(true) == "roche 20 cm, roue av. G", drive.Reason());
        Still("a refused step ahead", drive, Ahead);
        Steps(drive, Back, 60);
        Check("it can back away", drive.Blocked == RoverBlock.None && drive.Reason() == "" && drive.Position.Z < 2);

        drive = Drive(Stones(Stone(-1.1f, -4)));
        Steps(drive, Back, 900);
        Check("backwards, the rear wheel stops at the stone", drive.Blocked == RoverBlock.Rock && drive.Reason() == "rock 20 cm, rear right wheel" && drive.Position.Z is < -2.32f and > -2.3751f, $"z {drive.Position.Z:F3}, {drive.Reason()}");
        Still("a refused step back", drive, Back);

        // Turning right swings the front left wheel towards -x ahead; the stone waits just beside the front.
        drive = Drive(Stones(Stone(.3f, 1.8f, .2f, .3f)));
        Steps(drive, Right, 900);
        Check("turning, the wheel stops at the stone", drive.Blocked == RoverBlock.Rock && drive.Heading is > .1f and < 1.5f && drive.Position == Vector3.Zero, $"after {float.RadiansToDegrees(drive.Heading):F1} degrees, {drive.Reason()}");
        Still("a refused turn", drive, Right);
        Steps(drive, Left, 30);
        Check("it can turn back", drive.Blocked == RoverBlock.None);

        // What passes and what doesn't.
        drive = Drive(Stones(Stone(0, 4)));
        Steps(drive, Ahead, 900);
        Check("a 20 cm stone passes between the wheels under the belly", drive.Blocked == RoverBlock.None && drive.Position.Z > 7);
        drive = Drive(Stones(Stone(0, 4, .4f)));
        Steps(drive, Ahead, 900);
        Check("a 40 cm stone does not pass under a belly at 30 cm", drive.Blocked == RoverBlock.Rock && drive.Reason() == "rock 40 cm, body", drive.Reason());
        drive = Drive(Stones(Stone(1.1f, 4, .049f)));
        Steps(drive, Ahead, 900);
        Check("a stone below the rover's limit does not stop it", drive.Blocked == RoverBlock.None && drive.Position.Z > 7, $"4.9 cm");
        drive = Drive(Stones(Stone(1.1f, 4, .051f)));
        Steps(drive, Ahead, 900);
        Check("one just above it does", drive.Blocked == RoverBlock.Rock);
        drive = Drive(Stones(Stone(1.1f, 4, .07f, .14f)));
        Steps(drive, Ahead, 900);
        Check("a 7 cm pebble that fits under the wheel does not", drive.Blocked == RoverBlock.None && drive.Position.Z > 7);
        drive = Drive(Stones(Stone(1.1f, 4, .081f, .14f)));
        Steps(drive, Ahead, 900);
        Check("an 8 cm one does, however narrow", drive.Blocked == RoverBlock.Rock);
        drive = Drive(Stones(Stone(1.8f, 4)));
        Steps(drive, Ahead, 900);
        Check("a stone 30 cm beside the wheels does not stop it", drive.Blocked == RoverBlock.None && drive.Position.Z > 7);

        drive = Drive(Stones((new(-6, -.08f, 3.75f), new(1.3f, .2f, 4.25f))));
        Steps(drive, Ahead, 900);
        Check("a 7 m long ledge stops it far from the ledge's own corner", drive.Blocked == RoverBlock.Rock && drive.Position.Z is > 2.42f and < 2.4751f, $"z {drive.Position.Z:F3}");

        // However long the step.
        drive = Drive(Stones(Stone(1.1f, 4, .2f, .1f)));
        var leap = drive.Move(new(0, 8), 0);
        Check("a leap of 8 m does not pass over a 10 cm wide stone", leap == RoverBlock.Rock && drive.Position == Vector3.Zero && drive.Motion is null);
        drive = Drive(Stones(Stone(.3f, 1.8f, .2f, .1f)));
        Check("nor does a leap of half a turn", drive.Move(Vector2.Zero, 3) == RoverBlock.Rock && drive.Heading == 0);

        // Sliding along: both keys, one of them possible.
        drive = Drive(one);
        Steps(drive, Ahead, 900);
        var turned = drive.Heading;
        var slid = false;
        for (var i = 0; i < 20; i++)
        {
            var (z, heading) = (drive.Position.Z, drive.Heading);
            drive.Tick(new(1, -1));
            slid |= drive.Blocked == RoverBlock.Rock && drive.Rock is not null && drive.Heading < heading && drive.Position.Z == z;
        }

        Check("with both keys held at a rock it says so and only turns", slid && drive.Heading < turned);

        // Unknown is not free.
        SolidRocks part = SolidRocks.From([], (_, north) => north > -6 ? 0 : null);
        drive = Drive(part);
        Steps(drive, Ahead, 900);
        Check("where nobody looked for rocks, it stops and says so", drive.Blocked == RoverBlock.UnknownRocks && drive.Position.Z < 4.7f && drive.Reason() == "UnknownRocks" && drive.Reason(true) == "roches inconnues", $"z {drive.Position.Z:F2}");
        drive.Rocks = part.Over((_, _) => 0);
        Steps(drive, Ahead, 300);
        Check("it drives on once that ground has been looked at", drive.Blocked == RoverBlock.None && drive.Position.Z > 6);

        // Told of a rock it stands in: it may leave, and not come back.
        drive = Drive(null);
        drive.Rocks = Stones(Stone(1.1f, 1.1f));
        Steps(drive, Back, 200);
        Check("a rover that stands in a rock can leave it", drive.Blocked == RoverBlock.None && drive.Position.Z < -1.5f);
        Steps(drive, Ahead, 300);
        Check("and then no longer drive in", drive.Blocked == RoverBlock.Rock && drive.Position.Z < -.4f, $"z {drive.Position.Z:F2}");

        // A mission's own.
        drive = Drive(Stones(Stone(1.1f, 9)));
        drive.AddObstacle("sand", [.. Box(new(.5f, -.05f, 3), new(3, .05f, 5))]);
        drive.Rocks = drive.Rocks!.Over((_, _) => 0);
        Steps(drive, Ahead, 900);
        Check("a mission's obstacle stops it by name, also after the mesh changed", drive.Blocked == RoverBlock.Rock && drive.Reason() == "sand, front left wheel" && drive.Position.Z is > 1.67f and < 1.76f, $"z {drive.Position.Z:F2}, {drive.Reason()}");
        drive.ClearObstacles();
        Steps(drive, Ahead, 1200);
        Check("without it, the way goes on to the next rock", drive.Reason() == "rock 20 cm, front left wheel" && drive.Position.Z > 7, $"z {drive.Position.Z:F2}");

        // Nothing at stake: the same route to the last bit.
        float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));
        var before = Drive(null, Hills);
        var after = Drive(SolidRocks.From([], Hills), Hills);
        for (var i = 0; i < 2000; i++)
        {
            RoverDrive.Stick stick = new(i % 700 < 500 ? 1 : -1, i % 300 < 90 ? 1 : 0);
            before.Tick(stick);
            after.Tick(stick);
        }

        Check("without rocks the route is the same to the last bit", before.Motion == after.Motion && before.Heading == after.Heading && before.Blocked == after.Blocked && before.Motion is not null);

        // On a slope the robot leans, and so does what it can touch: along the slope the distance is that on flat ground.
        const float grade = .3f;
        float? Slope(float east, float north) => -north * grade;
        var lean = Matrix4x4.CreateRotationX(-MathF.Atan(grade));
        var (stoneLow, stoneHigh) = Stone(1.1f, 4);
        drive = Drive(SolidRocks.From([.. Box(stoneLow, stoneHigh).Select(p => Vector3.Transform(p, lean))], Slope), Slope);
        Steps(drive, Ahead, 900);
        var along = drive.Position.Length();
        Check("on a 17 degree slope it stops at the same distance along the ground", drive.Blocked == RoverBlock.Rock && drive.Rock!.Value.Part == 6 && along is > 2.41f and < 2.4851f, $"{along:F3} m along, {drive.Reason()}");

        Check("half a triangle is refused", Throws(() => SolidRocks.From([Vector3.Zero, Vector3.One], (_, _) => 0)));
        Check("a corner that is not a number is refused", Throws(() => SolidRocks.From([Vector3.Zero, Vector3.UnitX, new(float.NaN)], (_, _) => 0)));
        Check("a limit below the list is refused", Throws(() => one.Deepest(BoxRover(), Matrix4x4.Identity, new(.02f, 0, .02f))));
    }

    private static void Still(string what, RoverDrive drive, RoverDrive.Stick stick)
    {
        var (position, heading, motion) = (drive.Position, drive.Heading, drive.Motion);
        Steps(drive, stick, 120);
        Check(what + " moves neither the body nor the wheels", drive.Position == position && drive.Heading == heading && drive.Motion == motion && drive.Blocked == RoverBlock.Rock);
    }

    // ---------------------------------------------------------------- the engine's own rover and rocks

    private static void Engine(string assets, string terrain)
    {
        // What stops it with its suspension left out, as it was. The arms have their own checks.
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "0");
        var tile = TerrainTile.Load(terrain);
        var stage = tile.GroundLevelStage();
        var ground = stage.Ground!;
        var robots = new RobotPilot(assets, stage);
        var mesh = stage.BuildMesh(new LandingMarker(0, 0));
        var rocks = mesh.Rocks!;
        Check("the drawn mesh comes with its rocks", rocks is { Rocks.Count: > 0 }, $"{rocks.Rocks.Count} rocks, {rocks.Scenery} lower stones");
        foreach (var band in rocks.Rocks.GroupBy(r => r.Height switch { < .05f => "3 to 5 cm", < .10f => "5 to 10 cm", _ => "10 cm and more" }).OrderBy(g => g.Min(r => r.Height)))
            Console.WriteLine($"     {band.Key}: {band.Count()} rocks, up to {band.Max(r => r.Height) * 100:F0} cm high and {band.Max(r => MathF.Max(r.High.X - r.Low.X, r.High.Z - r.Low.Z)) * 100:F0} cm wide");

        // One source: every rock is made of corners that are on screen, and no stone on screen is left out.
        var coarse = mesh.Lod?.CoarseCount ?? mesh.Vertices.Length;
        var drawn = mesh.Vertices[..coarse].Where(v => v.Color != PebbleLayout.GroundColor && v.Normal != default).ToArray();
        var corners = drawn.Select(v => v.Position).ToHashSet();
        Check("no rock without its triangles on screen", rocks.Rocks.All(r => corners.Contains(Corner(r, v => v.Y == r.High.Y))), $"{corners.Count} stone corners drawn");
        var higher = drawn.Where(v => v.Position.Y - ground(v.Position.X, -v.Position.Z)!.Value >= RoverDrive.Rocky.Always).ToArray();
        Check("no stone on screen above the limit that is not in the list", higher.All(v => rocks.Rocks.Any(r => RoverDrive.Rocky.Stops(r) && In(r, v.Position))), $"{higher.Length} drawn corners above {RoverDrive.Rocky.Always * 100:F0} cm; {rocks.Rocks.Count(RoverDrive.Rocky.Stops)} rocks stop the rover");
        if (mesh.Lod is { } lod)
            Check("no finer level reaches outside its ordinary stone", lod.Stones.All(s => s.Finer.All(f => mesh.Vertices.AsSpan(f.First, f.Count).ToArray().All(v => Inside(s, v.Position)))), $"{lod.Stones.Length} stones with finer levels");

        bool Inside(LodStone stone, Vector3 p)
        {
            var own = mesh.Vertices.AsSpan(stone.Coarse.First, stone.Coarse.Count).ToArray();
            var (low, high) = (own.Aggregate(new Vector3(9e9f), (l, v) => Vector3.Min(l, v.Position)), own.Aggregate(new Vector3(-9e9f), (h, v) => Vector3.Max(h, v.Position)));
            var slack = new Vector3(.002f);
            return Vector3.Min(p, low - slack) == low - slack && Vector3.Max(p, high + slack) == high + slack;
        }

        // The witness: a named rock, and a straight way on which a front wheel goes through it.
        var parked = robots.CinemaAnchor!.Value;
        foreach (var (name, stick, find) in new (string, RoverDrive.Stick, Func<SolidRocks.Hit, bool>)[]
                 { ("ahead", Ahead, h => h.Part is 3 or 6), ("back", Back, h => h.Part is 1 or 4), ("turning right", Right, h => h.Part > 0) })
        {
            var (rock, start, heading) = Approach(name, stick, find);
            var old = At(start, heading, null);
            float through = 0;
            for (var i = 0; i < 240; i++)
            {
                old.Tick(stick);
                through = MathF.Max(through, Depth(old, rock));
            }

            Check($"RED {name}: as it was, a wheel goes {through * 100:F0} cm deep into rock {rock.Id}", through > .08f && old.Blocked == RoverBlock.None, $"rock {rock.Height * 100:F0} cm high at east {(rock.Low.X + rock.High.X) / 2:F2}, north {-(rock.Low.Z + rock.High.Z) / 2:F2}");
            var now = At(start, heading, rocks);
            float touching = 0;
            for (var i = 0; i < 240; i++)
            {
                now.Tick(stick);
                touching = MathF.Max(touching, Depth(now, rock));
            }

            Check($"GREEN {name}: it stops there", now.Blocked == RoverBlock.Rock && now.Rock!.Value.Rock.Id == rock.Id && touching <= SolidRocks.Touch, $"{now.Reason()}, at most {touching * 1000:F1} mm deep, at {now.Position}");
            Still($"GREEN {name}: a refused step", now, stick);
            Matrix4x4.Invert(Pose(now), out var home);
            var touched = Vector3.Transform(now.Rock!.Value.Place, home);
            var (left, axle) = (now.Rock.Value.Part > 3, (now.Rock.Value.Part - 1) % 3);
            Check($"GREEN {name}: it names the wheel that touches", (touched.X > 0) == left && (touched.Z < -.55f ? 0 : touched.Z > .5f ? 2 : 1) == axle, $"{now.Reason()}, at x {touched.X:F2}, z {touched.Z:F2} of the rover");
        }

        // What is higher than the belly does not fit under it, though no wheel touches it.
        var boulder = robots.CreateRoverDrive(stage, null)!;
        boulder.Enter(default);
        var under = new Vector3(parked.X, ground(parked.X, -(parked.Z + 4))!.Value, parked.Z + 4);
        boulder.AddObstacle("boulder", [.. Box(under + new Vector3(-.15f, -.1f, -.15f), under + new Vector3(.15f, .9f, .15f))]);
        Steps(boulder, Ahead, 900);
        Check("a 90 cm boulder between the wheels' tracks stops the body", boulder.Reason() == "boulder, body", $"{boulder.Reason()} after {boulder.Position.Z - parked.Z:F2} m");

        // Still somewhere to go from where it is parked.
        var (ways, total, asBefore) = (0, 0f, 0f);
        for (var way = 0; way < 8; way++)
        {
            float Far(SolidRocks? known)
            {
                var drive = robots.CreateRoverDrive(stage, null)!;
                drive.Rocks = known;
                drive.Enter(default);
                var target = MathF.PI / 4 * (way <= 4 ? way : 8 - way);
                for (var i = 0; i < 1200 && MathF.Abs(drive.Heading) < target - .004f && drive.Blocked == RoverBlock.None; i++) drive.Tick(way <= 4 ? Right : Left);
                var route = 0f;
                for (var i = 0; i < 1800; i++)
                {
                    var last = drive.Position;
                    drive.Tick(Ahead);
                    route += Vector2.Distance(new(last.X, last.Z), new(drive.Position.X, drive.Position.Z));
                }

                if (known is not null) Console.WriteLine($"     parked, turned {way * 45} degrees, then ahead: {route:F1} m of 15{(drive.Blocked == RoverBlock.None ? "" : $", {drive.Reason()}")}");
                return route;
            }

            var free = Far(rocks);
            total += free;
            asBefore += Far(null);
            if (free > 14.9f) ways++;
        }

        Check("it is not walled in where it is parked", ways >= 1 && total > 40, $"{ways} of 8 straight ways free for 15 m; {total:F0} m in all, {asBefore:F0} m as it was");
        var detour = robots.CreateRoverDrive(stage, null)!;
        detour.Rocks = rocks;
        detour.Enter(default);
        // A plain rule, no planner: ahead, and at a rock back a little and turn.
        var travelled = 0f;
        for (var i = 0; i < 60 * 60 * 3; i++)
        {
            var last = detour.Position;
            detour.Tick(Ahead);
            if (detour.Blocked != RoverBlock.None)
            {
                Steps(detour, Back, 60);
                Steps(detour, Right, 40);
            }

            travelled += Vector3.Distance(last, detour.Position);
        }

        Check("around the rocks a long drive stays possible", Vector2.Distance(new(detour.Position.X, detour.Position.Z), new(parked.X, parked.Z)) > 20 && travelled > 60, $"{travelled:F0} m driven, now {Vector3.Distance(detour.Position, parked):F0} m away");

        // Outside the fine ground there is distant scenery, and no answer.
        var ends = new List<(RoverBlock Why, float Z)>();
        for (var x = -60; x <= 60; x += 10)
        {
            var edge = At(new(x, 248), 0, rocks);
            if (edge.Position.Z != 248) continue;
            Steps(edge, Ahead, 1200);
            ends.Add((edge.Blocked, edge.Position.Z));
        }

        Check("at the end of the tile it stops, and says the rocks are unknown", ends.All(e => e.Z < 256) && ends.Any(e => e.Why == RoverBlock.UnknownRocks) && !rocks.Covers(0, -400) && rocks.Covers(0, 0),
            string.Join(", ", ends.GroupBy(e => e.Why).Select(g => $"{g.Key} {g.Count()} times, z {g.Max(e => e.Z):F1}")));

        Cost(rocks);

        // The start of a straight way on which this part of the rover meets the highest rock that this patch offers for it.
        (SolidRocks.Rock, Vector2, float) Approach(string name, RoverDrive.Stick stick, Func<SolidRocks.Hit, bool> wanted)
        {
            var probe = robots.CreateRoverDrive(stage, null)!;
            foreach (var rock in rocks.Rocks.Where(r => r.Height > .1f).OrderByDescending(r => r.Height))
                for (var side = -14; side <= 14; side++)
                {
                    var middle = (rock.Low + rock.High) / 2;
                    var start = stick.Turn == 0 ? new Vector2(middle.X + (side * .1f), middle.Z - (stick.Forward * 2.4f)) : new Vector2(middle.X + (side * .1f), middle.Z - 1.55f);
                    if (probe.Place(start, 0, out _) != RoverBlock.None) continue;
                    var drive = At(start, 0, rocks);
                    if (drive.Position.X != start.X) continue;
                    if (rocks.Deepest(robots.Underside, Pose(drive), RoverDrive.Rocky) is not null) continue;
                    for (var i = 0; i < 240 && drive.Blocked == RoverBlock.None; i++) drive.Tick(stick);
                    if (drive.Blocked == RoverBlock.Rock && drive.Rock is { } hit && hit.Rock.Id == rock.Id && wanted(hit))
                    {
                        // Not one that is only brushed.
                        var old = At(start, 0, null);
                        var through = 0f;
                        for (var i = 0; i < 240 && through < .1f; i++)
                        {
                            old.Tick(stick);
                            through = MathF.Max(through, Depth(old, rock));
                        }

                        if (through >= .1f) return (rock, start, 0);
                    }
                }

            throw new InvalidDataException($"No rock for the witness {name}.");
        }

        RoverDrive At(Vector2 place, float heading, SolidRocks? known)
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Enter(default);
            drive.Move(place, heading); // it has no rocks yet, so nothing is in the way
            drive.Rocks = known;
            return drive;
        }

        // Asked of that rock alone, whatever the rover itself was told.
        float Depth(RoverDrive drive, SolidRocks.Rock rock)
        {
            var others = rocks.Rocks.Where(r => r.Id != rock.Id).Select(r => r.Id).ToHashSet();
            return rocks.Deepest(robots.Underside, Pose(drive), new(SolidRocks.LowestKept, 0, SolidRocks.LowestKept), others)?.Depth ?? 0;
        }

        Matrix4x4 Pose(RoverDrive drive)
        {
            drive.Place(new(drive.Position.X, drive.Position.Z), drive.Heading, out var pose);
            return pose;
        }

        Vector3 Corner(SolidRocks.Rock rock, Func<Vector3, bool> which) => corners.First(c => In(rock, c) && which(c));

        void Cost(SolidRocks known)
        {
            double Tick(SolidRocks? told, Vector2 from, int side)
            {
                var drive = At(from, 0, told);
                var samples = new double[6000];
                for (var i = 0; i < samples.Length; i++)
                {
                    var began = Stopwatch.GetTimestamp();
                    drive.Tick(new(i / 120 % 2 == 0 ? 1 : -1, side));
                    samples[i] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
                }

                Array.Sort(samples);
                Console.WriteLine($"     {(told is null ? "as it was" : "with rocks")}: p50 {samples[3000]:F1} us, p95 {samples[5700]:F1} us, p99 {samples[5940]:F1} us a tick");
                return samples[5700];
            }

            var began = Stopwatch.GetTimestamp();
            for (var i = 0; i < 5; i++) SolidRocks.From([.. drawn.Select(v => v.Position)], ground);
            Console.WriteLine($"     listing the rocks once, at load: {Stopwatch.GetElapsedTime(began).TotalMilliseconds / 5:F1} ms");
            var spot = new Vector2(parked.X, parked.Z);
            Tick(null, spot, 0);
            Tick(known, spot, 0);
            var was = Tick(null, spot, 1);
            var with = Tick(known, spot, 1);
            Check("a tick stays far below a frame", with < 1000, $"p95 {was:F0} us before, {with:F0} us now, this processor only");
        }
    }

    private static bool In(SolidRocks.Rock rock, Vector3 p) => Vector3.Min(p, rock.Low) == rock.Low && Vector3.Max(p, rock.High) == rock.High;

    private static void Steps(RoverDrive drive, RoverDrive.Stick stick, int count)
    {
        for (var i = 0; i < count; i++) drive.Tick(stick);
    }

    private static bool Throws(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or InvalidDataException) { return true; }
        return false;
    }

    private static IEnumerable<Vector3> Box(Vector3 low, Vector3 high)
    {
        Vector3 At(int i) => new((i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z);
        foreach (var (a, b, c, d) in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
            foreach (var i in new[] { a, b, c, a, c, d }) yield return At(i);
    }
}

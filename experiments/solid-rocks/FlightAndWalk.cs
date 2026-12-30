using System.Diagnostics;
using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>The same rocks for the drone, which must not land on one or fly into one, and for the walking camera.</summary>
internal static partial class SolidRocksCheck
{
    private const float Tick = 1f / 120;

    // A box body 15 to 35 cm up on four thin legs, and a rotor disc of 1.2 m at 50 cm.
    private static readonly RobotUnderside Craft = BoxDrone();

    private static RobotUnderside BoxDrone()
    {
        IReadOnlyList<Vector3> Leg(float x, float z) => [.. Box(new(x - .02f, 0, z - .02f), new(x + .02f, .2f, z + .02f))];
        return new([.. Box(new(-.1f, .15f, -.1f), new(.1f, .35f, .1f))], Leg(-.3f, -.3f), Leg(.3f, -.3f), Leg(-.3f, .3f), Leg(.3f, .3f), [.. Box(new(-.6f, .5f, -.6f), new(.6f, .52f, .6f))]);
    }

    // The rover is far away: it is not what is checked here.
    private static DroneFlight Fly(SolidRocks? rocks, Func<float, float, float?>? ground = null, Vector3 start = default) =>
        new(start, new(30, 0, 30), ground ?? ((_, _) => 0)) { Underside = Craft, Rocks = rocks };

    private static void Run(DroneFlight flight, float seconds, DroneFlight.Stick stick = default)
    {
        for (var i = 0; i < seconds / Tick; i++) flight.Update(Tick, stick);
    }

    private static void InventedFlight()
    {
        // Under the right front foot (at +x, -z when it looks north) a 12 cm stone.
        var flight = Fly(null);
        flight.Launch();
        Run(flight, 1.5f);
        flight.Land();
        Run(flight, 6);
        Check("RED: as it was, the drone lands with a foot in a rock", !flight.Active && Stones(Stone(.3f, -.3f, .12f, .2f)).Deepest(Craft, Standing(flight), DroneFlight.Rocky) is { Part: > 0 and < 5 }, $"at {flight.Position}");

        flight = Fly(null);
        flight.Launch();
        Run(flight, 1.5f);
        flight.Rocks = Stones(Stone(.3f, -.3f, .12f, .2f));
        var accepted = flight.Land();
        var said = flight.Reason();
        Run(flight, 10);
        var aside = new Vector2(flight.Position.X, flight.Position.Z).Length();
        Check("GREEN: it moves to a clear place close by, and stands there", accepted && !flight.Active && aside is > .1f and < 1 && flight.Rocks.Deepest(Craft, Standing(flight), DroneFlight.Rocky) is null && MathF.Abs(flight.Position.Y - .006f) < 1e-4f, $"{aside:F2} m aside");
        Check("it says why", said == "rock 12 cm, foot: moving aside" && flight.Reason() == "", said);

        flight = Fly(Stones(Stone(.3f, -.3f, .049f, .2f)));
        flight.Launch();
        Run(flight, 1.5f);
        flight.Land();
        Run(flight, 6);
        Check("a stone below 5 cm does not move it", !flight.Active && new Vector2(flight.Position.X, flight.Position.Z) == Vector2.Zero);
        flight = Fly(Stones(Stone(0, 0, .12f, .2f)));
        Check("a 12 cm stone fits under a belly at 15 cm", flight.CanStand(Vector2.Zero, out _));
        flight = Fly(Stones(Stone(0, 0, .2f, .2f)));
        Check("a 20 cm one does not", !flight.CanStand(Vector2.Zero, out var belly) && belly?.Part == 0);

        // Nowhere to go within reach.
        flight = Fly(null);
        flight.Launch();
        Run(flight, 1.5f);
        flight.Rocks = Stones((new(-6, -.1f, -6), new(6, .1f, 6)));
        var at = flight.Position;
        Check("with rock all around it refuses to land, stays in the air and says so", !flight.Land() && flight.Active && flight.Mode != DroneFlight.FlightMode.Landing && flight.Position == at && flight.Reason() == "rock 10 cm, foot", flight.Reason());
        Run(flight, 1);
        Check("and leaves time to read it", flight.Reason() == "rock 10 cm, foot");
        flight.Rocks = SolidRocks.From([], (_, _) => null);
        Check("nor does it land where nobody looked for rocks", !flight.Land() && flight.Active && flight.Reason(true) == "roches inconnues", flight.Reason());

        // Beside a rock: from low over the ground into a 90 cm block to the north.
        DroneFlight Low(SolidRocks rocks)
        {
            var low = Fly(null);
            low.Launch();
            Run(low, 1.5f);
            Run(low, 3, new(0, 0, -1, 0));
            low.Rocks = rocks;
            return low;
        }

        var block = Stones((new(-2, -.1f, -5), new(2, .9f, -4)));
        flight = Low(block);
        var height = flight.Position.Y;
        Run(flight, 4, new(1, 0, 0, 0));
        Check("RED and GREEN: flying ahead, it stops in front of a block it went through", flight.Position.Z is > -3.41f and < -3.35f && flight.LastMotionLimit.HasFlag(DroneFlight.MotionLimit.Rock) && flight.Reason() == "rock 90 cm, rotor" && Through(Low, block) < -8, $"z {flight.Position.Z:F3}, the block is touched at -3.400; {flight.Reason()}");
        Check("low over the ground, at the height it had", height < .3f && MathF.Abs(flight.Position.Y - height) < .02f, $"{height:F2} m");
        Run(flight, 1, new(-1, 0, 0, 0));
        Check("it can fly back", flight.Position.Z > -2.6f && flight.LastMotionLimit == DroneFlight.MotionLimit.None);
        flight = Low(block);
        Run(flight, 4, new(1, 0, 0, 0));
        Run(flight, 1.2f, new(0, 0, 1, 0));
        Run(flight, 3, new(1, 0, 1e-4f, 0));
        Check("and up and over it", flight.Position.Z < -6 && flight.Position.Y > .9f, $"{flight.Position}");
        flight = Low(Stones((new(-2, -.1f, -12), new(2, .6f, -4))));
        Run(flight, 1, new(0, 0, 1, 0));
        while (flight.Position.Z > -5.5f) Run(flight, Tick, new(1, 0, 1e-4f, 0));
        Run(flight, 4, new(0, 0, -1, 0));
        Check("pressed down over the block, it stays above it", flight.Position.Y is > .59f and < .70f && flight.Position.Z < -4, $"{flight.Position}, the top at 0.60");

        // Turning low down swings a leg into a narrow post.
        flight = Low(Stones((new(-.05f, -.1f, -.45f), new(.05f, .4f, -.36f))));
        var yaw = 0f;
        for (var i = 0; i < 360; i++)
        {
            flight.Update(Tick, new(0, 0, 0, 1));
            if (flight.Rocks!.Deepest(Craft, Standing(flight), DroneFlight.Rocky) is not null) yaw = float.NaN;
            else if (float.IsFinite(yaw)) yaw = flight.Yaw;
        }

        Check("turning, a leg stops at a post", yaw is > .3f and < .75f, $"{float.RadiansToDegrees(yaw):F0} degrees");

        // The automatic round, 3.4 m up and 9 m around the start, meets a tower.
        flight = Fly(Stones((new(6, -.1f, -3), new(12, 5, 3)), (new(-12, -.1f, -3), new(-6, 5, 3))));
        flight.Launch();
        var (highest, into, sides) = (0f, false, 0);
        for (var i = 0; i < 90 / Tick; i++)
        {
            var before = flight.Position;
            flight.Update(Tick, default);
            highest = MathF.Max(highest, flight.Position.Y);
            into |= flight.Rocks!.Deepest(Craft, Standing(flight), DroneFlight.Rocky) is not null;
            if (before.Z * flight.Position.Z < 0 && MathF.Abs(flight.Position.X) > 5) sides++;
        }

        Check("the automatic round rises over 5 m rocks in its way and goes on", !into && highest is > 5 and < 6 && sides >= 3, $"up to {highest:F2} m, passed {sides} times");

        // Told of a rock it stands in: up and away, and not down on it again.
        flight = Fly(Stones(Stone(.3f, -.3f, .12f, .2f)));
        flight.Launch();
        Run(flight, 2);
        Check("a drone parked in a rock can take off", flight.Position.Y > 1.5f);
        flight.Land();
        Run(flight, 10);
        Check("and does not land there again", !flight.Active && new Vector2(flight.Position.X, flight.Position.Z).Length() > .1f);

        flight = Fly(Stones(Stone(.3f, -.3f, .5f, .2f)));
        flight.Launch();
        Run(flight, 2);
        Run(flight, 4, new(0, 0, -1, 0));
        Check("nor sink back into it from above", flight.Position.Y is > .49f and < .6f, $"{flight.Position.Y:F2} m over the ground, the rock is 0.50");

        // Turned: its nose is where the drawn one is.
        IReadOnlyList<Vector3> nose = [.. Box(new(-.05f, .05f, .7f), new(.05f, .1f, .9f))];
        flight = new(Vector3.Zero, new(30, 0, 30), (_, _) => 0) { Underside = new([.. Box(new(-.1f, 0, -.1f), new(.1f, .3f, .1f))], nose) };
        flight.Launch();
        Run(flight, .6f, new(0, 0, 0, 1));
        var (east, south) = (.8f * MathF.Sin(flight.Yaw), -.8f * MathF.Cos(flight.Yaw));
        flight.Rocks = Stones(Stone(flight.Position.X + east, flight.Position.Z + south, .2f, .15f));
        var under = flight.CanStand(new(flight.Position.X, flight.Position.Z), out var atNose);
        flight.Rocks = Stones(Stone(flight.Position.X - east, flight.Position.Z + south, .2f, .15f));
        Check("turned to the right, its nose meets a rock ahead on the right and none on the left", !under && atNose?.Part == 1 && flight.CanStand(new(flight.Position.X, flight.Position.Z), out _) && flight.Yaw is > .5f and < 1.2f, $"{float.RadiansToDegrees(flight.Yaw):F0} degrees");

        // From low down the way to the clear place leads over the rock itself.
        flight = Low(Stones((new(-.9f, -.1f, -.9f), new(.9f, .06f, .9f))));
        Check("a landing from low down first gets to its place", flight.Land());
        Run(flight, 20);
        Check("and stands clear", !flight.Active && flight.CanStand(new(flight.Position.X, flight.Position.Z), out _), $"{flight.Position}");

        // Nothing at stake: the same flight to the last bit.
        float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));
        var start = new Vector3(0, Hills(0, 0)!.Value + .006f, 0);
        DroneFlight was = Fly(null, Hills, start), now = Fly(SolidRocks.From([.. Box(new(20, -1, 20), new(21, 2, 21))], Hills), Hills, start);
        var same = true;
        foreach (var one in new[] { was, now }) one.Launch();
        for (var i = 0; i < 6000; i++)
        {
            DroneFlight.Stick stick = (i / 500 % 4) switch { 0 => default, 1 => new(1, .3f, 0, .4f), 2 => new(-.5f, 1, -.6f, 0, true), _ => new(0, 0, .5f, -1) };
            if (i == 5000) { was.Land(); now.Land(); }
            if (i > 5000) stick = default;
            was.Update(Tick, stick);
            now.Update(Tick, stick);
            same &= was.Position == now.Position && was.Yaw == now.Yaw && was.Mode == now.Mode && was.LastMotionLimit == now.LastMotionLimit;
        }

        Check("away from rocks the flight is the same to the last bit, landing included", same && !now.Active);

        // A route of the remote control does not lead through a rock.
        flight = Fly(null);
        flight.Launch();
        Run(flight, 3);
        Run(flight, 1.2f, new(0, 0, -1, 0));
        var free = flight.PlanTraverse(0, 12);
        flight.Rocks = Stones((new(-2, -.1f, flight.Position.Z - 8), new(2, 5, flight.Position.Z - 7)));
        var ends = flight.PlanTraverse(0, 12);
        Check("a planned route ends in front of a rock", free is { PlannedDistanceM: 12 } && ends is { Limit: "ROCKS", PlannedDistanceM: > 5.9f and < 6.5f }, $"{ends?.PlannedDistanceM:F2} m, {ends?.Limit}");

        float Through(Func<SolidRocks, DroneFlight> low, SolidRocks rocks)
        {
            var old = low(rocks);
            old.Rocks = null;
            Run(old, 4, new(1, 0, 0, 0));
            return old.Position.Z;
        }
    }

    private static Matrix4x4 Standing(DroneFlight flight) => Matrix4x4.CreateRotationY(MathF.PI - flight.Yaw) * Matrix4x4.CreateTranslation(flight.Position);

    // ---------------------------------------------------------------- the walking camera

    private static WalkCamera Walker(SolidRocks? rocks, Func<float, float, float?>? ground = null, IWalkContact? contact = null)
    {
        ground ??= (_, _) => 0;
        var eye = new Vector3(0, ground(0, 0)!.Value + 2, 0);
        return new(new Stage("check", eye, eye - Vector3.UnitZ, 100, default, 10, _ => throw new InvalidOperationException(), ground, Contact: contact)) { Rocks = rocks };
    }

    private static void Walk(WalkCamera camera, int frames, int forward = 1, int right = 0, bool fast = false, float seconds = 1f / 60)
    {
        for (var i = 0; i < frames; i++) camera.Walk(forward, right, seconds, fast);
    }

    private static void InventedWalk()
    {
        var one = Stones(Stone(0, -4, .5f, .6f));
        var camera = Walker(null);
        Walk(camera, 200);
        Check("RED: as it was, the walker goes through a 50 cm rock", camera.Eye.Z < -9);
        camera = Walker(one);
        Walk(camera, 200);
        Check("GREEN: it stops in front of it, and the eye keeps its height", camera.Eye.Z is > -3.46f and < -3.39f && camera.Eye is { X: 0, Y: 2 } && camera.Reason() == "rock 50 cm" && camera.Reason(true) == "roche 50 cm", $"z {camera.Eye.Z:F3}, touched at -3.450");
        var still = (camera.Eye, camera.Target);
        Walk(camera, 100);
        Check("a refused step moves nothing", still == (camera.Eye, camera.Target));
        Walk(camera, 1, 0);
        Check("at rest it no longer says so", camera.Reason() == "");
        Walk(camera, 60, -1);
        Check("it can walk back", camera.Eye.Z > -.6f && camera.Reason() == "");
        foreach (var (fast, seconds) in new[] { (true, 1f / 60), (true, .1f), (false, .1f) })
        {
            camera = Walker(Stones(Stone(0, -4, .5f, .06f)));
            Walk(camera, 200, 1, 0, fast, seconds);
            Check($"nor does a {(fast ? "fast" : "slow")} step of {seconds * 1000:F0} ms pass a 6 cm thin post", camera.Eye.Z > -3.73f, $"z {camera.Eye.Z:F2}");
            var gap = 9f;
            for (var start = -.24f; start < .25f; start += .06f)
            {
                camera = Walker(Stones(Stone(start, -4, .5f, .06f)));
                for (var i = 0; i < 200; i++)
                {
                    Walk(camera, 1, 1, 0, fast, seconds);
                    gap = MathF.Min(gap, Vector2.Distance(new(camera.Eye.X, camera.Eye.Z), new(Math.Clamp(camera.Eye.X, start - .03f, start + .03f), Math.Clamp(camera.Eye.Z, -4.03f, -3.97f))));
                }
            }

            Check("met off its middle, the walker never comes nearer than its own width", gap >= WalkCamera.BodyRadius - 1e-4f, $"{gap:F4} m");
        }

        camera = Walker(Stones(Stone(0, -4, .29f, .6f)));
        Walk(camera, 200);
        Check("a 29 cm rock is stepped over", camera.Eye.Z < -9 && camera.Reason() == "" && camera.Eye.Y == 2);
        camera = Walker(Stones(Stone(.6f, -4, .5f, .6f)));
        Walk(camera, 200);
        Check("a rock 5 cm beside the walker does not stop it", camera.Eye.Z < -9);

        camera = Walker(Stones((new(-3, -.1f, -5), new(3, 1, -4))));
        camera.Look(.6f, 0);
        Walk(camera, 600);
        Check("along a wall it slides on to the open", camera.Eye.X > 3.2f && camera.Eye.Z < -6, $"{camera.Eye}");

        camera = Walker(SolidRocks.From([.. Enumerable.Range(0, 24).SelectMany(i => new Vector3[] { new(.2f, .8f, -4), Round(i), Round(i + 1) })], (_, _) => 0));
        Walk(camera, 300);
        Check("around a round rock it finds its way, still looking ahead", camera.Eye.Z < -8 && camera.Direction == -Vector3.UnitZ && MathF.Abs(camera.Eye.X) is > .4f and < 1.6f, $"{camera.Eye}");
        camera = Walker(Stones((new(-6, -.1f, -5), new(6, 1, -4))));
        Walk(camera, 600);
        Check("straight at a wall it stands still", camera.Eye.X == 0 && camera.Eye.Z > -3.76f, $"{camera.Eye}");
        static Vector3 Round(int i) => new(.2f + MathF.Cos(MathF.Tau * i / 24), 0, -4 + MathF.Sin(MathF.Tau * i / 24));

        camera = Walker(Stones(Stone(0, 0, .5f, 1)));
        Walk(camera, 100);
        Check("one that stands in a rock can leave it", camera.Eye.Z < -4);
        Walk(camera, 200, -1);
        Check("and not walk in again", camera.Eye.Z is < -.74f and > -.82f, $"z {camera.Eye.Z:F2}");
        camera = Walker(Stones(Stone(0, 0, .5f, 1), Stone(0, -1, .5f, .4f)));
        Walk(camera, 100);
        Check("leaving one does not open the next", camera.Eye.Z > -.6f, $"z {camera.Eye.Z:F2}");

        var plate = Stones((new(-5, -.1f, -5), new(5, 1, 5)));
        Check("the middle of a wide rock is in the rock", plate.Nearest(new(.7f, 0, 1.1f), .25f, .3f) is { Distance: 0 } && plate.Nearest(new(5.2f, 0, 0), .25f, .3f) is { Distance: > .19f and < .21f } && plate.Nearest(new(5.3f, 0, 0), .25f, .3f) is null);

        // Ground with its own contact, such as the slope stop.
        var contact = new Anywhere();
        camera = Walker(one, null, contact);
        Walk(camera, 200);
        Check("on ground with its own contact it stops too, and the contact is not told of the step", camera.Eye.Z > -3.46f && contact.Last.Y < 3.46f, $"z {camera.Eye.Z:F2}");

        float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));
        WalkCamera was = Walker(null, Hills), now = Walker(SolidRocks.From([.. Box(new(400, -1, 400), new(401, 2, 401))], Hills), Hills);
        var same = true;
        for (var i = 0; i < 4000; i++)
        {
            foreach (var each in new[] { was, now })
            {
                each.Look(.004f * MathF.Sin(i * .01f), 0);
                each.Walk(i % 700 < 500 ? 1 : -1, i % 300 < 90 ? 1 : 0, 1f / 60, i % 900 < 200);
            }

            same &= was.Eye == now.Eye && was.Target == now.Target;
        }

        Check("away from rocks the walk is the same to the last bit", same && was.Eye.Length() > 10);
    }

    private sealed class Anywhere : IWalkContact
    {
        public Vector2 Last { get; private set; }

        public bool TryMove(Vector2 from, Vector2 to)
        {
            Last = to;
            return true;
        }

        public float Speed(Vector2 at) => 3;

        public float? EyeAt(Vector2 at) => 2;
    }

    // ---------------------------------------------------------------- the engine's own drone, ground and rocks

    private static void EngineFlightAndWalk(string assets, string terrain)
    {
        var stage = TerrainTile.Load(terrain).GroundLevelStage();
        var ground = stage.Ground!;
        var robots = new RobotPilot(assets, stage);
        var rocks = stage.BuildMesh(new LandingMarker(0, 0)).Rocks!;
        var parts = robots.HelicopterUnderside();
        var parked = robots.IngenuityAnchor!.Value;
        Check("the drone's own mesh from below has a size it can have", parts.Lowest is > -.02f and < .02f && parts.Reach is > .6f and < 1, $"lowest {parts.Lowest * 1000:F0} mm, {parts.Reach:F2} m to its farthest corner");

        // The highest rock near enough, that a foot or the belly would come down on.
        var rock = rocks.Rocks.Where(r => DroneFlight.Rocky.Stops(r) && Vector2.Distance(Middle(r), new(parked.X, parked.Z)) < 25 && Vector2.Distance(Middle(r), Middle(robots.CinemaAnchor!.Value)) > 6)
            .OrderByDescending(r => r.Height).First();
        Console.WriteLine($"     landing on rock {rock.Id}, {rock.Height * 100:F0} cm high, {rock.Width * 100:F0} cm wide, at east {Middle(rock).X:F2}, north {-Middle(rock).Y:F2}");
        var (red, _) = LandOn(null);
        var sunk = rocks.Deepest(parts, Standing(red), DroneFlight.Rocky);
        Check("RED: as it was, it lands in the rock", !red.Active && sunk is { Depth: > .03f }, $"{sunk?.Depth * 100:F0} cm deep, part {sunk?.Part}");
        var (green, why) = LandOn(rocks);
        var moved = Vector2.Distance(Middle(green.Position), Middle(rock));
        Check("GREEN: it lands beside it, clear of every rock", !green.Active && rocks.Deepest(parts, Standing(green), DroneFlight.Rocky) is null && moved <= DroneFlight.LandingReach + .1f, $"{moved:F2} m away; {why}");

        // Anywhere in the area it may fly over.
        var (here, near, none) = (0, 0, 0);
        var random = new Random(27);
        var probe = robots.CreateDrone(stage)!;
        probe.Rocks = rocks;
        for (var i = 0; i < 400; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            var place = Middle(parked) + (new Vector2(sin, cos) * (30 * MathF.Sqrt(random.NextSingle())));
            if (probe.CanStand(place, out _)) here++;
            else if (Enumerable.Range(0, 48).Any(k => probe.CanStand(place + (new Vector2(MathF.Cos(k), MathF.Sin(k)) * (k / 16f)), out _))) near++;
            else none++;
        }

        Check("there is room to land almost everywhere", none == 0, $"of 400 places within 30 m, {here} clear, {near} with a clear one close by, {none} without");

        // A round of the automatic flight and the smoke's sticks: with these rocks, as before.
        DroneFlight was = robots.CreateDrone(stage)!, now = robots.CreateDrone(stage)!;
        now.Rocks = rocks;
        was.Launch();
        now.Launch();
        var same = true;
        for (var i = 0; i < 3600; i++)
        {
            DroneFlight.Stick stick = i is > 300 and < 700 ? new(.7f, .6f, .4f, .5f) : default;
            was.Update(1f / 60, stick);
            now.Update(1f / 60, stick);
            same &= was.Position == now.Position && was.Yaw == now.Yaw;
        }

        Check("the automatic round is the same to the last bit", same && now.Active);
        double Cost(SolidRocks? told)
        {
            var flight = robots.CreateDrone(stage)!;
            flight.Rocks = told;
            flight.Launch();
            var samples = new double[6000];
            for (var i = 0; i < samples.Length; i++)
            {
                var began = Stopwatch.GetTimestamp();
                flight.Update(1f / 60, i < 600 ? default : new(i / 300 % 2 == 0 ? .4f : -.4f, .1f, -1, .2f)); // close to the ground
                samples[i] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
            }

            Array.Sort(samples);
            Console.WriteLine($"     drone, {(told is null ? "as it was" : "with rocks")}: p50 {samples[3000]:F1} us, p95 {samples[5700]:F1} us, p99 {samples[5940]:F1} us a frame");
            return samples[5700];
        }

        Cost(null);
        Check("a frame of flight stays cheap", Cost(rocks) < 1000);
        var search = robots.CreateDrone(stage)!;
        search.Launch();
        Run(search, 2);
        search.Rocks = SolidRocks.From([.. Box(search.Position - new Vector3(6), search.Position + new Vector3(6, -2, 6))], ground);
        var start = Stopwatch.GetTimestamp();
        var refused = !search.Land();
        Check("the longest search for a place to land", refused && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 200, $"{Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms, once");

        // The walker on the same ground.
        var walkerStops = rocks.Rocks.Count(r => r.Height >= WalkCamera.StepOver);
        var camera = new WalkCamera(stage) { Rocks = rocks };
        var free = new WalkCamera(stage);
        var differs = 0;
        for (var i = 0; i < 20_000; i++)
        {
            foreach (var each in new[] { camera, free })
            {
                each.Look(.02f * MathF.Sin(i * .003f), 0);
                each.Walk(1, 0, 1f / 60);
            }

            if (camera.Eye != free.Eye) differs++;
        }

        Check("the walker meets only rocks higher than a step", walkerStops > 0 || differs == 0, $"{walkerStops} of {rocks.Rocks.Count} rocks here are {WalkCamera.StepOver * 100:F0} cm or more");
        var pillar = rocks.With("pillar", [.. Box(stage.Eye + new Vector3(-20, -4, -6), stage.Eye + new Vector3(20, 1, -5))]);
        camera = new WalkCamera(stage with { Target = stage.Eye - Vector3.UnitZ }) { Rocks = pillar };
        Walk(camera, 300);
        Check("and stops at a wall on this ground", camera.Reason() == "pillar" && camera.Eye.Z > stage.Eye.Z - 5 + .24f, $"{stage.Eye.Z - camera.Eye.Z:F2} m on, the wall at 5");

        (DroneFlight, string) LandOn(SolidRocks? known)
        {
            var flight = robots.CreateDrone(stage)!;
            flight.Launch();
            Run(flight, 3);
            for (var i = 0; i < 9000; i++)
            {
                var way = Middle(rock) - Middle(flight.Position);
                var speed = way.Length() > 1e-4f ? Vector2.Normalize(way) * Math.Min(2.2f, way.Length() * 1.2f) : Vector2.Zero;
                if (way.Length() < .004f) break;
                var forward = new Vector2(MathF.Sin(flight.Yaw), -MathF.Cos(flight.Yaw));
                flight.Update(Tick, new(Vector2.Dot(speed, forward) / 3.2f, Vector2.Dot(speed, new(-forward.Y, forward.X)) / 2.4f, 1e-4f, 0));
            }

            flight.Rocks = known;
            flight.Land();
            var reason = flight.Reason();
            Run(flight, 20);
            return (flight, reason);
        }
    }

    // Among the bricks' stones, tens of thousands of them, up to half a metre high.
    private static void Bricks(string assets, string terrain, string folder)
    {
        var tile = TerrainTile.Load(terrain);
        var stage = tile.GroundLevelStage();
        var ground = stage.Ground!;
        var robots = new RobotPilot(assets, stage);
        var site = SiteBricks.Load(folder, tile.SamplesSha256);
        Environment.SetEnvironmentVariable(SiteStones.DunesVariable, "0"); // the stones alone first
        SiteStones.Found(site);
        var rocks = SiteStones.With(stage.BuildMesh(new LandingMarker(0, 0)).Rocks, ground)!;
        var high = rocks.Rocks.Where(r => r.Height >= WalkCamera.StepOver).ToArray();
        Check("bricks: their stones are listed with the scene's own", rocks.Rocks.Count > 10_000, $"{rocks.Rocks.Count} stones, up to {rocks.Rocks.Max(r => r.Height) * 100:F0} cm; {high.Length} too high for the walker to step over");

        // Hardly any is that high. The sixty highest, made two and a half times larger where they stand, are.
        var chosen = rocks.Rocks.Skip(rocks.Rocks.Count - 40_000).OrderByDescending(r => r.Height).Take(60).ToArray();
        var larger = new List<Vector3>();
        for (var i = 0; i < site.Stones.Length; i += 3)
            foreach (var r in chosen)
                if (In(r, site.Stones[i].Position) && In(r, site.Stones[i + 1].Position) && In(r, site.Stones[i + 2].Position))
                {
                    var foot = new Vector3(Middle(r).X, r.High.Y - r.Height, Middle(r).Y);
                    for (var k = 0; k < 3; k++) larger.Add(foot + ((site.Stones[i + k].Position - foot) * 2.5f));
                    break;
                }

        var big = SolidRocks.From(larger, ground);
        high = [.. big.Rocks.Where(r => r.Height >= .35f)];

        // Straight at each of the highest ones, and a little to either side of it.
        var (walks, through, past, stopped, inside) = (0, 0, 0, 0, 0);
        foreach (var rock in high)
            foreach (var side in new[] { -.2f, 0, .2f })
            {
                float Go(SolidRocks? known)
                {
                    var begin = new Vector3(Middle(rock).X + side, 0, Middle(rock).Y + 3);
                    if (ground(begin.X, -begin.Z) is not { } feet || big.Nearest(begin with { Y = feet }, WalkCamera.BodyRadius, WalkCamera.StepOver) is not null) return 9;
                    var eye = begin with { Y = feet + 2 };
                    var camera = new WalkCamera(stage with { Eye = eye, Target = eye - Vector3.UnitZ }) { Rocks = known };
                    var least = 9f;
                    for (var i = 0; i < 180; i++)
                    {
                        camera.Walk(1, 0, 1f / 60);
                        least = MathF.Min(least, big.Nearest(camera.Eye - new Vector3(0, 2, 0), 5, WalkCamera.StepOver)?.Distance ?? 9);
                    }

                    if (known is null) return least;
                    if (camera.Eye.Z < rock.Low.Z - .2f) past++;
                    else stopped++;
                    return least;
                }

                var (was, now) = (Go(null), Go(big));
                if (was < .1f) through++;
                walks++;
                if (now < WalkCamera.BodyRadius - 1e-4f) inside++;
            }

        Check("bricks RED: as it was, the walker goes through them", through > walks / 2, $"{through} of {walks} walks at {high.Length} stones of {high.Min(r => r.Height) * 100:F0} to {high.Max(r => r.Height) * 100:F0} cm");
        Check("bricks GREEN: it goes around or stops, never through", inside == 0 && past > stopped, $"{past} times past the stone, {stopped} times stopped");

        var drone = robots.CreateDrone(stage)!;
        drone.Rocks = rocks;
        var parked = Middle(robots.IngenuityAnchor!.Value);
        var random = new Random(27);
        var (clear, aside, refused, worst) = (0, 0, 0, 0f);
        for (var i = 0; i < 120; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            var place = parked + (new Vector2(sin, cos) * (28 * MathF.Sqrt(random.NextSingle())));
            if (Vector2.Distance(place, Middle(robots.CinemaAnchor!.Value)) < 7 || ground(place.X, -place.Y) is not { } floor) continue;
            // Straight there; the way is not what is asked.
            var flight = new DroneFlight(new(place.X, floor, place.Y), new(1000, 0, 1000), ground) { Underside = robots.HelicopterUnderside(), Rocks = rocks };
            flight.Launch();
            Run(flight, 2);
            if (!flight.Land()) { refused++; continue; }
            Run(flight, 25);
            var far = Vector2.Distance(place, Middle(flight.Position));
            if (flight.Active || rocks.Deepest(flight.Underside!, Standing(flight), DroneFlight.Rocky) is not null) worst = float.NaN;
            else worst = MathF.Max(worst, far);
            if (far > .01f) aside++;
            else clear++;
        }

        Check("bricks: wherever it lands, the drone stands clear", float.IsFinite(worst) && clear + aside > 80, $"{clear} times where it was, {aside} times up to {worst:F2} m aside, {refused} times refused");
        BricksClimb(assets, stage, rocks);
        BricksDunes(assets, stage, rocks, site);
        var began = Stopwatch.GetTimestamp();
        for (var i = 0; i < 20_000; i++) big.Nearest(high[i % high.Length].Low, WalkCamera.BodyRadius, WalkCamera.StepOver);
        Console.WriteLine($"     walker: {Stopwatch.GetElapsedTime(began).TotalMicroseconds / 20_000:F1} us a look beside a large stone");
        var tallest = rocks.Rocks.Where(r => Vector2.Distance(Middle(r), parked) < 28 && Vector2.Distance(Middle(r), Middle(robots.CinemaAnchor!.Value)) > 6).OrderByDescending(r => r.Height).Take(4);
        tallest = tallest.Append(rocks.Rocks.MaxBy(r => r.Height));
        foreach (var r in tallest) Console.WriteLine(FormattableString.Invariant($"     a high one: {r.Height * 100:F0} cm high, {r.Width * 100:F0} cm wide, at {Middle(r).X:F2},{-Middle(r).Y:F2}"));
    }

    private static Vector2 Middle(SolidRocks.Rock rock) => new((rock.Low.X + rock.High.X) / 2, (rock.Low.Z + rock.High.Z) / 2);

    private static Vector2 Middle(Vector3 at) => new(at.X, at.Z);
}

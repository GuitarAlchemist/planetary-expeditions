using System.Numerics;
using PlanetaryExpeditions;

/// <summary>The rover's drive, the keys that belong to each mode, and quitting. No window, GPU or mission data.</summary>
internal static class RoverCheck
{
    private static readonly Vector3[] Wheels =
        [new(-1.1f, 0, -1.2f), new(-1.1f, 0, 0), new(-1.1f, 0, 1.1f), new(1.1f, 0, -1.2f), new(1.1f, 0, 0), new(1.1f, 0, 1.1f)];

    private static readonly RoverDrive.Stick Ahead = new(1, 0), Back = new(-1, 0), Right = new(0, 1);
    private static readonly ExploreView Walking = new(new(3, 2, 4), new(3.1f, 1.9f, 5));

    public static void Run(Action<bool, string> check)
    {
        Keys(check);
        Quitting(check);
        Route(check);
        Edges(check);
        Motion(check);
    }

    private static void Keys(Action<bool, string> check)
    {
        bool onlyPlainAsks = true, onlyPlainDrives = true, driveKeepsEscape = true;
        for (var bits = 0; bits < 128; bits++)
        {
            bool On(int bit) => (bits >> bit & 1) == 1;
            var modes = new PilotModes(On(0), On(1), On(2), On(3), On(4), On(5), On(6));
            onlyPlainAsks &= modes.Escape == EscapeAction.AskQuit == ((bits & 63) == 0);
            onlyPlainDrives &= modes.CanDrive == (bits == 0);
            if ((bits & 63) == 32) driveKeepsEscape &= modes.Escape == EscapeAction.LeaveRover;
        }

        check(onlyPlainAsks, "in all 128 mode combinations Escape asks about quitting only when no mode is on");
        check(onlyPlainDrives, "driving starts from plain walking only, not from a menu, shot, moon, telescope, flight or hop");
        check(driveKeepsEscape, "Escape while driving goes back to walking");
        check(new PilotModes(false, false, false, false, true, false, false).Escape == EscapeAction.LandDrone
            && new PilotModes(false, false, false, true, false, false, false).Escape == EscapeAction.CloseScope
            && new PilotModes(false, false, true, false, false, false, false).Escape == EscapeAction.LeaveMoon
            && new PilotModes(false, true, false, false, false, false, false).Escape == EscapeAction.StopCinema
            && new PilotModes(true, true, true, true, true, true, true).Escape == EscapeAction.CloseWheel,
            "Escape keeps its earlier meaning in the drone, telescope, moon, shot and menu");
    }

    private static void Quitting(Action<bool, string> check)
    {
        var quit = new QuitPrompt();
        check(!quit.Confirm(0), "Enter alone never quits");
        quit.Escape(1);
        check(quit.Open, "one Escape only asks");
        quit.Escape(1.1);
        check(!quit.Open && !quit.Confirm(1.2), "a second Escape takes the question back");
        quit.Escape(2);
        check(quit.Confirm(3) && !quit.Open, "Escape then Enter quits");
        quit.Escape(4);
        quit.Cancel();
        check(!quit.Confirm(4.1), "another key takes the question back");
        quit.Escape(5);
        check(!quit.Expire(5 + QuitPrompt.Seconds) && quit.Expire(5.1 + QuitPrompt.Seconds) && !quit.Expire(20) && !quit.Confirm(20),
            "the question runs out once and a late Enter does nothing");
        quit.Escape(30);
        check(!quit.Confirm(30.1 + QuitPrompt.Seconds), "Enter after the time limit does not quit, even before a frame has run");
    }

    private static void Route(Action<bool, string> check)
    {
        var drive = Flat();
        var parked = drive.Position;
        drive.Tick(Ahead);
        check(drive.Position == parked && drive.Ticks == 0 && drive.Motion is null, "the rover ignores the sticks until driving starts");
        check(drive.Enter(Walking) && !drive.Enter(default) && drive.Position == parked && drive.Motion is null, "starting to drive moves nothing");
        Steps(drive, Ahead, 60);
        check(Math.Abs(drive.Position.Z - parked.Z - RoverDrive.Speed) < 1e-3f && Math.Abs(drive.Position.X - parked.X) < 1e-4f, "one second ahead is half a metre the way it faces");
        var there = drive.Position;
        check(drive.Leave() == Walking && !drive.Active && drive.Position == there, "leaving gives the exact walking view back and the rover stays");
        drive.Update(1, Ahead);
        check(drive.Position == there, "a rover that was left does not drive on");
        check(drive.Enter(Walking), "driving can start again");
        Steps(drive, Back, 60);
        check(Vector3.Distance(drive.Position, parked) < 1e-3f, "one second back returns to where it was parked");
        Steps(drive, Right, 60);
        Steps(drive, Ahead, 60);
        check(Math.Abs(drive.Heading - RoverDrive.TurnRate) < 1e-4f && drive.Position.X < parked.X - .1f, "a right turn from south heads west");

        RoverDrive.Stick Plan(long tick) => tick < 90 ? Ahead : tick < 200 ? new(1, 1) : tick < 260 ? Right : new(-1, -1);
        var even = Flat(Hills);
        var uneven = Flat(Hills);
        even.Enter(Walking);
        uneven.Enter(Walking);
        while (even.Ticks < 400) even.Tick(Plan(even.Ticks));
        while (uneven.Ticks < 400) uneven.Tick(Plan(uneven.Ticks));
        check(even.Position == uneven.Position && even.Heading == uneven.Heading && even.Position != parked, "the same sticks replay the exact same route");
        var smooth = Flat(Hills);
        var jerky = Flat(Hills);
        smooth.Enter(Walking);
        jerky.Enter(Walking);
        for (var i = 0; smooth.Ticks < 240; i++) smooth.Update(1 / 144f, new(1, 1));
        float[] frames = [.011f, .035f, .004f, .016f];
        for (var i = 0; jerky.Ticks < 237; i++) jerky.Update(frames[i % 4], new(1, 1));
        while (jerky.Ticks < smooth.Ticks) jerky.Tick(new(1, 1));
        check(jerky.Ticks == smooth.Ticks && jerky.Position == smooth.Position && jerky.Heading == smooth.Heading, "the route does not depend on the frame rate");
        var stalled = Flat();
        stalled.Enter(Walking);
        stalled.Update(30, Ahead);
        check(stalled.Ticks <= 6, "a stalled frame does not become a leap");
    }

    private static void Edges(Action<bool, string> check)
    {
        float? Ends(float east, float north) => north > -6 ? 0 : null; // no data 6 m ahead of the parked rover
        var edge = Flat(Ends);
        edge.Enter(Walking);
        Steps(edge, Ahead, 1200);
        check(edge.Blocked == RoverBlock.UnknownGround && edge.Position.Z is > 4.8f and < 4.9f, "the front wheels stop at the end of the known ground");
        check(Under(edge).All(p => Ends(p.X, -p.Z) is 0), "every wheel still stands on known ground");
        var stopped = edge.Position;
        Steps(edge, Ahead, 60);
        check(edge.Position == stopped, "pushing on moves nothing");
        Steps(edge, Back, 60);
        check(edge.Blocked == RoverBlock.None && edge.Position.Z < stopped.Z - .4f, "backing away from the edge works");

        // Between the wheels: no wheel ever touches it.
        var belly = Flat((east, north) => Math.Abs(east) < .5f && north is < -4 and > -5 ? null : 0);
        belly.Enter(Walking);
        Steps(belly, Ahead, 1200);
        check(belly.Blocked == RoverBlock.UnknownGround && belly.Position.Z < 3, "a hole between the wheels stops it too");

        var nan = Flat((_, north) => north > -6 ? 0 : float.NaN);
        nan.Enter(Walking);
        Steps(nan, Ahead, 1200);
        check(nan.Blocked == RoverBlock.UnknownGround && float.IsFinite(nan.Position.Y), "a height that is not a number counts as unknown");

        var step = Flat((_, north) => north > -6 ? 0 : .5f);
        step.Enter(Walking);
        Steps(step, Ahead, 1200);
        check(step.Blocked == RoverBlock.UnevenGround && step.Position.Z < 4.91f, "a half-metre step stops it before a wheel hangs");
        var cliff = Refusal(() => Flat((_, north) => -north * 2));
        check(cliff.Contains(nameof(RoverBlock.TooSteep)), "a 63 degree slope is no place to drive");
        check(Refusal(() => Flat((_, _) => null)).Contains(nameof(RoverBlock.UnknownGround)), "no drive without ground under the parked rover");

        var hills = Flat(Hills);
        hills.Enter(Walking);
        var gaps = new List<float>();
        for (var i = 0; i < 900; i++)
        {
            hills.Tick(new(1, i % 300 < 100 ? 1 : 0));
            gaps.AddRange(Under(hills).Select(p => p.Y - Hills(p.X, -p.Z)!.Value));
        }

        check(gaps.Min() > -1e-3f && gaps.Max() <= RoverDrive.LargestGap + 1e-3f, "over hills no wheel sinks in or hangs more than 8 cm");

        var craft = new Vector3(0, 0, 5);
        var near = new RoverDrive(Vector3.Zero, Wheels, (_, _) => 0, () => craft);
        near.Enter(Walking);
        Steps(near, Ahead, 1200);
        check(near.Blocked == RoverBlock.Helicopter && Vector3.Distance(near.Position, craft) >= RoverDrive.HelicopterKeepOut - 1e-3f, "it stops short of the helicopter");
        craft = near.Position + new Vector3(0, 0, 1);
        Steps(near, Back, 1);
        check(near.Blocked == RoverBlock.None, "it can leave a helicopter that landed close by");

        var grown = Flat(Ends);
        grown.Enter(Walking);
        Steps(grown, Ahead, 1200);
        grown.Ground = (_, _) => 0;
        Steps(grown, Ahead, 120);
        check(grown.Position.Z > stopped.Z + .9f, "it drives on once the neighbouring ground has loaded");
    }

    private static void Motion(Action<bool, string> check)
    {
        var drive = Flat(Hills);
        drive.Enter(Walking);
        var before = Under(drive);
        for (var i = 0; i < 600; i++) drive.Tick(new(1, i < 200 ? 1 : 0));
        var motion = drive.Motion!.Value;
        var after = Under(drive);
        check(before.Zip(after).All(p => Vector3.Distance(Vector3.Transform(p.First, motion), p.Second) < 1e-3f), "the parked mesh lands where the wheels are");
        check(Math.Abs(motion.GetDeterminant() - 1) < 1e-3f && Vector3.Distance(before[0], after[0]) > 2, "it is moved, not stretched");

        var view = Matrix4x4.CreateLookAt(new(4, 3, 9), new(0, 1, 2), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(.9f, 1.6f, .1f, 500);
        var sun = Matrix4x4.CreateLookAt(new(30, 40, 20), Vector3.Zero, Vector3.UnitY) * Matrix4x4.CreateOrthographic(120, 120, 1, 200);
        Vector4 Column(int c) => c == 0 ? new(sun.M11, sun.M21, sun.M31, sun.M41) : c == 1 ? new(sun.M12, sun.M22, sun.M32, sun.M42) : new(sun.M13, sun.M23, sun.M33, sun.M43);
        check(before.All(p =>
        {
            var moved = new Vector4(Vector3.Transform(p, motion), 1);
            var here = new Vector4(p, 1);
            return Vector4.Distance(Vector4.Transform(moved, view), Vector4.Transform(here, MeshMotion.View(motion, view))) < 5e-3f
                && Enumerable.Range(0, 3).All(c => Math.Abs(Vector4.Dot(Column(c), moved) - Vector4.Dot(MeshMotion.Sun(motion, Column(c)), here)) < 1e-4f);
        }), "moving the view and the sun instead draws and shadows the mesh at its new place");
        var normal = Vector3.Normalize(new(.3f, .8f, -.2f));
        var toSun = MeshMotion.Sun(motion, Column(2));
        check(Math.Abs(Vector3.Dot(Vector3.TransformNormal(normal, motion), new(Column(2).X, Column(2).Y, Column(2).Z))
            - Vector3.Dot(normal, new(toSun.X, toSun.Y, toSun.Z))) < 1e-5f, "surfaces keep their right angle to the sun");

        var camera = drive.Camera(1 / 60f);
        check(camera.Eye.Y > Hills(camera.Eye.X, -camera.Eye.Z) && Vector3.Distance(camera.Eye, drive.Position) is > 3 and < 9, "the chase view is behind the rover and over the ground");
        var (position, heading) = (drive.Position, drive.Heading);
        drive.Orbit(1, .2f);
        drive.Camera(1);
        check(drive.Position == position && drive.Heading == heading, "looking around does not steer");
    }

    private static float? Hills(float east, float north) => (.25f * MathF.Sin(east * .3f)) + (.2f * MathF.Cos(north * .25f));

    private static RoverDrive Flat(Func<float, float, float?>? ground = null) => new(Vector3.Zero, Wheels, ground ?? ((_, _) => 0));

    private static void Steps(RoverDrive drive, RoverDrive.Stick stick, int count)
    {
        for (var i = 0; i < count; i++) drive.Tick(stick);
    }

    private static Vector3[] Under(RoverDrive drive)
    {
        if (drive.Place(new(drive.Position.X, drive.Position.Z), drive.Heading, out var pose) != RoverBlock.None) throw new Exception("The rover stands where it may not.");
        return [.. Wheels.Select(w => Vector3.Transform(w, pose))];
    }

    private static string Refusal(Action action)
    {
        try { action(); }
        catch (InvalidDataException e) { return e.Message; }
        return "";
    }
}

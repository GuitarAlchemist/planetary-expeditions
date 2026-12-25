using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Drives the app's own rover, with its real wheels, over a real terrain tile. No window or GPU.</summary>
internal static class RoverDriveCheck
{
    public static void Run(string assets, string terrain, Action<string, bool, string> check)
    {
        var stage = TerrainTile.Load(terrain).GroundLevelStage();
        var ground = stage.Ground!;
        var robots = new RobotPilot(assets, stage);
        var parkedWheels = robots.RoverMesh()[robots.RoverBodyVertexCount..];
        var parked = robots.CinemaAnchor!.Value;
        check("rover refuses missing ground", robots.CreateRoverDrive(stage with { Ground = null }, null) is null, "unsupported");
        var smallSector = SectorCheck.Flat(30, (x, y) => x == 15 && y == 15, new(Vector2.Zero, Vector2.UnitY));
        check("rover refuses stereo sector without swept-volume contact", robots.CreateRoverDrive(stage with { Contact = smallSector }, null) is null, "unknown millimetre hole");
        var first = robots.CreateRoverDrive(stage, null);
        check("the parked rover can be driven", first is not null, $"parked at {parked}");
        check("driving starts exactly where the mesh was placed", first!.Position == parked && first.Motion is null, $"{first.Position}");

        // Every wheel's lowest vertex, in the mesh the renderer draws.
        var free = 0;
        float sunk = 0, hanging = 0;
        for (var way = 0; way < 8; way++)
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Enter(default);
            var turn = way <= 4 ? 1 : -1;
            var target = MathF.PI / 4 * (way <= 4 ? way : 8 - way);
            for (var i = 0; i < 1200 && MathF.Abs(drive.Heading) < target - .004f; i++) drive.Tick(new(0, turn));
            var turned = drive.Blocked;
            var from = drive.Position;
            var route = 0f;
            var stops = 0;
            for (var i = 0; i < 1800; i++) // 30 s, at most 15 m
            {
                var last = drive.Position;
                drive.Tick(new(1, 0));
                route += Vector2.Distance(new(last.X, last.Z), new(drive.Position.X, drive.Position.Z));
                if (drive.Blocked != RoverBlock.None) stops++;
                if (i % 60 != 0 || drive.Motion is not { } motion) continue;
                var lowest = Wheels(parkedWheels.Select(v => Vector3.Transform(v.Position, motion)), drive);
                foreach (var point in lowest)
                {
                    var gap = point.Y - ground(point.X, -point.Z)!.Value;
                    sunk = MathF.Min(sunk, gap);
                    hanging = MathF.Max(hanging, gap);
                }
            }

            if (route > 14.9f) free++;
            Console.WriteLine(FormattableString.Invariant($"ROVER way {way * 45,3} deg: turn {turned}, {route:F2} m of 15, {stops} stopped ticks, last {drive.Blocked}, from {from} to {drive.Position}"));
        }

        check("it can drive away from where it is parked", free >= 7, $"{free} of 8 ways clear for 15 m; the helicopter is in the other");
        check("the wheels' lowest points neither sink in nor hang more than 8 cm", sunk > -.02f && hanging < RoverDrive.LargestGap + .02f,
            FormattableString.Invariant($"{sunk:F4} to {hanging:F4} m"));
    }

    // Of the drawn wheel vertices, the lowest by side and axle in the rover's own axes, as the app picks its contacts.
    private static IEnumerable<Vector3> Wheels(IEnumerable<Vector3> points, RoverDrive drive)
    {
        var (sin, cos) = MathF.SinCos(drive.Heading);
        return points.GroupBy(p =>
        {
            var d = p - drive.Position;
            var (x, z) = ((d.X * cos) + (d.Z * sin), (d.Z * cos) - (d.X * sin));
            return (Math.Sign(x), z < -.55f ? -1 : z > .5f ? 1 : 0);
        }).Select(g => g.MinBy(p => p.Y));
    }
}

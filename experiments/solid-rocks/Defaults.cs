using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>Without a setting nothing of this is there: no list of rocks, no arms, no turning wheels, and the rover drives where it drove.</summary>
internal static partial class SolidRocksCheck
{
    private static readonly string[] Switches = [SolidRocks.Variable, "PLANETARY_DRONE_ROCKS", "PLANETARY_WALK_ROCKS", RoverSuspension.Variable, RoverSuspension.RollVariable, RoverSuspension.SteerVariable, SiteStones.DunesVariable, RobotSwitches.All];

    private static void AsBefore(string? assets, string? terrain)
    {
        var given = Switches.Select(Environment.GetEnvironmentVariable).ToArray();
        foreach (var name in Switches) Environment.SetEnvironmentVariable(name, null);
        Check("defaults: no rocks are listed for anybody", !SolidRocks.Enabled);
        Check("defaults: the rover goes over nothing, its wheels neither turn nor steer", !RoverSuspension.Enabled && !RoverSuspension.Rolls && !RoverSuspension.Steers && !SiteStones.Dunes);
        OneByOne();
        if (assets is not null && terrain is not null)
        {
            var stage = TerrainTile.Load(terrain).GroundLevelStage();
            var mesh = stage.BuildMesh(new LandingMarker(0, 0));
            Check("defaults: the engine's mesh has no list of rocks", mesh.Rocks is null);
            var robots = new RobotPilot(assets, stage);
            var drive = robots.CreateRoverDrive(stage, null)!;
            Check("defaults: the real rover has no arms and no wheels to turn", drive.Suspension is null && drive.Rolling is null && !drive.Steering);
            // To the 21 cm stone 4.2 m west and 10 m south, which stops it or lifts its wheels with the switches on. As the app hands out the list.
            drive.Rocks = mesh.Rocks;
            drive.Enter(default);
            Steps(drive, Right, 28);
            var from = drive.Position;
            var refused = 0;
            for (var i = 0; i < 1500; i++)
            {
                drive.Tick(Ahead);
                if (drive.Blocked != RoverBlock.None) refused++;
            }

            var gone = Gone(drive, from);
            Check("defaults: it drives straight through where the 21 cm stone is, as it did", refused == 0 && MathF.Abs(gone - 12.5f) < .01f && drive.Arms is null && drive.Necks is null && drive.Rolls is null, $"{gone:F2} m, {refused} ticks refused");
        }

        foreach (var (name, value) in Switches.Zip(given)) Environment.SetEnvironmentVariable(name, value);
    }

    private static void OneByOne()
    {
        Func<bool>[] read = [() => SolidRocks.ForRover, () => SolidRocks.ForDrone, () => SolidRocks.ForWalker, () => RoverSuspension.Enabled, () => RoverSuspension.Rolls, () => RoverSuspension.Steers, () => SiteStones.Dunes];
        var alone = true;
        for (var i = 0; i < read.Length; i++)
        {
            Environment.SetEnvironmentVariable(Switches[i], "1");
            alone &= read.Index().All(r => r.Item() == (r.Index == i));
            alone &= SolidRocks.Enabled == i < 3;
            Environment.SetEnvironmentVariable(Switches[i], null);
        }

        Check("each switch turns on its own change and no other", alone);
        Environment.SetEnvironmentVariable(RobotSwitches.All, "1");
        var all = read.All(on => on());
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, "0");
        var kept = read.Index().All(r => r.Item() == (r.Index != 3));
        Environment.SetEnvironmentVariable(RoverSuspension.Variable, null);
        Environment.SetEnvironmentVariable(RobotSwitches.All, "0");
        Check("one switch turns on all of them, and 0 keeps one out", all && kept && !read.Any(on => on()));
        Environment.SetEnvironmentVariable(RobotSwitches.All, "yes");
        Check("anything but 1 is off", !read.Any(on => on()));
        Environment.SetEnvironmentVariable(RobotSwitches.All, null);
    }
}

using System.Numerics;
using PlanetaryExpeditions;

// Virtual scene modes only. The parked rover cannot be moved while the drone is active.
internal static class RoverLaunchCheck
{
    public static void Run()
    {
        static DroneFlight Flight() => new(Vector3.Zero, new(25, 0, 0), (_, _) => 0f);
        static void Need(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
            Console.WriteLine("PASS " + description);
        }
        static void Forward(DroneFlight flight)
        {
            for (var i = 0; i < 720; i++) flight.Update(1f / 120f, new(1, 0, 0, 0));
        }

        var legacy = Flight();
        var unchanged = Flight();
        unchanged.RoverPositionAtLaunch = () => new(25, 0, 0);
        Need(legacy.Launch() && unchanged.Launch(), "fixed and bound virtual rovers launch");
        Forward(legacy);
        Forward(unchanged);
        Need(legacy.Position == unchanged.Position && legacy.Mode == unchanged.Mode, "parked rover binding preserves scripted position");

        var parked = new Vector3(0, 0, -4);
        var changed = Flight();
        changed.RoverPositionAtLaunch = () => parked;
        Need(changed.Launch(), "launch after virtual rover relocation");
        Forward(changed);
        Need(changed.Position.Z > parked.Z && Vector2.Distance(new(changed.Position.X, changed.Position.Z), new(parked.X, parked.Z)) >= 1.9f &&
            legacy.Position.Z < parked.Z - 1.9f, "new virtual rover location blocks route; old fixed location does not");
        changed.Land();
        for (var i = 0; i < 2400 && changed.Active; i++) changed.Update(1f / 120f, default);
        Need(!changed.Active, "land before next rover relocation");

        parked = changed.Position;
        var before = changed.Position;
        Need(!changed.Launch() && !changed.Active && changed.Position == before, "refuse launch beside relocated rover");
        parked = new(float.NaN, 0, 0);
        Need(!changed.Launch() && !changed.Active && changed.Position == before, "refuse invalid rover location");
        parked = new(25, 0, 0);
        Need(changed.Launch(), "fresh takeoff resamples rover location");
        Forward(changed);
        Need(changed.Position.Z < -5.9f, "previous rover exclusion no longer blocks after relocation");
    }
}

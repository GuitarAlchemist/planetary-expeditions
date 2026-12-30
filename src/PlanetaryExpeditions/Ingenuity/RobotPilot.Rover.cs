using System.Numerics;

namespace PlanetaryExpeditions;

internal sealed partial class RobotPilot
{
    /// <summary>
    /// The parked rover, ready to be driven. The helicopter is where the flight has it, or where it is parked. Null if
    /// there is no rover, or if it stands where driving isn't allowed: the scene then goes on with the parked rover.
    /// </summary>
    public RoverDrive? CreateRoverDrive(Stage stage, DroneFlight? flight)
    {
        if (stage.Ground is not { } ground || !roverVisible) return null;
        // The wheel/footprint sample grid supports the coarse terrain, not millimetre holes in a stereo sector.
        // Until it has swept-volume sector contact, make that mode walking-only for the rover.
        if (stage.Contact is not null)
        {
            Console.WriteLine("ROVER driving unavailable: measured sector needs swept-volume contact.");
            return null;
        }
        Func<Vector3>? helicopter = flight is not null ? () => flight.Position : heliVisible ? () => parkedHeli.Position : null;
        try
        {
            return new RoverDrive(rover.Position, wheelContacts, ground, helicopter, Underside)
            {
                Suspension = RoverSuspension.Enabled ? Suspension : null,
                Rolling = RoverSuspension.Rolls ? Suspension : null,
                Steering = RoverSuspension.Enabled && RoverSuspension.Steers && Suspension is { CanSteer: true },
            };
        }
        catch (InvalidDataException e)
        {
            Console.WriteLine($"ROVER driving unavailable: {e.Message}");
            return null;
        }
    }

    /// <summary>Where the parked mesh has the middles of its wheels, and which way their axles point: to the left.</summary>
    internal (Vector3[] Middles, Vector3 Axle)? RoverAxles => Suspension is { } arms ? ([.. arms.Middles.Select(rover.Place)], Vector3.TransformNormal(Vector3.UnitX, rover.Basis)) : null;

    private RoverSuspension? _suspension;
    private bool _suspensionRead;

    internal RoverSuspension? Suspension
    {
        get
        {
            if (_suspensionRead) return _suspension;
            (_suspensionRead, _suspension) = (true, RoverSuspension.From([.. roverBody.Select(v => v.Position)], [.. wheels.Select(v => v.Position)]));
            Console.WriteLine(_suspension is null ? "ROVER suspension unknown in this model: rocks stop it."
                : $"ROVER suspension: rockers and bogies in {_suspension.Runs.Length} runs of triangles; wheels go over rocks up to {RoverSuspension.Highest * 100:F0} cm. Illustrative: no weight or grip.");
            return _suspension;
        }
    }

    private RobotUnderside? _roverUnderside;

    internal RobotUnderside Underside => _roverUnderside ??= RoverUnderside();

    // Part 0 is the body with its arms; parts 1 to 6 are the wheels in the order of wheelContacts.
    private RobotUnderside RoverUnderside()
    {
        List<Vector3>[] parts = [.. Enumerable.Range(0, 7).Select(_ => new List<Vector3>())];
        parts[0].AddRange(roverBody.Select(v => v.Position));
        for (var i = 0; i < wheels.Length; i += 3)
        {
            var middle = (wheels[i].Position + wheels[i + 1].Position + wheels[i + 2].Position) / 3;
            var axle = middle.Z < -.55f ? 0 : middle.Z > .5f ? 2 : 1;
            for (var k = 0; k < 3; k++) parts[1 + (middle.X < 0 ? 0 : 3) + axle].Add(wheels[i + k].Position);
        }

        return new([.. parts]);
    }
}

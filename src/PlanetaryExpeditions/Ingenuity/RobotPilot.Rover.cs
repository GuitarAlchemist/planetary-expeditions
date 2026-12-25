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
            return new RoverDrive(rover.Position, wheelContacts, ground, helicopter);
        }
        catch (InvalidDataException e)
        {
            Console.WriteLine($"ROVER driving unavailable: {e.Message}");
            return null;
        }
    }
}

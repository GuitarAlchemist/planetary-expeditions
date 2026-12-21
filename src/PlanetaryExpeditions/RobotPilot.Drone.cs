using System.Numerics;

namespace PlanetaryExpeditions;

internal sealed partial class RobotPilot
{
    public DroneFlight? CreateDrone(Stage stage) => stage.Ground is { } ground && heliVisible
        ? new DroneFlight(parkedHeli.Position,rover.Position,ground)
        : null;

    public Vertex[] DroneMesh(DroneFlight flight)
    {
        if (!heliVisible) return [];
        var pose = new Pose(flight.Position,Matrix4x4.CreateRotationY(MathF.PI-flight.Yaw));
        var spin = flight.RotorTime*5f;
        return [..heliBody.SelectMany(part => Place(part,pose,HelicopterScale)),
            ..Place(rotors[0],pose,HelicopterScale,spin),
            ..Place(rotors[1],pose,HelicopterScale,-spin)];
    }
}

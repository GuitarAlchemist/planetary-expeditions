using System.Numerics;

namespace PlanetaryExpeditions;

internal sealed partial class RobotPilot
{
    public DroneFlight? CreateDrone(Stage stage)
    {
        if(stage.Ground is not {} ground||!heliVisible)return null;
        // Conservative virtual collision envelope from the real local model vertices.
        // Max rover norm bounds any parked/driven attitude; rotor radius and underside are
        // measured from the visual aircraft's scaled origin, plus the existing clearance margin.
        var roverExtent=roverBody.Concat(wheels).Max(v=>v.Position.Length());
        var helicopter=heliBody.Concat(rotors).SelectMany(part=>part).Select(v=>v.Position*HelicopterScale).ToArray();
        var rotorRadius=helicopter.Max(p=>new Vector2(p.X,p.Z).Length());
        var underside=Math.Max(0,-helicopter.Min(p=>p.Y));
        const float margin=.28f;
        return new DroneFlight(parkedHeli.Position,rover.Position,ground,
            Math.Max(DroneFlight.MinimumRoverKeepOut,roverExtent+rotorRadius+margin),
            Math.Max(DroneFlight.MinimumRoverClearanceHeight,roverExtent+underside+margin));
    }
    // Geometry is scaled once and remains local to the craft. The renderer applies the live part pose.
    public Vertex[][] FlightLocalParts()
    {
        if (!heliVisible) return [];
        var local = new Pose(Vector3.Zero, Matrix4x4.Identity);
        return [heliBody.SelectMany(part => Place(part, local, HelicopterScale)).ToArray(),
            Place(rotors[0], local, HelicopterScale).ToArray(),
            Place(rotors[1], local, HelicopterScale).ToArray()];
    }
    public Vertex[] DroneMesh(DroneFlight flight)
    {
        if (!heliVisible) return [];
        var pose = new Pose(flight.Position,Matrix4x4.CreateRotationY(MathF.PI-flight.Yaw));
        var spin = FlightPresentation.LegacySpin(flight.RotorTime,FlightPresentation.NominalLegacyEnabled);
        return [..heliBody.SelectMany(part => Place(part,pose,HelicopterScale)),
            ..Place(rotors[0],pose,HelicopterScale,spin),
            ..Place(rotors[1],pose,HelicopterScale,-spin)];
    }
}

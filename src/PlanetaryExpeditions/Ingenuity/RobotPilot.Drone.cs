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
            Math.Max(DroneFlight.MinimumRoverClearanceHeight,roverExtent+underside+margin)) { Underside=HelicopterUnderside() };
    }
    // The body, the legs in their order, then the disc under both rotors: they turn, so a blade is anywhere in it.
    internal RobotUnderside HelicopterUnderside()
    {
        var blades=rotors.SelectMany(part=>part).Select(v=>v.Position*HelicopterScale).ToArray();
        var (radius,low)=(blades.Max(p=>new Vector2(p.X,p.Z).Length()),blades.Min(p=>p.Y));
        const int sides=48;
        Vector3 Rim(int i)=>new(radius*MathF.Cos(MathF.Tau*i/sides),low,radius*MathF.Sin(MathF.Tau*i/sides));
        return new([..heliBody.Select(part=>(IReadOnlyList<Vector3>)[..part.Select(v=>v.Position*HelicopterScale)]),
            [..Enumerable.Range(0,sides).SelectMany(i=>new[]{new Vector3(0,low,0),Rim(i),Rim(i+1)})]]);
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
        var spin = flight.RotorTime*5f;
        return [..heliBody.SelectMany(part => Place(part,pose,HelicopterScale)),
            ..Place(rotors[0],pose,HelicopterScale,spin),
            ..Place(rotors[1],pose,HelicopterScale,-spin)];
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Optional fixed illustrative viewpoints; not surveyed landing sites or ephemerides.</summary>
internal static class MoonDestinationPilot
{
    internal enum Destination { Phobos, Deimos }

    private const float MarsRadiusKm = 3389.5f;
    private const float DisplayDistance = 2000f;
    private static readonly Vector3 Eye = new(0, 1.7f, 0);

    internal static double AngularDiameterDegrees(Destination moon)
    {
        // Mean orbital semimajor axis; approximate observer as moon-center.
        double rangeKm = moon switch { Destination.Phobos => 9375, Destination.Deimos => 23457,
            _ => throw new ArgumentOutOfRangeException(nameof(moon)) };
        return 2 * Math.Asin(MarsRadiusKm / rangeKm) * 180 / Math.PI;
    }

    internal static Stage Create(Destination moon)
    {
        var (sin, cos) = MathF.SinCos(22 * MathF.PI / 180);
        var direction = new Vector3(0, sin, -cos);
        var image=MarsGlobeTexture.FromEnvironment();
        return new Stage($"Planetary Expeditions - {moon} viewpoint (illustrative)",
            Eye, Eye + direction, 3200, Vector3.Zero, 65, _ => Build(moon, direction,image),
            Ground: null, FieldOfView: MathF.PI / 3);
    }

    private static Vertex[] Build(Destination moon, Vector3 direction,MarsGlobeTexture? image)
    {
        var mesh = new List<Vertex>();
        float Height(float x, float z) => .32f * (MathF.Cos(x * .23f) * MathF.Cos(z * .28f) - 1)
            + .16f * MathF.Sin(x * .97f + z * .83f) - .009f * MathF.Abs(z);
        Vector3 Point(float x, float z) => new(x, Height(x,z), z);
        for (int z = -80; z < 12; z++)
        for (int x = -65; x < 65; x++)
        {
            var a = Point(x,z); var b = Point(x+1,z);
            var c = Point(x,z+1); var d = Point(x+1,z+1);
            float shade = .7f + .23f * MathF.Sin(x * 12.87f + z * 4.31f);
            var color = new Vector3(.23f,.20f,.19f) * shade;
            void Add(Vector3 p, Vector3 q, Vector3 r)
            {
                var n = Vector3.Normalize(Vector3.Cross(q-p,r-p));
                mesh.Add(new(p,n,color)); mesh.Add(new(q,n,color)); mesh.Add(new(r,n,color));
            }
            Add(a,c,b); Add(b,c,d);
        }
        var center = Eye + DisplayDistance * direction;
        var radius = DisplayDistance * MathF.Sin((float)(AngularDiameterDegrees(moon) * Math.PI / 360));
        int bands=image is null?40:140,sectors=image is null?80:280;
        Vertex Sample(int i,int j)
        {
            float lat = MathF.PI * (i/(float)bands - .5f), lon=2*MathF.PI*(j%sectors)/(float)sectors;
            var n = new Vector3(MathF.Cos(lat)*MathF.Cos(lon),MathF.Sin(lat),MathF.Cos(lat)*MathF.Sin(lon));
            var baseColor = new Vector3(.63f,.26f,.14f);
            float pattern = .82f + .12f*MathF.Sin(9*n.X+3*MathF.Sin(7*n.Z))*MathF.Sin(6*n.Y-4*n.Z);
            var color = Vector3.Lerp(baseColor*pattern, new Vector3(.8f,.70f,.60f), .55f*MathF.Pow(MathF.Abs(n.Y),16));
            return new(center+radius*n,n,image?.Sample(n) ?? color);
        }
        for(int i=0;i<bands;i++)
        for(int j=0;j<sectors;j++)
        {
            var a=Sample(i,j); var b=Sample(i,j+1); var c=Sample(i+1,j); var d=Sample(i+1,j+1);
            if(i>0){mesh.Add(a);mesh.Add(c);mesh.Add(b);}
            if(i<bands-1){mesh.Add(b);mesh.Add(c);mesh.Add(d);}
        }
        return mesh.ToArray();
    }
}

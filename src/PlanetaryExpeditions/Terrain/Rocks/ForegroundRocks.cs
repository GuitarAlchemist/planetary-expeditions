using System.Numerics;

namespace PlanetaryExpeditions;

// Artist-placed scale study inspired by landing-site photos, not mapped rocks or collision geometry.
internal static class ForegroundRocks
{
    private const string ExperimentVariable = "PLANETARY_FOREGROUND_ROCKS";
    private static readonly bool Enabled = Environment.GetEnvironmentVariable(ExperimentVariable) == "1";
    private const int Sides = 7;
    private const float BurialMeters = 0.08f;
    private const float LipFraction = 0.24f;
    private static readonly Vector2 CameraEyeEn = new(4.990911f, -5.155246f);
    private static readonly Vector2 ForwardEn = Vector2.Normalize(new(-0.7453494f, -0.6664091f));
    private static readonly Vector2 RightEn = new(ForwardEn.Y, -ForwardEn.X);
    private static readonly Vector3 PaleStone = new(0.35f, 0.24f, 0.17f);
    private static readonly Vector3 DarkStone = new(0.16f, 0.116f, 0.09f);

    private readonly record struct Placement(float Ahead, float Across, float Width, float Depth, float Height, bool Slab);
    private static readonly Placement[] Patch =
    [
        new(7.2f,-1.25f,0.78f,0.43f,0.085f,true), new(7.7f,-0.6f,0.45f,0.33f,0.06f,true),
        new(7.9f,1.6f,0.29f,0.24f,0.22f,false), new(8.8f,0.92f,0.23f,0.20f,0.14f,false),
        new(9.1f,2.6f,0.65f,0.43f,0.10f,true), new(9.7f,-2.45f,0.58f,0.51f,0.075f,true),
        new(10.7f,-1.85f,0.38f,0.28f,0.29f,false), new(10.8f,-3.4f,0.19f,0.17f,0.10f,false),
        new(11.2f,0.24f,0.23f,0.19f,0.16f,false), new(12.3f,2.35f,0.74f,0.51f,0.12f,true),
        new(12.8f,1.35f,0.43f,0.29f,0.24f,false), new(14.0f,-4.6f,0.49f,0.39f,0.08f,true),
        new(14.8f,4.1f,0.33f,0.24f,0.17f,false), new(15.6f,-2.8f,0.44f,0.29f,0.22f,false),
        new(16.0f,0.77f,0.57f,0.39f,0.08f,true), new(16.6f,0.33f,0.42f,0.30f,0.058f,true),
        new(18.3f,6.4f,0.41f,0.27f,0.19f,false), new(19.5f,-5.7f,0.69f,0.43f,0.12f,true),
        new(21.4f,-1.04f,0.41f,0.31f,0.24f,false), new(22.5f,3.8f,0.72f,0.39f,0.10f,true),
        new(24.2f,-8.4f,0.32f,0.29f,0.20f,false), new(26.8f,6.1f,0.44f,0.30f,0.22f,false),
    ];

    public static void AddTo(List<Vertex> mesh, Func<float,float,float?> ground)
    {
        if (!Enabled) return;
        var patch = Environment.GetEnvironmentVariable("PLANETARY_ROCK_PATCH");
        if (patch is "clustered" or "sol4")
        {
            ClusteredRocks.AddTo(mesh, ground, sol4: patch == "sol4");
            return;
        }
        var random = new Random(704);
        var before = mesh.Count;
        var count = 0;
        foreach (var rock in Patch)
        {
            var at = CameraEyeEn + rock.Ahead * ForwardEn + rock.Across * RightEn;
            if (AddRock(mesh, at, rock, ground, random)) count++;
        }
        Console.WriteLine($"ROCK PATCH: {count} objects, {(mesh.Count - before) / 3} triangles");
    }

    private static bool AddRock(List<Vertex> mesh, Vector2 at, Placement rock, Func<float,float,float?> ground, Random rng)
    {
        if (ground(at.X,at.Y) is not { } centerUp) return false;
        var baseRing = new Vector3[Sides];
        var topRing = new Vector3[Sides];
        var yaw = rng.NextSingle() * MathF.Tau;
        var shape = rock.Slab ? 0.85f : 0.66f;
        var stone = (rock.Slab ? PaleStone : DarkStone) * (0.84f + 0.26f * rng.NextSingle());
        for (var i=0;i<Sides;i++)
        {
            var theta=(i + 0.25f * rng.NextSingle()) * MathF.Tau / Sides;
            var radius=0.83f + 0.17f * rng.NextSingle();
            var local=new Vector2(MathF.Cos(theta)*rock.Width,MathF.Sin(theta)*rock.Depth)*(0.5f * radius);
            var point=at+Vector2.Transform(local, Matrix3x2.CreateRotation(yaw));
            if (ground(point.X,point.Y) is not { } up) return false;
            baseRing[i]=Geometry.World(point.X,point.Y,up - BurialMeters);
            var shoulder=Vector2.Lerp(at,point,shape);
            if (ground(shoulder.X,shoulder.Y) is not { } topUp) return false;
            topRing[i]=Geometry.World(shoulder.X,shoulder.Y,topUp + rock.Height*(LipFraction+0.45f*rng.NextSingle()));
        }
        var peak=Geometry.World(at.X,at.Y,centerUp+rock.Height);
        for (var i=0;i<Sides;i++)
        {
            var j=(i+1)%Sides;
            var color=stone*(0.88f+0.22f*rng.NextSingle());
            Face(baseRing[i],baseRing[j],topRing[j], color);
            Face(baseRing[i],topRing[j],topRing[i], color);
            Face(topRing[i],topRing[j],peak, color*1.08f);
        }
        return true;

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 color)
        {
            // Winding faces away from the center; every rock face is lit and casts a shadow.
            var normal=Vector3.Normalize(Vector3.Cross(b-a,c-a));
            if(Vector3.Dot(normal,(a+b+c)/3 - Geometry.World(at.X,at.Y,centerUp)) < 0) normal=-normal;
            mesh.Add(new(a,normal,color));mesh.Add(new(b,normal,color));mesh.Add(new(c,normal,color));
        }
    }
}
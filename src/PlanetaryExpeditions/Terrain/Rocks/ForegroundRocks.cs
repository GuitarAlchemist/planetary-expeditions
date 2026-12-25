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

    public static void AddTo(List<Vertex> mesh, Func<float,float,float?> ground, (List<Vertex> Mesh,List<LodStone> Stones)? finer = null)
    {
        if (!Enabled) return;
        var patch = Environment.GetEnvironmentVariable("PLANETARY_ROCK_PATCH");
        if (patch is "clustered" or "sol4")
        {
            var cap = patch == "sol4" ? Environment.GetEnvironmentVariable("PLANETARY_ROCK_CAP_STYLE") switch
            {
                "fan" => ClusteredRocks.CapStyle.MatchedFan,
                "nonradial" => ClusteredRocks.CapStyle.NonRadial,
                _ => ClusteredRocks.CapStyle.Legacy
            } : ClusteredRocks.CapStyle.Legacy;
            var ids = Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") == "ids";
            var ranges = ids || (CloseRockDetail.Enabled && finer is not null)
                ? new List<ClusteredRocks.RockPieceRange>() : null;
            ClusteredRocks.AddTo(mesh, ground, sol4: patch == "sol4", pieceRanges: ranges,
                fracturedFaces: patch == "sol4" && Environment.GetEnvironmentVariable("PLANETARY_FRACTURED_FACES") == "1", capStyle: cap,
                weatheredSides: patch == "sol4" && Environment.GetEnvironmentVariable("PLANETARY_WEATHERED_SIDES") == "1",
                naturalFlanks: patch == "sol4" && Environment.GetEnvironmentVariable("PLANETARY_NATURAL_ROCK_FLANKS") == "1",
                cobbleFacets: patch == "sol4" && Environment.GetEnvironmentVariable("PLANETARY_NATURAL_COBBLE_FACETS") == "1");
            if (ranges is not null && finer is { } fine && CloseRockDetail.Enabled) CloseRockDetail.Add(mesh,ranges,ground,fine);
            if (ranges is not null && ids)
            {
                RockPieceIdMask.Apply(mesh,ranges);
                if (Environment.GetEnvironmentVariable("PLANETARY_ROCK_ID_EXPORT") is { Length: >0 } path)
                    RockPieceIdMask.Export(path,mesh,ranges);
                Console.WriteLine($"ROCK PIECE IDS: {ranges.Count} stable fixed pieces");
            }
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

    /// <summary>Unmapped ridge scale study, using the same geometry as the landing-site stones.
    /// Keep a clear forward walking corridor and reject any stone without native support.</summary>
    internal static int AddRidgeStudy(List<Vertex> mesh, Func<float,float,float?> ground,
        Vector2 origin, Vector2 forward, int seed)
    {
        var rng = new Random(seed);
        var right = new Vector2(forward.Y, -forward.X);
        var placed = new List<(Vector2 Center, float Radius)>();
        for (var i = 0; i < 140; i++)
        {
            var ahead = 3f + 27f * rng.NextSingle();
            var across = (rng.NextSingle() - 0.5f) * ahead;
            var width = 0.14f + 0.76f * rng.NextSingle() * rng.NextSingle();
            var depth = width * (0.55f + 0.45f * rng.NextSingle());
            var slab = rng.NextSingle() < 0.35f;
            var height = width * (slab ? 0.17f : 0.5f) * (0.6f + 0.75f * rng.NextSingle());
            var radius = width / 2;
            if (MathF.Abs(across) < 1 + radius) continue;
            var at = origin + ahead * forward + across * right;
            if (placed.Any(p => Vector2.Distance(at, p.Center) < radius + p.Radius + 0.15f)) continue;

            if (AddRock(mesh, at, new Placement(ahead, across, width, depth, height, slab), ground, rng))
                placed.Add((at, radius));
        }
        return placed.Count;
    }

    internal static bool AddPocketRock(List<Vertex> mesh,Vector2 at,float width,float depth,float height,bool slab,Func<float,float,float?> ground,Random rng) =>
        AddRock(mesh,at,new Placement(0,0,width,depth,height,slab),ground,rng,flatTop:true);

    private static bool AddRock(List<Vertex> mesh, Vector2 at, Placement rock, Func<float,float,float?> ground, Random rng,bool flatTop=false)
    {
        if (ground(at.X,at.Y) is not { } centerUp) return false;
        var baseRing = new Vector3[Sides];
        var topRing = new Vector3[Sides];
        var yaw = rng.NextSingle() * MathF.Tau;
        var shape = flatTop ? (rock.Slab ? .90f : .78f) : rock.Slab ? 0.85f : 0.66f;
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
            topRing[i]=Geometry.World(shoulder.X,shoulder.Y,topUp + rock.Height*(flatTop ? .83f+.10f*rng.NextSingle() : LipFraction+0.45f*rng.NextSingle()));
        }
        var peak=Geometry.World(at.X,at.Y,centerUp+rock.Height*(flatTop ? .93f : 1f));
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
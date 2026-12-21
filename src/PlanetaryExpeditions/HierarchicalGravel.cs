using System.Numerics;

namespace PlanetaryExpeditions;

// Tile -> patches -> pockets -> existing stone meshes. Layout seeds are independent of shape seeds.
internal static class HierarchicalGravel
{
    internal readonly record struct Chip(Vector2 Point, float Radius, int First, int Count);
    private readonly record struct Patch(Vector2 Center, Vector2 Span);
    private readonly record struct Pocket(Vector2 Center, Vector2 Span);
    private const int LocalTileEast = 0;
    private const int LocalTileNorth = 0;
    private const int PocketsPerPatch = 3;
    private const int AttemptsPerStone = 192;
    private static readonly Patch[] Patches =
    [
        new(new(8.0f,-1.45f),new(1.45f,1.3f)),
        new(new(10.1f,2.13f),new(1.85f,1.35f)),
        new(new(13.2f,-2.68f),new(2.1f,1.60f)),
        new(new(16.3f,0.95f),new(2.55f,1.75f)),
        new(new(21.7f,-3.20f),new(3.25f,2.15f)),
        new(new(24.0f,3.92f),new(3.50f,2.35f)),
    ];

    public static void Place(List<Vertex> output, List<Vertex> original, List<Chip> chips,
        (Vector2 Point,float Radius)[] fixedObstacles, Vector2 eye, Vector2 forward, Vector2 across,
        Func<float,float,float?> height, int worldSeed)
    {
        var tileSeed = ChildSeed(ChildSeed(worldSeed, LocalTileEast), LocalTileNorth);
        var pockets = new List<Pocket>();
        for(int i=0;i<Patches.Length;i++)
        {
            var patch=Patches[i];
            var patchSeed=ChildSeed(tileSeed,i);
            for(int j=0;j<PocketsPerPatch;j++)
            {
                var stochastic=new Random(ChildSeed(patchSeed,j));
                var pulse=SampleDisk(stochastic)*0.82f;
                var center=patch.Center+pulse*patch.Span;
                var scale=.29f+.14f*stochastic.NextSingle();
                pockets.Add(new(center,patch.Span*scale));
            }
        }

        var occupied = fixedObstacles.ToList();
        var translations = new List<(Vector2 Before,Vector2 After)>(chips.Count);
        for(int i=0;i<chips.Count;i++)
        {
            var chip=chips[i];
            var pocketId = i % pockets.Count;
            var pocket = pockets[pocketId];
            var random = new Random(ChildSeed(ChildSeed(tileSeed,pocketId),i/pockets.Count));
            bool placed=false;
            for(int attempt=0;attempt<AttemptsPerStone;attempt++)
            {
                // Preserve the pocket assignment. Expand locally when a rock excludes its center.
                const int AttemptsPerRadius = 48;
                const float RadiusStep = .42f;
                var radiusScale = 1f + (attempt / AttemptsPerRadius) * RadiusStep;
                var point=pocket.Center+SampleDisk(random)*pocket.Span*radiusScale;
                if(occupied.Any(p=>Vector2.DistanceSquared(p.Point,point)<Square(p.Radius+chip.Radius))) continue;
                var offset=forward*(point.X-chip.Point.X)+across*(point.Y-chip.Point.Y);
                var oldGround=height((eye+forward*chip.Point.X+across*chip.Point.Y).X,
                                     (eye+forward*chip.Point.X+across*chip.Point.Y).Y);
                var newCenter=eye+forward*point.X+across*point.Y;
                var newGround=height(newCenter.X,newCenter.Y);
                if(oldGround is not {} before || newGround is not {} after) continue;
                var shift = Geometry.World(offset.X,offset.Y,after-before);
                for(int j=chip.First;j<chip.First+chip.Count;j++)
                {
                    var vertex=original[j];
                    output.Add(vertex with { Position=vertex.Position+shift });
                }
                occupied.Add((point,chip.Radius));
                translations.Add((chip.Point,point));
                placed=true;
                break;
            }
            if(!placed) throw new InvalidDataException($"Gravel pocket {pocketId} is too crowded for chip {i}.");
        }
        Console.WriteLine($"GRAVEL HIERARCHY: {Patches.Length} patches/{pockets.Count} pockets/{chips.Count} existing chips; tile seed {tileSeed}");
        var trace=Environment.GetEnvironmentVariable("PLANETARY_GRAVEL_LAYOUT_TRACE");
        if(!string.IsNullOrEmpty(trace))
        {
            var rows=translations.Select(t=>FormattableString.Invariant($"{t.Before.X:R},{t.Before.Y:R},{t.After.X:R},{t.After.Y:R}"));
            File.WriteAllLines(trace,new[]{"before_distance,before_side,after_distance,after_side"}.Concat(rows));
        }
    }

    private static Vector2 SampleDisk(Random r)
    {
        var angle=MathF.Tau*r.NextSingle();
        var radius=MathF.Sqrt(r.NextSingle());
        return new Vector2(MathF.Cos(angle),MathF.Sin(angle))*radius;
    }

    private static float Square(float value)=>value*value;
    private static int ChildSeed(int parent,int child)=>unchecked(parent*16777619+child*104729+8191);
}
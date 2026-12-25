using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Where a block was drawn, its width in metres, and its corners in the mesh.</summary>
internal readonly record struct MoonBlock(float East, float North, float Width, int First, int Count);

/// <summary>
/// Made-up blocks partly sunk in a moon's ground. They are drawn and cast shadows, but do not carry or stop the walker:
/// none rises higher than <see cref="Highest"/>, well under the eye.
/// </summary>
internal static class MoonBlocks
{
    /// <summary>No block lies farther than this from the start, in metres.</summary>
    public const float Farthest = 60;

    /// <summary>No block stands higher over the ground than this, in metres.</summary>
    public const float Highest = 1.2f;

    private const float Lowest = .05f; // less than this above the ground is not worth drawing
    private const float Clear = 3;     // metres around the start
    private static readonly Vector3 Stone = new(.25f, .22f, .21f); // assumed

    private readonly record struct Face(Vector3 Normal, List<Vector3> Corners);

    public static List<MoonBlock> AddTo(List<Vertex> mesh, MoonRegolith regolith, Func<float, float, float?> ground, Random random)
    {
        var style = regolith.Style;
        var sources = regolith.Craters.Where(c => c.Radius > 2).ToArray();
        var blocks = new List<MoonBlock>();
        for (var tries = style.Blocks * 4; tries > 0 && blocks.Count < style.Blocks; tries--)
        {
            var width = MoonRegolith.PowerLaw(random, style.SmallestBlock, style.LargestBlock);
            var (angle, part) = (random.NextSingle() * MathF.Tau, random.NextSingle());
            var at = MathF.Pow(part, .7f) * Farthest * Direction(angle);
            if (sources.Length > 0 && random.NextSingle() < .4f)
            {
                // Thrown out of a crater: on its rim or a little beyond.
                var crater = sources[random.Next(sources.Length)];
                at = new Vector2(crater.East, crater.North) + (crater.Outline(angle) * (1 + (.7f * part * part)) * Direction(angle));
            }
            if (at.Length() < Clear + width || at.Length() > Farthest - width) continue;
            if (blocks.Any(b => Vector2.Distance(new(b.East, b.North), at) < .6f * (b.Width + width))) continue;
            var first = mesh.Count;
            if (Add(mesh, at, width, style, ground, random,regolith.SurfaceStyle)) blocks.Add(new(at.X, at.Y, width, first, mesh.Count - first));
        }
        if(regolith.SurfaceStyle)
        {
            // Smaller fragments are limited to a 12 m near-field, where their screen diameter is resolvable.
            var count=ReferenceEquals(style,RegolithStyle.Deimos)?160:450;
            for(var tries=count*4;tries>0&&count>0;tries--)
            {
                var width=MoonRegolith.PowerLaw(random,.045f,.14f);
                var at=12*MathF.Sqrt(random.NextSingle())*Direction(random.NextSingle()*MathF.Tau);
                if(at.Length()<1.1f||blocks.Any(b=>Vector2.Distance(new(b.East,b.North),at)<.55f*(b.Width+width)))continue;
                var first=mesh.Count;
                if(Add(mesh,at,width,style,ground,random,true,small:true)){blocks.Add(new(at.X,at.Y,width,first,mesh.Count-first));count--;}
            }
        }
        return blocks;
    }

    private static bool Add(List<Vertex> mesh, Vector2 at, float width, RegolithStyle style, Func<float, float, float?> ground, Random random,bool surfaceStyle=false,bool small=false)
    {
        var half = new Vector3(width, width * (.6f + (.35f * random.NextSingle())), width * (.45f + (.35f * random.NextSingle()))) / 2;
        if(surfaceStyle) half *= new Vector3(.80f+.4f*random.NextSingle(),.7f+.3f*random.NextSingle(),.75f+.25f*random.NextSingle());
        var faces = Broken(half, style.BlockCuts, random,surfaceStyle);
        var burial = 2 * half.Z * float.Lerp(style.LeastBurial, style.MostBurial, random.NextSingle());

        // It leans with the ground, a little askew.
        if (ground(at.X - half.X, at.Y) is not { } west || ground(at.X + half.X, at.Y) is not { } east
            || ground(at.X, at.Y - half.X) is not { } south || ground(at.X, at.Y + half.X) is not { } north
            || ground(at.X, at.Y) is not { } middle) return false;
        float Askew() => .3f * (random.NextSingle() - .5f);
        var up = Vector3.Normalize(new Vector3((west - east) / width + Askew(), (south - north) / width + Askew(), 1));
        var heading = Direction(random.NextSingle() * MathF.Tau);
        var ahead = Vector3.Normalize(Vector3.Cross(up, new(heading, 0)));
        var side = Vector3.Cross(ahead, up);
        Vector3 Turned(Vector3 v) => (v.X * side) + (v.Y * ahead) + (v.Z * up);

        // Sunk until its whole base, corners, edges and middle, is under the ground.
        var foot = faces[0].Corners;
        var height = float.PositiveInfinity;
        for (var i = 0; i < foot.Count; i++)
        {
            var (corner, next) = (foot[i], foot[(i + 1) % foot.Count]);
            foreach (var point in (ReadOnlySpan<Vector3>)[corner, (corner + next) / 2, new(corner.X / 2, corner.Y / 2, corner.Z), new(0, 0, corner.Z)])
            {
                var p = Turned(point);
                if (ground(at.X + p.X, at.Y + p.Y) is not { } under) return false;
                height = MathF.Min(height, under - p.Z - burial);
            }
        }
        var top = height + faces.SelectMany(f => f.Corners).Max(c => Turned(c).Z) - middle;
        if (top < (small?.008f:Lowest) || top > Highest) return false;

        var tone = (surfaceStyle ? MoonSurfaceStyle.Palette(ReferenceEquals(style,RegolithStyle.Deimos))*1.14f : Stone) * (.85f + (.3f * random.NextSingle()));
        foreach (var (normal, corners) in faces)
        {
            var color = tone * (.96f + (.08f * random.NextSingle()));
            var turned = Turned(normal);
            var facing = Geometry.World(turned.X, turned.Y, turned.Z);
            for (var i = 2; i < corners.Count; i++) { Put(corners[0]); Put(corners[i - 1]); Put(corners[i]); }
            void Put(Vector3 corner)
            {
                var p = Turned(corner);
                mesh.Add(new(Geometry.World(at.X + p.X, at.Y + p.Y, height + p.Z), facing, color));
            }
        }
        return true;
    }

    /// <summary>A box with pieces broken off along flat faces: closed, convex, every face turned outwards. The first face is its base.</summary>
    private static List<Face> Broken(Vector3 half, int cuts, Random random,bool surfaceStyle=false)
    {
        var faces = new List<Face>();
        foreach (var (n, u, v) in (ReadOnlySpan<(Vector3, Vector3, Vector3)>)[
            (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX), (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
            (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ), (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
            (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX), (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ)])
            faces.Add(new(n, [half * (n - u - v), half * (n + u - v), half * (n + u + v), half * (n - u + v)]));

        for (var cut = 0; cut < cuts; cut++)
        {
            // Never from below, and never as deep as the round stone that fits inside the box.
            var rise = .85f * random.NextSingle();
            var normal = new Vector3(MathF.Sqrt(1 - (rise * rise)) * Direction((cut + random.NextSingle()) * MathF.Tau * .382f), rise);
            Cut(faces, normal, (half * normal).Length() * (surfaceStyle ? .78f+.17f*random.NextSingle() : 1 + (.15f * random.NextSingle())));
        }
        return faces;
    }

    /// <summary>Takes away what lies beyond a plane and closes the opening.</summary>
    private static void Cut(List<Face> faces, Vector3 normal, float distance)
    {
        var opening = new List<Vector3>();
        for (var f = faces.Count - 1; f >= 0; f--)
        {
            var (corners, kept) = (faces[f].Corners, new List<Vector3>());
            for (var i = 0; i < corners.Count; i++)
            {
                var (p, q) = (corners[i], corners[(i + 1) % corners.Count]);
                var (d, e) = (Vector3.Dot(normal, p) - distance, Vector3.Dot(normal, q) - distance);
                if (d <= 0) kept.Add(p);
                if (d <= 0 == e <= 0) continue;
                // Always from the inner corner, so the two faces of an edge get the very same point.
                var crossing = d <= 0 ? Vector3.Lerp(p, q, d / (d - e)) : Vector3.Lerp(q, p, e / (e - d));
                kept.Add(crossing);
                if (!opening.Contains(crossing)) opening.Add(crossing);
            }
            if (kept.Count >= 3) faces[f] = faces[f] with { Corners = kept };
            else faces.RemoveAt(f);
        }
        if (opening.Count < 3) return;
        var middle = opening.Aggregate(Vector3.Zero, (sum, p) => sum + p) / opening.Count;
        var right = Vector3.Normalize(opening[0] - middle);
        var ahead = Vector3.Cross(normal, right);
        faces.Add(new(normal, [.. opening.OrderBy(p => MathF.Atan2(Vector3.Dot(p - middle, ahead), Vector3.Dot(p - middle, right)))]));
    }

    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
}

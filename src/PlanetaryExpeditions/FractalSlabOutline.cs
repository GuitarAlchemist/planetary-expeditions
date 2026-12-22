using System.Numerics;

namespace PlanetaryExpeditions;

// Bounded variant of midpoint displacement: used for synthetic stones, never for Jezero elevation.
internal static class FractalSlabOutline
{
    private const int Levels = 3;
    private const float InitialAmplitude = .30f;
    private const float RoughnessDecay = .62f;
    private const float MinimumEdge = .025f;

    public static int PieceSeed(int baseSeed, int slabIndex, int part) =>
        unchecked(baseSeed + 104729 * (1 + slabIndex) + 8191 * part);

    public static Vector2[] Build(Vector2[] outline, int seed, int levels = Levels, float amplitude = InitialAmplitude, float minimumEdge = MinimumEdge)
    {
        var random = new Random(seed);
        var center = Vector2.Zero;
        foreach (var point in outline) center += point;
        center /= outline.Length;
        var contour = outline;
        for (int level = 0; level < levels; level++)
        {
            var next = new List<Vector2>(contour.Length * 2);
            for (int i = 0; i < contour.Length; i++)
            {
                var a = contour[i];
                var b = contour[(i + 1) % contour.Length];
                next.Add(a);
                var edge = b - a;
                var length = edge.Length();
                if (length < minimumEdge) continue;
                var midpoint = Vector2.Lerp(a,b,.36f+.28f*random.NextSingle());
                const float MaximumRadialFraction = .22f;
                var towardCenter = center - midpoint;
                var radius = towardCenter.Length();
                // Move radially inward, preserving angular order about the fan center.
                // Displacement shrinks with segment length and octave.
                var depth = length * amplitude * (.24f + .76f * random.NextSingle());
                var radialFraction = radius > 0 ? MathF.Min(MaximumRadialFraction,depth/radius) : 0;
                var notch = midpoint + radialFraction * towardCenter;
                next.Add(notch);
            }
            var candidate = next.ToArray();
            // Reject folds or crossed segments instead of feeding a broken fan to the mesher.
            if (FanIsUsable(candidate)) contour=candidate;
            amplitude *= RoughnessDecay;
        }
        return contour;
    }

    public static float CapHeightFraction(Vector2 p) =>
        .90f + .052f*MathF.Sin(8f*p.X+6f*p.Y) + .025f*MathF.Sin(19f*p.X-9f*p.Y)
             + .010f*MathF.Sin(43f*p.X+29f*p.Y);

    private static bool FanIsUsable(Vector2[] polygon)
    {
        var center=Vector2.Zero;
        foreach(var p in polygon) center+=p;
        center/=polygon.Length;
        float orientation=0;
        for(int i=0;i<polygon.Length;i++)
        {
            var a=polygon[i]-center;
            var b=polygon[(i+1)%polygon.Length]-center;
            var cross=a.X*b.Y-a.Y*b.X;
            if(MathF.Abs(cross)<1e-7f) return false;
            if(i==0) orientation=MathF.Sign(cross);
            else if(cross*orientation<0) return false;
        }
        return true;
    }
}
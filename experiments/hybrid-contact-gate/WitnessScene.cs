using System.Numerics;
using System.Runtime.InteropServices;

namespace HybridContact;

// Same layout as Ray and Result in contact-witness.comp (std430).
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct WitnessRay(Vector4 OriginTmin, Vector4 DirectionTmax, float Raster, uint CullMask, uint Pad0 = 0, uint Pad1 = 0);

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct WitnessResult(uint Hit, float T, float Visibility, uint Index);

/// <param name="Hit">What the bounded query must find.</param>
/// <param name="SunBlocked">What an unbounded ray finds in this one-box scene. The bounded query alone cannot say it.</param>
internal sealed record WitnessCase(string Name, WitnessRay Ray, bool Hit, bool SunBlocked);

/// <summary>One box on flat ground, a few receivers, and answers written by hand and checked by two CPU methods.</summary>
internal static class WitnessScene
{
    internal const uint CasterMask = 1, OtherMask = 2;
    internal const float DistanceTolerance = 1e-3f;
    internal static readonly Vector3 BoxMin = new(0, 0, -1), BoxMax = new(1, 1, 1);

    // The Sun is towards +x. Raster values are assumed inputs: no shadow map is drawn here.
    internal static readonly WitnessCase[] Cases =
    [
        new("contact, 0.5 m from box, Sun 30 deg, 4 m query", Ray(-0.5f, 0, 30, 4, 0.8f), Hit: true, SunBlocked: true),
        new("beside the box, Sun 30 deg, 4 m query", Ray(-0.5f, 3, 30, 4, 0.8f), Hit: false, SunBlocked: false),
        new("8 m from box, Sun 5 deg, 4 m query: clipped, NOT proof of Sun", Ray(-8, 0, 5, 4, 0.25f), Hit: false, SunBlocked: true),
        new("8 m from box, Sun 5 deg, 12 m query: the blocker the clip missed", Ray(-8, 0, 5, 12, 0.8f), Hit: true, SunBlocked: true),
        new("8 m from box, Sun 30 deg, 12 m query", Ray(-8, 0, 30, 12, 0.8f), Hit: false, SunBlocked: false),
        new("control: contact ray that masks the caster out", Ray(-0.5f, 0, 30, 4, 0.8f, OtherMask), Hit: false, SunBlocked: true),
    ];

    private static WitnessRay Ray(float x, float z, float sunDegrees, float tmax, float raster, uint mask = CasterMask)
    {
        var (sin, cos) = MathF.SinCos(sunDegrees * MathF.PI / 180);
        return new(new(x, 0, z, 0.001f), new(cos, sin, 0, tmax), raster, mask);
    }

    /// <summary>The box as 12 triangles: exactly the vertices the GPU builds from.</summary>
    internal static Vector3[] Triangles()
    {
        var corners = new Vector3[8];
        for (var i = 0; i < 8; i++)
            corners[i] = new((i & 1) == 0 ? BoxMin.X : BoxMax.X, (i & 2) == 0 ? BoxMin.Y : BoxMax.Y, (i & 4) == 0 ? BoxMin.Z : BoxMax.Z);
        int[] indices = [0,4,6, 0,6,2, 1,3,7, 1,7,5, 0,1,5, 0,5,4, 2,6,7, 2,7,3, 0,2,3, 0,3,1, 4,5,7, 4,7,6];
        return indices.Select(i => corners[i]).ToArray();
    }

    /// <summary>Closest triangle hit (Moller-Trumbore, both faces), or null.</summary>
    internal static float? TraceTriangles(ReadOnlySpan<Vector3> vertices, WitnessRay ray, float tmax)
    {
        if ((ray.CullMask & CasterMask) == 0) return null;
        var (origin, direction) = (Xyz(ray.OriginTmin), Xyz(ray.DirectionTmax));
        float? best = null;
        for (var i = 0; i < vertices.Length; i += 3)
        {
            var (a, b) = (vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]);
            var p = Vector3.Cross(direction, b);
            var det = Vector3.Dot(a, p);
            if (MathF.Abs(det) < 1e-9f) continue;
            var s = origin - vertices[i];
            var u = Vector3.Dot(s, p) / det;
            var q = Vector3.Cross(s, a);
            var v = Vector3.Dot(direction, q) / det;
            var t = Vector3.Dot(b, q) / det;
            if (u >= 0 && v >= 0 && u + v <= 1 && t > ray.OriginTmin.W && t < tmax && (best is null || t < best)) best = t;
        }
        return best;
    }

    /// <summary>The same question to the box's slabs, sharing no code with the triangles. Origins are outside the box.</summary>
    internal static float? TraceSlabs(WitnessRay ray, float tmax)
    {
        if ((ray.CullMask & CasterMask) == 0) return null;
        double near = ray.OriginTmin.W, far = tmax;
        for (var axis = 0; axis < 3; axis++)
        {
            double o = ray.OriginTmin[axis], d = ray.DirectionTmax[axis], lo = BoxMin[axis], hi = BoxMax[axis];
            if (d == 0)
            {
                if (o < lo || o > hi) return null;
                continue;
            }
            near = Math.Max(near, Math.Min((lo - o) / d, (hi - o) / d));
            far = Math.Min(far, Math.Max((lo - o) / d, (hi - o) / d));
        }
        return near < far ? (float)near : null;
    }

    /// <summary>What a correct shader writes, computed on the CPU.</summary>
    internal static WitnessResult[] Expected()
    {
        var vertices = Triangles();
        return Cases.Select((c, i) => TraceTriangles(vertices, c.Ray, c.Ray.DirectionTmax.W) is { } t
            ? new WitnessResult(1, t, 0, (uint)i)
            : new WitnessResult(0, -1, c.Ray.Raster, (uint)i)).ToArray();
    }

    /// <summary>Every way the results differ from what was expected. Empty means they all agree.</summary>
    internal static List<string> Differences(ReadOnlySpan<WitnessResult> actual)
    {
        var expected = Expected();
        var wrong = new List<string>();
        if (actual.Length != expected.Length) return [$"{actual.Length} results for {expected.Length} rays"];
        for (var i = 0; i < expected.Length; i++)
        {
            var (e, a) = (expected[i], actual[i]);
            // Written so that NaN fails.
            if (a.Index != e.Index || a.Hit != e.Hit || !(MathF.Abs(a.T - e.T) <= DistanceTolerance) || a.Visibility != e.Visibility)
                wrong.Add($"{Cases[i].Name}: expected {e}, got {a}");
        }
        return wrong;
    }

    private static Vector3 Xyz(Vector4 v) => new(v.X, v.Y, v.Z);
}

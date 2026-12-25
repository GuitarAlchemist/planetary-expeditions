using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Why the images of earlier frames must not be reused.</summary>
[Flags]
internal enum HistoryReset { None = 0, FirstFrame = 1, Size = 2, Scene = 4, Parts = 8, Cut = 16 }

/// <summary>What one frame shows, before any jitter.</summary>
/// <param name="Near">World to clip for the main pass, y down, as Program.ViewProjection makes it.</param>
/// <param name="Distant">The same view with the distant terrain's near and far planes.</param>
/// <param name="Scene">Changes when the ground does: another moon, a new mesh, a joined tile.</param>
/// <param name="Parts">Position and angle of each moving part, as FlightPresentation.Part gives them. Empty when none moves.</param>
/// <param name="Cut">The camera jumped rather than moved. Only the caller knows.</param>
internal sealed record TemporalView(Matrix4x4 Near, Matrix4x4 Distant, int Width, int Height, int Scene, Vector4[] Parts, bool Cut = false);

/// <summary>
/// What a temporal upscaler needs to know about one frame. Raster matrices carry the jitter and are for gl_Position only.
/// Motion comes from the two matrices without it. After a reset the previous state equals the current one.
/// </summary>
/// <param name="Jitter">Pixels added to every rasterized position: x right, y down, each within half a pixel.</param>
internal sealed record TemporalFrame(
    long Index, TemporalView View, Matrix4x4 RasterNear, Matrix4x4 RasterDistant, Matrix4x4 Previous, Vector4[] PreviousParts,
    Vector2 Jitter, HistoryReset Reset)
{
    /// <summary>
    /// Pixels from where a surface point is now to where it was: previous minus current, x right, y down, no jitter.
    /// Null when it was behind the previous camera, so it has no earlier place. The Streamline adapter owns any other sign.
    /// </summary>
    public Vector2? Motion(Vector3 now, Vector3 before)
    {
        var size = new Vector2(View.Width, View.Height);
        return TemporalMath.Pixel(View.Near, now, size) is { } here && TemporalMath.Pixel(Previous, before, size) is { } there ? there - here : null;
    }
}

internal static class TemporalMath
{
    /// <summary>One depth range for both terrain passes, whose own depths cannot be compared. It is the distant pass's.</summary>
    public const float NearPlane = 0.1f, FarPlane = 25_000f;

    /// <summary>Depth from 0 at the near plane to 1 at the far one, for a point this many metres ahead (clip w).</summary>
    public static float Depth(float metersAhead) =>
        (FarPlane / (FarPlane - NearPlane)) - (NearPlane * FarPlane / ((FarPlane - NearPlane) * metersAhead));

    public static Vector2? Pixel(Matrix4x4 viewProjection, Vector3 world, Vector2 size)
    {
        var clip = Vector4.Transform(world, viewProjection);
        return clip.W > 0 ? ((new Vector2(clip.X, clip.Y) / clip.W) + Vector2.One) * 0.5f * size : null;
    }

    /// <summary>Moves everything drawn by the same number of pixels, whatever its distance. Depth is unchanged.</summary>
    public static Matrix4x4 Jittered(Matrix4x4 m, Vector2 pixels, int width, int height)
    {
        var (x, y) = (2 * pixels.X / width, 2 * pixels.Y / height);
        m.M11 += x * m.M14; m.M21 += x * m.M24; m.M31 += x * m.M34; m.M41 += x * m.M44;
        m.M12 += y * m.M14; m.M22 += y * m.M24; m.M32 += y * m.M34; m.M42 += y * m.M44;
        return m;
    }

    /// <summary>A Halton (2, 3) point around the pixel's centre.</summary>
    public static Vector2 Offset(int phase)
    {
        return new Vector2(Radical(phase + 1, 2), Radical(phase + 1, 3)) - new Vector2(0.5f);

        static float Radical(int i, int radix)
        {
            var (value, share) = (0f, 1f / radix);
            for (; i > 0; i /= radix, share /= radix) value += i % radix * share;
            return value;
        }
    }

    /// <summary>The same turn and place as shaders/pilot/flight-pose.glsl.</summary>
    public static Vector3 Place(Vector4 pose, Vector3 local)
    {
        var (s, c) = MathF.SinCos(pose.W);
        return new Vector3(pose.X, pose.Y, pose.Z) + new Vector3((c * local.X) + (s * local.Z), local.Y, (-s * local.X) + (c * local.Z));
    }
}

/// <summary>
/// The state of the last frame that was submitted. <see cref="Begin"/> changes no history, so a frame dropped because the
/// swapchain is out of date leaves the previous matrices and the jitter where they were.
/// </summary>
/// <param name="phases">Length of the jitter's cycle.</param>
internal sealed class TemporalHistory(int phases)
{
    private readonly int _phases = phases > 0 ? phases : throw new ArgumentOutOfRangeException(nameof(phases));
    private TemporalView? _last;
    private long _next;
    private bool _cut; // a cut in a dropped frame still separates the next one from history

    public TemporalFrame Begin(TemporalView view)
    {
        Validate(view);
        _cut |= view.Cut;
        var reset = _cut ? HistoryReset.Cut : HistoryReset.None;
        if (_last is null) reset |= HistoryReset.FirstFrame;
        else
        {
            if ((_last.Width, _last.Height) != (view.Width, view.Height)) reset |= HistoryReset.Size;
            if (_last.Scene != view.Scene) reset |= HistoryReset.Scene;
            if (_last.Parts.Length != view.Parts.Length) reset |= HistoryReset.Parts;
        }

        var mine = view with { Parts = [.. view.Parts] }; // the caller may reuse its array
        var before = reset == HistoryReset.None ? _last! : mine;
        var jitter = TemporalMath.Offset((int)(_next % _phases));
        return new(_next, mine,
            TemporalMath.Jittered(view.Near, jitter, view.Width, view.Height),
            TemporalMath.Jittered(view.Distant, jitter, view.Width, view.Height),
            before.Near, before.Parts, jitter, reset);
    }

    /// <summary>Call after the queue accepted the frame, and only then.</summary>
    public void Commit(TemporalFrame frame)
    {
        if (frame.Index != _next) throw new InvalidOperationException($"Frame {frame.Index} is not the one expected, {_next}.");
        (_last, _cut) = (frame.View, false);
        _next++;
    }

    private static void Validate(TemporalView view)
    {
        if (view.Width <= 0 || view.Height <= 0) throw new ArgumentException("A frame needs a size.", nameof(view));
        var (n, d) = (view.Near, view.Distant);
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
                if (!float.IsFinite(n[row, column]) || !float.IsFinite(d[row, column])) throw new ArgumentException("A view matrix is not finite.", nameof(view));
            // Same place on screen, another depth: then one previous matrix gives both passes' motion.
            if (n[row, 0] != d[row, 0] || n[row, 1] != d[row, 1] || n[row, 3] != d[row, 3])
                throw new ArgumentException("The distant view may differ from the near one in depth only.", nameof(view));
        }

        foreach (var pose in view.Parts)
            if (!float.IsFinite(pose.LengthSquared())) throw new ArgumentException("A part's pose is not finite.", nameof(view));
    }
}

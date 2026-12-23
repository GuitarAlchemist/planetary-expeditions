using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// The opt-in disc of the sun: how big it is, which mesh carries it and where a picture should show it. Its size is that of
/// the mean distance between Mars and the sun, not of a date. Its direction is the scene's light, never an ephemeris.
/// </summary>
internal static class SolarDisc
{
    public const string Variable = "PLANETARY_SOLAR_DISC";

    public const double SunRadiusKm = 695_700; // nominal solar radius
    public const double MeanDistanceKm = 1.524 * 149_597_870.7; // Mars's mean distance; the real one varies by 9% either way

    // The dust that mars-atmosphere.glsl draws. shader-check refuses a difference between the two files.
    public const double DustOpticalDepth = 0.5;
    public const double DustScaleHeightMeters = 11_000;
    private const double MarsRadiusMeters = 3_389_500;

    // Half the quad's side, in solar radii. The margin leaves room for the edge's partly covered pixels, even when the
    // disc is hardly wider than one.
    private const float Reach = 3;

    public const int VerticesPerPlace = 6;

    /// <exception cref="InvalidDataException">The value is neither on nor off. Guessing would hide a typing mistake.</exception>
    public static bool Enabled(string? value) => value switch
    {
        null or "" or "0" => false,
        "1" => true,
        _ => throw new InvalidDataException($"{Variable} must be 1, 0 or unset, not '{value}'"),
    };

    /// <summary>Half the sun's apparent width in radians.</summary>
    public static double AngularRadius(double distanceKm) => double.IsFinite(distanceKm) && distanceKm > SunRadiusKm
        ? Math.Asin(SunRadiusKm / distanceKm)
        : throw new ArgumentOutOfRangeException(nameof(distanceKm), distanceKm, "The eye must be outside the sun, at a finite distance");

    /// <summary>
    /// The unit vector towards the sun, read from the matrix that lights the ground and casts its shadows. The shader
    /// does the same with the push constant made from it.
    /// </summary>
    /// <exception cref="ArgumentException">The matrix gives no direction.</exception>
    public static Vector3 Direction(Matrix4x4 sunView)
    {
        var away = new Vector3(sunView.M13, sunView.M23, sunView.M33); // depth grows away from the sun
        var length = away.Length();
        return float.IsFinite(length) && length > 0 ? -away / length : throw new ArgumentException("The sun's view gives no direction", nameof(sunView));
    }

    /// <summary>
    /// Two quads: first the one for the moons, then the one for Jezero. Position is the corner in solar radii; the shader
    /// turns it to the sun. Color carries what lies in between: the dust's optical depth, the planet's radius in dust
    /// heights, and 1 where the level horizon hides the sun even if no ground is loaded that far.
    /// </summary>
    public static Vertex[] Vertices(bool atmosphere)
    {
        var overJezero = atmosphere
            ? new Vector3((float)DustOpticalDepth, (float)(MarsRadiusMeters / DustScaleHeightMeters), 1)
            : Vector3.UnitZ;
        return [.. Quad(Vector3.Zero), .. Quad(overJezero)];
    }

    /// <summary>
    /// Where a picture should show the disc, in pixels from the top left, or nothing if it is behind the eye. For checks:
    /// it starts from the scene's azimuth and elevation in double precision and reads neither the light matrix nor the
    /// shader. A disc away from the middle is stretched outwards by the flat picture, hence two widths.
    /// </summary>
    public static ScreenDisc? Screen(LightingSettings sun, Vector3 look, double verticalField, int width, int height)
    {
        var (azimuthSin, azimuthCos) = Math.SinCos(double.DegreesToRadians(sun.Azimuth));
        var (elevationSin, elevationCos) = Math.SinCos(double.DegreesToRadians(sun.Elevation));
        var (east, up, south) = (azimuthSin * elevationCos, elevationSin, -azimuthCos * elevationCos);

        // The picture's own axes: forward f, right f x up, and upwards right x f.
        double lookLength = Math.Sqrt(((double)look.X * look.X) + ((double)look.Y * look.Y) + ((double)look.Z * look.Z));
        if (!double.IsFinite(lookLength) || lookLength<1e-9 || !double.IsFinite(verticalField) || verticalField<=0 || verticalField>=Math.PI || width<=0 || height<=0 || !double.IsFinite(sun.Azimuth) || !double.IsFinite(sun.Elevation)) throw new InvalidDataException("Invalid solar disc projection inputs.");
        var (fx, fy, fz) = (look.X / lookLength, look.Y / lookLength, look.Z / lookLength);
        var level = Math.Sqrt((fx * fx) + (fz * fz));
        if (level<1e-9) throw new InvalidDataException("Vertical test camera has no horizontal right axis.");
        var forward = (east * fx) + (up * fy) + (south * fz);
        if (forward <= 0) return null;
        var right = ((south * fx) - (east * fz)) / level;
        var above = ((up * level * level) - (fy * ((east * fx) + (south * fz)))) / level;

        var pixels = height / 2.0 / Math.Tan(verticalField / 2); // on the axis, for a tangent of 1
        var narrow = 2 * pixels * Math.Tan(AngularRadius(MeanDistanceKm)) / forward;
        return new((width / 2.0) + (pixels * right / forward), (height / 2.0) - (pixels * above / forward), narrow, narrow / forward);
    }

    private static Vertex[] Quad(Vector3 between)
    {
        Vertex Corner(float x, float y) => new(new(x * Reach, y * Reach, 0), Vector3.Zero, between);
        return [Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, -1), Corner(1, 1), Corner(-1, 1)];
    }
}

/// <summary>A disc in a picture, in pixels: its center, and its widths across and along the line to the picture's middle.</summary>
internal readonly record struct ScreenDisc(double X, double Y, double Narrow, double Wide);

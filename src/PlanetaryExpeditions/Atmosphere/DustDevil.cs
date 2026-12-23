using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Where the opt-in dust devil stands, and at which simulated second. An illustration on measured ground: the path is
/// made up, near the landing reference, and is not where Perseverance recorded one. That place is outside the tile.
/// What the column looks like is in shaders/pilot/dust-devil.glsl.
/// </summary>
internal sealed record DustDevil(DustDevil.Request Wanted, Vector3 Foot)
{
    public const string Variable = "PLANETARY_MARS_DUST_DEVIL";
    public const string SecondsVariable = "PLANETARY_MARS_DUST_DEVIL_SECONDS";
    public const float LastSecond = 21; // 111 m at the speed below
    public const float Speed = 5.3f; // metres per second over the ground

    private const float DefaultSecond = LastSecond / 2;
    private const int Seed = 23; // fixes the wisps and the bend; any other whole number gives another column

    // The middle of the path, about 142 m from the fixed camera of mars-atmosphere/views/away.json, which it crosses
    // from left to right. Metres from the landing reference; the heading is clockwise from north.
    private const float MiddleEast = 145;
    private const float MiddleNorth = -30;
    private const float HeadingDegrees = 190;

    /// <summary>What the user asked for. The probe draws the pixels the dust may change, not the dust.</summary>
    internal readonly record struct Request(bool Probe, float Seconds);

    /// <summary>Reads the two settings, or nothing when the dust devil is off.</summary>
    /// <exception cref="InvalidDataException">A setting has a value that means nothing.</exception>
    public static Request? Read(string? mode, string? seconds)
    {
        if (string.IsNullOrEmpty(mode) || mode == "0")
        {
            return null;
        }

        if (mode is not ("1" or "probe"))
        {
            throw new InvalidDataException($"{Variable} is 1, probe or 0, not '{mode}'");
        }

        var second = DefaultSecond;
        if (seconds is not null && !(float.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out second) && second is >= 0 and <= LastSecond))
        {
            throw new InvalidDataException($"{SecondsVariable} is a number from 0 to {LastSecond}, not '{seconds}'");
        }

        return new Request(mode == "probe", second);
    }

    /// <summary>The place on the path at a second, in metres east and north: a straight line at a constant speed.</summary>
    public static (float East, float North) PlaceAt(float seconds)
    {
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(HeadingDegrees));
        var gone = Speed * (seconds - (LastSecond / 2));
        return (MiddleEast + (sin * gone), MiddleNorth + (cos * gone));
    }

    /// <summary>Stands it on the ground at the wanted second.</summary>
    /// <exception cref="InvalidDataException">
    /// Some of the path has no ground. The whole path counts, so a setting that works does so at every second.
    /// </exception>
    public static DustDevil OnGround(Request wanted, Func<float, float, float?>? ground)
    {
        if (ground is null)
        {
            throw new InvalidDataException("it needs measured ground to stand on; use --terrain");
        }

        const int steps = 11 * (int)LastSecond; // under 0.5 m apart, half the tile's own spacing: no gap is stepped over
        for (var i = 0; i <= steps; i++)
        {
            var second = LastSecond * i / steps;
            var (e, n) = PlaceAt(second);
            if (!Known(ground(e, n)))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"the terrain has no ground on its path, {e:F1} m east and {n:F1} m north (second {second:F2})"));
            }
        }

        var (east, north) = PlaceAt(wanted.Seconds);
        return ground(east, north) is { } up && float.IsFinite(up)
            ? new DustDevil(wanted, Geometry.World(east, north, up))
            : throw new InvalidDataException("the terrain has no ground where it stands");

        static bool Known(float? height) => height is { } h && float.IsFinite(h);
    }

    /// <summary>
    /// The card's two triangles in the terrain's vertex layout, as dust-devil.vert reads it: the foot, then the corner,
    /// then the second and the seed. The shader places the corners, so this is uploaded once.
    /// </summary>
    public Vertex[] Card()
    {
        Vertex Corner(float across, float up) => new(Foot, new Vector3(across, up, 0), new Vector3(Wanted.Seconds, Seed, 0));
        var mesh = new List<Vertex>(6);
        Geometry.AddQuad(mesh, Corner(-1, 0), Corner(1, 0), Corner(1, 1), Corner(-1, 1));
        return [.. mesh];
    }
}

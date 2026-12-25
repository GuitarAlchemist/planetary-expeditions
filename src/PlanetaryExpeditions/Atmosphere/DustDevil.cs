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
    internal readonly record struct Request(bool Probe, float Seconds, bool Gust = false);

    /// <summary>Reads the two settings, or nothing when the dust devil is off.</summary>
    /// <exception cref="InvalidDataException">A setting has a value that means nothing.</exception>
    public static Request? Read(string? mode, string? seconds)
    {
        if (string.IsNullOrEmpty(mode) || mode == "0")
        {
            return null;
        }

        if (mode is not ("1" or "probe" or "gust" or "gust-probe"))
        {
            throw new InvalidDataException($"{Variable} is 1, probe, gust, gust-probe or 0, not '{mode}'");
        }

        var second = DefaultSecond;
        if (seconds is not null && !(float.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out second) && second is >= 0 and <= LastSecond))
        {
            throw new InvalidDataException($"{SecondsVariable} is a number from 0 to {LastSecond}, not '{seconds}'");
        }

        return new Request(mode is "probe" or "gust-probe", second, mode is "gust" or "gust-probe");
    }

    /// <summary>Legacy dust modes retain the original moon-fixture rejection. Gust has a conservative runtime exclusion.</summary>
    public static void RequireCompatibleSky(Request request, bool moonFixture)
    {
        if (moonFixture && !request.Gust)
            throw new InvalidDataException("it is not drawn together with the moons in the sky (PLANETARY_MOON_FIXTURE)");
    }
    /// <summary>The foot at a single sampled second, after the entire path is checked during setup.</summary>
    public static Vector3? FootAt(float seconds, Func<float, float, float?>? ground)
    {
        var (east, north) = PlaceAt(seconds);
        return ground?.Invoke(east, north) is { } up && float.IsFinite(up) ? Geometry.World(east, north, up) : null;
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

/// <summary>Conservative angular exclusion of the actual rendered sky geometry. A convex cone with half-angle below
/// 90 degrees contains the rays of every triangle, not just its vertices. If either bound is uncertain, skip dust.
/// The dust billboard is contained by a 23 m sphere centered 19 m above the foot (9 m across, -2..40 m up).
/// No moon pixel is intentionally touched; this is a presentation admission rule, not atmospheric extinction physics.</summary>
internal readonly record struct DustMoonExclusion(Vector3 Axis, float HalfAngle)
{
    private const float AngularMargin = 0.015f; // raster and numerical guard, radians
    private const float CardCenterHeight = 19;
    private const float CardRadius = 23; // > sqrt(9^2 + 21^2)

    internal static DustMoonExclusion? FromGeometry(IReadOnlyList<Vertex> geometry)
    {
        if(geometry.Count==0)return null;
        var sum=Vector3.Zero;
        foreach(var vertex in geometry)
        {
            if(!Finite(vertex.Position)||vertex.Position.LengthSquared()<1e-10f)return null;
            sum+=Vector3.Normalize(vertex.Position);
        }
        if(!Finite(sum)||sum.LengthSquared()<1e-10f)return null;
        var axis=Vector3.Normalize(sum);
        var least=1f;
        foreach(var vertex in geometry)least=MathF.Min(least,Vector3.Dot(axis,Vector3.Normalize(vertex.Position)));
        var angle=MathF.Acos(Math.Clamp(least,-1,1));
        return angle+AngularMargin<MathF.PI/2 ? new(axis,angle+AngularMargin) : null;
    }

    internal bool Clear(Matrix4x4 viewProjection,Vector3 foot)
    {
        var right=new Vector3(viewProjection.M11,viewProjection.M21,viewProjection.M31);
        var down=new Vector3(viewProjection.M12,viewProjection.M22,viewProjection.M32);
        var ahead=new Vector3(viewProjection.M14,viewProjection.M24,viewProjection.M34);
        // Only valid finite orthogonal perspective frames are supported (same rows as dust-devil.vert).
        if(!Finite(right)||!Finite(down)||!Finite(ahead)||right.LengthSquared()<1e-10f||down.LengthSquared()<1e-10f||ahead.LengthSquared()<1e-10f||!Finite(foot))return false;
        var r=Vector3.Normalize(right);var d=Vector3.Normalize(down);var a=Vector3.Normalize(ahead);
        if(Math.Abs(Vector3.Dot(r,d))>1e-4f||Math.Abs(Vector3.Dot(r,a))>1e-4f||Math.Abs(Vector3.Dot(d,a))>1e-4f)return false;
        var center=foot+Vector3.UnitY*CardCenterHeight;
        var relative=right*((Vector3.Dot(right,center)+viewProjection.M41)/right.LengthSquared())
            + down*((Vector3.Dot(down,center)+viewProjection.M42)/down.LengthSquared())
            + ahead*((Vector3.Dot(ahead,center)+viewProjection.M44)/ahead.LengthSquared());
        var distance=relative.Length();
        if(!float.IsFinite(distance)||distance<=CardRadius)return false;
        var toward=relative/distance;
        var angle=MathF.Acos(Math.Clamp(Vector3.Dot(Axis,toward),-1,1));
        return float.IsFinite(angle)&&angle>HalfAngle+MathF.Asin(CardRadius/distance)+AngularMargin;
    }

    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
}
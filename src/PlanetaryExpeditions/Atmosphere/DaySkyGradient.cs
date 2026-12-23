using System.Numerics;

namespace PlanetaryExpeditions;

// Screen-relative palette study. Does not draw stars or model solar scattering.
internal static class DaySkyGradient
{
    private readonly record struct Palette(Vector3 Upper, Vector3 Horizon);
    private static readonly Palette Day = new(new(0.38f, 0.26f, 0.16f), new(0.67f, 0.49f, 0.29f));
    private static readonly Palette Dusk = new(new(0.09f, 0.09f, 0.15f), new(0.46f, 0.28f, 0.15f));
    private static readonly Palette Night = new(new(0.006f, 0.009f, 0.022f), new(0.021f, 0.026f, 0.046f));
    private const float BrightBandScreenY = 0.46f;
    private const float NightElevationDegrees = -12f;
    private const float DuskElevationDegrees = -3f;
    private const float DayElevationDegrees = 14f;
    private const float PaletteStepsPerDegree = 4f;

    // Generate GLSL literals from the same night horizon and day/night bounds as the sky palette.
    public static string DustTransitionGlsl => FormattableString.Invariant($"""
        const float nightSunY = sin(radians({NightElevationDegrees:0.0}));
        const float daySunY = sin(radians({DayElevationDegrees:0.0}));
        const vec3 nightHorizonLinear = vec3({Night.Horizon.X:R}, {Night.Horizon.Y:R}, {Night.Horizon.Z:R});
        """);

    /// <summary>The same palettes and sun elevations for a shader that colors the sky by direction, in linear RGB and degrees.</summary>
    public static string PalettesGlsl
    {
        get
        {
            static string Color(Vector3 c) => FormattableString.Invariant($"vec3({c.X:R}, {c.Y:R}, {c.Z:R})");
            return FormattableString.Invariant($"""
                const float nightDegrees = {NightElevationDegrees:0.0};
                const float duskDegrees = {DuskElevationDegrees:0.0};
                const float dayDegrees = {DayElevationDegrees:0.0};
                const vec3 nightUpper = {Color(Night.Upper)};
                const vec3 nightHorizon = {Color(Night.Horizon)};
                const vec3 duskUpper = {Color(Dusk.Upper)};
                const vec3 duskHorizon = {Color(Dusk.Horizon)};
                const vec3 dayUpper = {Color(Day.Upper)};
                const vec3 dayHorizon = {Color(Day.Horizon)};
                """);
        }
    }

    public static int Sample(float verticalSunDirection)
    {
        var degrees = MathF.Asin(Math.Clamp(verticalSunDirection, -1f, 1f)) * (180f / MathF.PI);
        return (int)MathF.Round(Math.Clamp(degrees, NightElevationDegrees, DayElevationDegrees) * PaletteStepsPerDegree);
    }

    public static Vertex[] Vertices(int sample)
    {
        var degrees = sample / PaletteStepsPerDegree;
        var palette = degrees <= DuskElevationDegrees
            ? Blend(Night, Dusk, Ease(NightElevationDegrees, DuskElevationDegrees, degrees))
            : Blend(Dusk, Day, Ease(DuskElevationDegrees, DayElevationDegrees, degrees));
        static Vertex Point(float x, float y, Vector3 color) => new(new(x,y,0), Vector3.Zero, color);
        var a = Point(0, 0, palette.Upper);
        var b = Point(1, 0, palette.Upper);
        var c = Point(0, BrightBandScreenY, palette.Horizon);
        var d = Point(1, BrightBandScreenY, palette.Horizon);
        var e = Point(0, 1, palette.Horizon);
        var f = Point(1, 1, palette.Horizon);
        return [a,b,c,b,d,c,c,d,e,d,f,e];
    }

    private static Palette Blend(Palette from, Palette to, float t) =>
        new(Vector3.Lerp(from.Upper, to.Upper, t), Vector3.Lerp(from.Horizon, to.Horizon, t));

    private static float Ease(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Illustrative material recipes inspired by orbital appearance, never calibrated in-situ albedo.</summary>
internal static class MoonSurfaceStyle
{
    public const string Variable="PLANETARY_MOON_SURFACE_STYLE";
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable)=="1";
    public static Vector3 Palette(bool deimos) => deimos ? new(.118f,.096f,.081f) : new(.104f,.092f,.084f);

    // A modest intrinsic contrast between settled fines and exposed fragments. Use only broad frequencies
    // on the native survey facets; the local grid can support the smaller bands.
    public static Vector3 Ground(bool deimos, uint seed, float east, float north, Vector3 normal, bool local)
    {
        var dust=MoonRegolith.Ease((normal.Y-.65f)/.3f);
        var baseColor=Palette(deimos);
        var broad=MoonGround.Noise(east,north,local?11.5f:320f,31,seed);
        var medium=MoonGround.Noise(east,north,local?2.1f:97f,32,seed);
        var fine=local?MoonGround.Noise(east,north,.83f,33,seed):0;
        var contrast=deimos?.13f:.20f;
        var tone=(.87f+.23f*dust)*(1+contrast*broad+.12f*medium+.085f*fine);
        return baseColor*tone;
    }
}

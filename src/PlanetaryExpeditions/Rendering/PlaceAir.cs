using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>
/// The ground of the app seen through the air of another place: thinner higher up. It is the ordinary look with one call
/// changed as it is read, so no shader of the app is edited. Ground without <see cref="MeasuredPlace.AirMark"/> keeps the air of Jezero.
/// </summary>
internal static class PlaceAir
{
    /// <param name="originElevation">Metres above the areoid of the place's anchor.</param>
    /// <exception cref="InvalidDataException">The ordinary look no longer has the places this needs, or does not compile.</exception>
    public static byte[] Fragment(string root, double originElevation) => ShaderSources.Compile(PilotShaderSources.PathOf(root, "jezero-look.frag"), ShaderKind.FragmentShader, source =>
    {
        foreach (var (seam, code) in new[]
        {
            ("// @ATMOSPHERE_DECLARATIONS@", FormattableString.Invariant($"{DaySkyGradient.PalettesGlsl}\n#include \"mars-atmosphere.glsl\"\n#define PLACE_ORIGIN_ELEVATION {originElevation:F2}\n#include \"place-air.glsl\"")),
            ("// @ATMOSPHERE_SKY@", "if (isSkyPass()) { outColor = vec4(dustySky(normalize(viewRay(vPos.xy)), -normalize(pc.LightDepth.xyz)), 1.0); return; }"),
            ("// @ATMOSPHERE_BLEND@", "litTerrain = throughPlaceAir(litTerrain, toSun);"),
        })
        {
            if (source.Split(seam).Length != 2) throw new InvalidDataException($"jezero-look.frag has no single {seam}");
            source = source.Replace(seam, code, StringComparison.Ordinal);
        }

        return source;
    });
}

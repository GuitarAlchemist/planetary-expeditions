using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>Opt-in source variants. The production shader contract is shared, not re-declared.</summary>
internal static class PilotShaderSources
{
    public static string PathOf(string root,string filename)=>Path.Combine(root,"pilot",filename);

    // The functions of mars-clouds.glsl that can color the sky pass in place of dustySky. They need the atmosphere.
    public const string CloudySky="cloudySky", CloudProbe="cloudProbe";

    public static byte[] Terrain(string root,bool dust,bool grain,bool centerTap=false,bool probe=false,bool shift=false,bool soil=false,bool relief=false,bool atmosphere=false,string? cloudSky=null) =>
        ShaderSources.Compile(PathOf(root,"jezero-look.frag"),ShaderKind.FragmentShader,source =>
            WithDefines(source,
                $"#define JEZERO_CONFIGURED\n#define JEZERO_DUST {Literal(dust)}\n#define JEZERO_GRAIN {Literal(grain)}\n" +
                $"#define JEZERO_CENTER_TAP {Literal(centerTap)}\n#define JEZERO_PROBE {Literal(probe)}\n#define JEZERO_SHADOW_SHIFT {(shift?"0.5":"0.0")}\n")
            .Replace("// @DaySkyGradient.DustTransitionGlsl@",DaySkyGradient.DustTransitionGlsl,StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_DECLARATIONS@",atmosphere?DaySkyGradient.PalettesGlsl+"\n#include \"mars-atmosphere.glsl\""+(cloudSky is null?"":"\n#include \"mars-clouds.glsl\""):"",StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_SKY@",atmosphere?$"if (isSkyPass()) {{ outColor = vec4({cloudSky??"dustySky"}(normalize(viewRay(vPos.xy)), -normalize(pc.LightDepth.xyz)), 1.0); return; }}":"",StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_BLEND@",atmosphere?"litTerrain = throughAir(litTerrain, toSun);":"",StringComparison.Ordinal)
            .Replace("// @SOIL_DECLARATIONS@",soil?(relief?PebbleLayout.Glsl+RockLook.Glsl:"")+GravelPrototype.Chosen?.Glsl+"#include \"local-soil.glsl\"":"",StringComparison.Ordinal)
            .Replace("// @SOIL_BLEND@",soil?"litTerrain = localSurface(litTerrain,n,toSun,visibility,sky);":"",StringComparison.Ordinal));

    // #version must remain the first directive; inject generated definitions immediately after it.
    private static string WithDefines(string source, string definitions)
    {
        var newline = source.IndexOf('\n');
        if (!source.StartsWith("#version ", StringComparison.Ordinal) || newline < 0)
            throw new InvalidDataException("The pilot shader must begin with its GLSL #version.");
        return source.Insert(newline + 1, definitions);
    }

    public static byte[] IngenuityFragment(string root,int? probeLayer,bool detailedEnvironment,bool sceneEnvironment=false) =>
        ShaderSources.Compile(PathOf(root,"ingenuity.frag"),ShaderKind.FragmentShader,source =>
        {
            var layer = probeLayer is { } n ? FormattableString.Invariant($"{n}.0") : "material";
            return WithDefines(source,
                $"#define INGENUITY_LAYER {layer}\n#define INGENUITY_PROBE {Literal(probeLayer is not null)}\n" +
                $"#define INGENUITY_ENVIRONMENT {Literal(detailedEnvironment)}\n#define INGENUITY_SCENE_ENVIRONMENT {Literal(sceneEnvironment)}\n");
        });

    // The probe draws the pixels the dust may change instead of the dust.
    public static byte[] DustDevilFragment(string root,bool probe) =>
        ShaderSources.Compile(PathOf(root,"dust-devil.frag"),ShaderKind.FragmentShader,source =>
            WithDefines(source,$"#define DUST_DEVIL_PROBE {Literal(probe)}\n"));

    private static string Literal(bool value)=>value?"true":"false";
}

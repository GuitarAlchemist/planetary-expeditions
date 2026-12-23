using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>Opt-in source variants. The production shader contract is shared, not re-declared.</summary>
internal static class PilotShaderSources
{
    public static string PathOf(string root,string filename)=>Path.Combine(root,"pilot",filename);
    public static byte[] Terrain(string root,bool dust,bool grain,bool centerTap=false,bool probe=false,bool shift=false,bool soil=false,bool relief=false,bool atmosphere=false) =>
        ShaderSources.Compile(PathOf(root,"jezero-look.frag"),ShaderKind.FragmentShader,source=>source
            .Replace("@DustEnabledGlsl@",Literal(dust),StringComparison.Ordinal)
            .Replace("@GroundGrainEnabledGlsl@",Literal(grain),StringComparison.Ordinal)
            .Replace("@CenterShadowTapGlsl@",Literal(centerTap),StringComparison.Ordinal)
            .Replace("@ShadowWalkProbeGlsl@",Literal(probe),StringComparison.Ordinal)
            .Replace("@ShadowWalkShiftGlsl@",shift?"0.5":"0.0",StringComparison.Ordinal)
            .Replace("@DaySkyGradient.DustTransitionGlsl@",DaySkyGradient.DustTransitionGlsl,StringComparison.Ordinal)
            .Replace("@ATMOSPHERE_DECLARATIONS@",atmosphere?DaySkyGradient.PalettesGlsl+"\n#include \"mars-atmosphere.glsl\"":"",StringComparison.Ordinal)
            .Replace("@ATMOSPHERE_SKY@",atmosphere?"if (isSkyPass()) { outColor = vec4(dustySky(normalize(viewRay(vPos.xy)), -normalize(pc.LightDepth.xyz)), 1.0); return; }":"",StringComparison.Ordinal)
            .Replace("@ATMOSPHERE_BLEND@",atmosphere?"litTerrain = throughAir(litTerrain, toSun);":"",StringComparison.Ordinal)
            .Replace("@SOIL_DECLARATIONS@",soil?(relief?PebbleLayout.Glsl+RockLook.Glsl:"")+GravelPrototype.Chosen?.Glsl+"#include \"local-soil.glsl\"":"",StringComparison.Ordinal)
            .Replace("@SOIL_BLEND@",soil?"litTerrain = localSurface(litTerrain,n,toSun,visibility,sky);":"",StringComparison.Ordinal));

    public static byte[] IngenuityFragment(string root,int? probeLayer,bool detailedEnvironment,bool sceneEnvironment=false) =>
        ShaderSources.Compile(PathOf(root,"ingenuity.frag"),ShaderKind.FragmentShader,source =>
        {
            var newline = source.IndexOf('\n');
            if (!source.StartsWith("#version ", StringComparison.Ordinal) || newline < 0)
                throw new InvalidDataException("ingenuity.frag must begin with its GLSL #version.");
            var layer = probeLayer is { } n ? FormattableString.Invariant($"{n}.0") : "material";
            return source.Insert(newline+1,
                $"#define INGENUITY_LAYER {layer}\n#define INGENUITY_PROBE {Literal(probeLayer is not null)}\n" +
                $"#define INGENUITY_ENVIRONMENT {Literal(detailedEnvironment)}\n#define INGENUITY_SCENE_ENVIRONMENT {Literal(sceneEnvironment)}\n");
        });


    private static string Literal(bool value)=>value?"true":"false";
}

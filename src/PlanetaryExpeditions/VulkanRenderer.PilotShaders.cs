namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private static string PilotShader(string filename)=>PilotShaderSources.PathOf(ShaderSources.Folder,filename);
    // Opt-in dust haze and glow around the sun. It takes the place of the older dust experiment, so none is hazed twice.
    // Read on each use: static fields in other files are set in no certain order, and the sky asks for this one.
    private static bool AtmosphereEnabled=>Environment.GetEnvironmentVariable("PLANETARY_ATMOSPHERE")=="1";
    // Opt-in ice clouds in that sky: 1 draws them faint, 2 as on a cloudy day, probe draws their direct light and opacity instead.
    private static string? CloudSky=>Environment.GetEnvironmentVariable("PLANETARY_MARS_CLOUDS") switch
        { "1" or "2" => PilotShaderSources.CloudySky, "probe" => PilotShaderSources.CloudProbe, _ => null };
    private static bool PilotLookEnabled => DustEnabledGlsl=="true" || GroundGrainEnabledGlsl=="true"
        || CenterShadowTapGlsl=="true" || ShadowWalkProbeGlsl=="true" || ShadowWalkShiftGlsl!="0.0";

    internal static byte[] CompilePilotLook(bool localSoil=false,bool atmosphere=false,string? cloudSky=null) =>
        PilotShaderSources.Terrain(ShaderSources.Folder,DustEnabledGlsl=="true" && !atmosphere,GroundGrainEnabledGlsl=="true",
            CenterShadowTapGlsl=="true",ShadowWalkProbeGlsl=="true",ShadowWalkShiftGlsl!="0.0",localSoil,relief: localSoil && PebbleLayout.Enabled,atmosphere:atmosphere,cloudSky:cloudSky,geologyPocketMaterial:GeologyPocketMaterial.Enabled);
}

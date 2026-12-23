namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private static string PilotShader(string filename)=>PilotShaderSources.PathOf(ShaderSources.Folder,filename);
    // Opt-in dust haze and glow around the sun. It takes the place of the older dust experiment, so none is hazed twice.
    // Read on each use: static fields in other files are set in no certain order, and the sky asks for this one.
    private static bool AtmosphereEnabled=>Environment.GetEnvironmentVariable("PLANETARY_ATMOSPHERE")=="1";
    private static bool PilotLookEnabled => DustEnabledGlsl=="true" || GroundGrainEnabledGlsl=="true"
        || CenterShadowTapGlsl=="true" || ShadowWalkProbeGlsl=="true" || ShadowWalkShiftGlsl!="0.0";

    internal static byte[] CompilePilotLook(bool localSoil=false,bool atmosphere=false) =>
        PilotShaderSources.Terrain(ShaderSources.Folder,DustEnabledGlsl=="true" && !atmosphere,GroundGrainEnabledGlsl=="true",
            CenterShadowTapGlsl=="true",ShadowWalkProbeGlsl=="true",ShadowWalkShiftGlsl!="0.0",localSoil,relief: localSoil && PebbleLayout.Enabled,atmosphere:atmosphere);
}

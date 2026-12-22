namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private static string PilotShader(string filename)=>PilotShaderSources.PathOf(ShaderSources.Folder,filename);
    private static bool PilotLookEnabled => DustEnabledGlsl=="true" || GroundGrainEnabledGlsl=="true"
        || CenterShadowTapGlsl=="true" || ShadowWalkProbeGlsl=="true" || ShadowWalkShiftGlsl!="0.0";

    internal static byte[] CompilePilotLook(bool localSoil=false) =>
        PilotShaderSources.Terrain(ShaderSources.Folder,DustEnabledGlsl=="true",GroundGrainEnabledGlsl=="true",
            CenterShadowTapGlsl=="true",ShadowWalkProbeGlsl=="true",ShadowWalkShiftGlsl!="0.0",localSoil,relief: localSoil && PebbleLayout.Enabled);
}

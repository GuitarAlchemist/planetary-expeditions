using Brutal.ShaderCApi;
namespace PlanetaryExpeditions;
internal static class FictionalRobotMaterialShaders
{
    internal static byte[] Compile(string root,bool vertex)
    {
        return ShaderSources.Compile(PilotShaderSources.PathOf(root,vertex?"fictional-robot.vert":"fictional-robot.frag"),
            vertex?ShaderKind.VertexShader:ShaderKind.FragmentShader,source=>
            {
                const string marker="// @BLENDER_MATERIAL_PALETTE@";
                if(!source.Contains(marker,StringComparison.Ordinal))throw new InvalidDataException("Missing Blender material palette marker.");
                return source.Replace(marker,FictionalRobotMaterials.Glsl,StringComparison.Ordinal);
            });
    }
}

using System.Numerics;

namespace PlanetaryExpeditions;

// Field types and byte positions are generated from shaders/TerrainShaderContract.props.
internal readonly partial struct TerrainPush
{
    /// <param name="rockToneGain">Read by the rock material only, so the passes without rocks leave it neutral.</param>
    public TerrainPush(Matrix4x4 viewProjection, Vector4 lightX, Vector4 lightY, Vector4 lightDepth, Vector2 viewport, float rockToneGain = 1f)
    {
        ViewProjection = viewProjection;
        LightX = lightX;
        LightY = lightY;
        LightDepth = lightDepth;
        Viewport = viewport;
        RockToneGain = rockToneGain;
    }
}

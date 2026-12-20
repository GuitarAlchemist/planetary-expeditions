using System.Numerics;

namespace PlanetaryExpeditions;

// Field types and byte positions are generated from shaders/TerrainShaderContract.props.
internal readonly partial struct TerrainPush
{
    public TerrainPush(Matrix4x4 viewProjection, Vector4 lightX, Vector4 lightY, Vector4 lightDepth, Vector2 viewport)
    {
        ViewProjection = viewProjection;
        LightX = lightX;
        LightY = lightY;
        LightDepth = lightDepth;
        Viewport = viewport;
    }
}

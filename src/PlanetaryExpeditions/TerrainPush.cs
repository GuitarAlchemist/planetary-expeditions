using System.Numerics;
using System.Runtime.InteropServices;

namespace PlanetaryExpeditions;

/// <summary>The bytes sent to shaders/push.glsl. Field order and matrix storage are part of the contract.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct TerrainPush(Matrix4x4 viewProjection, Vector4 lightX, Vector4 lightY, Vector4 lightDepth, Vector2 viewport)
{
    public readonly Matrix4x4 ViewProjection = viewProjection;
    public readonly Vector4 LightX = lightX;
    public readonly Vector4 LightY = lightY;
    public readonly Vector4 LightDepth = lightDepth;
    public readonly Vector2 Viewport = viewport;
}

/// <summary>Resource slots shared with shaders/terrain-interface.glsl.</summary>
internal static class TerrainShaderBindings
{
    // The renderer creates a pipeline layout with one descriptor set, at index 0.
    public const int ShadowSet = 0;
    public const int ShadowBinding = 0;
}

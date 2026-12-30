// The one place where terrain variants may differ: the normal and the material, just before lighting.
// GLSL has no word for this, so PilotShaderSources.MoonSurfaceFragment rewrites terrain.frag's text instead.
// Here a variant is a type, and the compiler refuses one that lacks a member or has the wrong signature.
module ground_detail;

public interface IGroundDetail
{
    // position: world metres. normal: unit length, in and out. material: linear color, before light.
    static void apply(float3 position, inout float3 normal, inout float3 material);
}

// The imported terrain as it is.
public struct PlainGround : IGroundDetail
{
    public static void apply(float3 position, inout float3 normal, inout float3 material) {}
}

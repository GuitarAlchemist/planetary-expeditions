using System.Numerics;
using PlanetaryExpeditions;

/// <summary>The scene file's rock tone gain reaches the compiled rock material, and no other terrain variant.</summary>
internal static class RockToneCheck
{
    private const string Look = "PLANETARY_ROCK_LOOK";
    private const uint GainMember = 5;

    public static void Run(string folder, Action<string, bool, string> check)
    {
        var push = new TerrainPush(Matrix4x4.Identity, new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 12), new(1280, 720));
        check("a push without a rock tone gain is neutral", push.RockToneGain == 1f, $"gain {push.RockToneGain}");
        var toned = new TerrainPush(push.ViewProjection, push.LightX, push.LightY, push.LightDepth, push.Viewport, 1.25f);
        check("the gain leaves the light vectors, their w and the viewport alone",
            toned.RockToneGain == 1.25f && (toned.LightX, toned.LightY, toned.LightDepth, toned.Viewport) == (push.LightX, push.LightY, push.LightDepth, push.Viewport),
            $"w {toned.LightX.W}, {toned.LightY.W}, {toned.LightDepth.W}");

        var before = Environment.GetEnvironmentVariable(Look);
        try
        {
            foreach (var (look, uses) in new (string?, int)[] { ("1", 1), ("mask", 0), ("ids", 0), (null, 0) })
            {
                Environment.SetEnvironmentVariable(Look, look);
                var compiled = new SpirvInterface(PilotShaderSources.Terrain(folder, dust: false, grain: true, soil: true, relief: true, atmosphere: true));
                compiled.PushLayout();
                var found = compiled.PushMemberUses(GainMember);
                check($"rock look '{look ?? "off"}' {(uses == 0 ? "never reads the gain" : "reads the gain once")}", found == uses, $"{found} in the compiled SPIR-V");
            }

            // Soil without the stones that have a mesh: the ground alone.
            Environment.SetEnvironmentVariable(Look, "1");
            var soil = new SpirvInterface(PilotShaderSources.Terrain(folder, dust: false, grain: true, soil: true));
            check("the soil without rock meshes never reads the gain", soil.PushMemberUses(GainMember) == 0, "0 in the compiled SPIR-V");
        }
        finally
        {
            Environment.SetEnvironmentVariable(Look, before);
        }
    }
}

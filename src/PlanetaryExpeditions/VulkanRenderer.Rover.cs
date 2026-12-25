using System.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    /// <summary>
    /// Moves the parked rover, its source materials and its shadow from the next frame on. No mesh is rebuilt or
    /// uploaded. Null records exactly the commands of the parked rover.
    /// </summary>
    public Matrix4x4? RoverMotion { get; set; }

    private void DrawRover(CommandBuffer cb, GpuMesh rover, TerrainPush frame, bool sceneColor)
    {
        var push = frame;
        if (RoverMotion is { } motion)
        {
            push = new TerrainPush(MeshMotion.View(motion, frame.ViewProjection), MeshMotion.Sun(motion, frame.LightX),
                MeshMotion.Sun(motion, frame.LightY), MeshMotion.Sun(motion, frame.LightDepth), frame.Viewport);
            PushRover(cb, push);
        }

        if (!sceneColor || !DrawRoverMaterialColor(cb, rover, push)) Draw(cb, rover);
        if (RoverMotion is not null) PushRover(cb, frame); // everything after it stays where it is
    }

    private void PushRover(CommandBuffer cb, TerrainPush push) =>
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0,
            new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
}

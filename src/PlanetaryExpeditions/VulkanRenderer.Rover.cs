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

    /// <summary>
    /// The same for the rover's four arms with their wheels, while a wheel is on a rock. <see cref="RoverMotion"/> then
    /// is the body's. Null records exactly the commands of a rover in one piece.
    /// </summary>
    public Matrix4x4[]? RoverArms { get; set; }

    /// <summary>Which vertices of the rover belong to which arm, in the order of <see cref="RoverArms"/>.</summary>
    public RoverSuspension.Run[]? RoverRuns { get; set; }

    private readonly TerrainPush[] roverPushes = new TerrainPush[RoverSuspension.Arms + 1]; // the body's, then the arms'

    private void DrawRover(CommandBuffer cb, GpuMesh rover, TerrainPush frame, bool sceneColor)
    {
        var push = frame;
        if (RoverMotion is { } motion)
        {
            push = new TerrainPush(MeshMotion.View(motion, frame.ViewProjection), MeshMotion.Sun(motion, frame.LightX),
                MeshMotion.Sun(motion, frame.LightY), MeshMotion.Sun(motion, frame.LightDepth), frame.Viewport);
            PushRover(cb, push);
            if (RoverArms is { } arms)
            {
                roverPushes[0] = push;
                for (var i = 0; i < arms.Length; i++)
                    roverPushes[i + 1] = new TerrainPush(MeshMotion.View(arms[i], frame.ViewProjection), MeshMotion.Sun(arms[i], frame.LightX),
                        MeshMotion.Sun(arms[i], frame.LightY), MeshMotion.Sun(arms[i], frame.LightDepth), frame.Viewport);
            }
        }

        if (!sceneColor || !DrawRoverMaterialColor(cb, rover, push))
        {
            cb.BindVertexBuffer(0, rover.Buffer);
            DrawRoverSpan(cb, layout, 0, rover.Count, 0);
        }

        if (RoverMotion is not null) PushRover(cb, frame); // everything after it stays where it is
    }

    // Some consecutive vertices of the rover, whichever buffer holds them. "source" is where they are in the rover's own mesh.
    // Each arm's share is drawn with that arm's push constants; afterwards the body's are back.
    private void DrawRoverSpan(CommandBuffer cb, VkPipelineLayout bound, int first, int count, int source)
    {
        if (RoverMotion is null || RoverArms is null || RoverRuns is not { } runs)
        {
            cb.Draw(count, 1, first, 0);
            return;
        }

        for (var part = roverPushes.Length - 1; part >= 0; part--)
        {
            var push = roverPushes[part];
            cb.PushConstants(bound, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
            foreach (var run in runs)
            {
                var (from, to) = (Math.Max(run.First, source), Math.Min(run.First + run.Count, source + count));
                if (run.Part == part && from < to) cb.Draw(to - from, 1, first + from - source, 0);
            }
        }
    }

    private void PushRover(CommandBuffer cb, TerrainPush push) =>
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0,
            new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
}

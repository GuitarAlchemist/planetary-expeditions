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
    /// The same for the rover's four arms, while a wheel is on a rock. <see cref="RoverMotion"/> then is the body's.
    /// </summary>
    public Matrix4x4[]? RoverArms { get; set; }

    /// <summary>The same for the necks that hold the corner wheels, while those are steered.</summary>
    public Matrix4x4[]? RoverNecks { get; set; }

    /// <summary>How far each wheel has turned on its axle, in radians. Null draws the wheels as they are in the mesh.</summary>
    public IReadOnlyList<float>? RoverRolls { get; set; }

    /// <summary>Which vertices of the rover belong to which part and wheel.</summary>
    public RoverSuspension.Run[]? RoverRuns { get; set; }

    private readonly TerrainPush[] roverPushes = new TerrainPush[1 + RoverSuspension.Arms + RoverSuspension.Necks]; // the body's, the arms', the necks'
    private VkPipeline? rolledColor, rolledShadow, rolledWire, rolledMaterial;
    private bool roverColor;

    /// <summary>Lets the wheels turn in the vertex stage. That keeps "up" where it is for the light, whatever way a spoke points.</summary>
    /// <param name="middles">Of the wheels in the uploaded mesh; <paramref name="axle"/> is the way their axles point there.</param>
    public void InitializeRoverWheels(Vector3[] middles, Vector3 axle)
    {
        if (rolledColor is not null) throw new InvalidOperationException("The rover's wheels are initialized once.");
        var color = Shader(device, PilotShaderSources.RolledWheelVertex(ShaderSources.Folder, "terrain.vert", middles, axle));
        try
        {
            if (AtmosphereEnabled)
            {
                var air = Shader(device, CompilePilotLook(atmosphere: true));
                try { rolledColor = Pipeline(device, layout, renderPass, color, air); }
                finally { device.DestroyShaderModule(air, null); }
            }
            else rolledColor = Pipeline(device, layout, renderPass, color, fragmentModule);
            if (wirePipeline is not null) rolledWire = Pipeline(device, layout, renderPass, color, fragmentModule, VkPolygonMode.Line);
        }
        finally { device.DestroyShaderModule(color, null); }

        var shadow = Shader(device, PilotShaderSources.RolledWheelVertex(ShaderSources.Folder, "shadow.vert", middles, axle));
        try { rolledShadow = Pipeline(device, layout, shadowPass, shadow, fragment: null); }
        finally { device.DestroyShaderModule(shadow, null); }
        if (materialWheels is null) return;
        var material = Shader(device, PilotShaderSources.RolledWheelVertex(ShaderSources.Folder, "pilot/ingenuity.vert", middles, axle));
        try
        {
            var fragment = Shader(device, WheelMaterialFragment());
            try { rolledMaterial = Pipeline(device, wheelLayout, renderPass, material, fragment); }
            finally { device.DestroyShaderModule(fragment, null); }
        }
        finally { device.DestroyShaderModule(material, null); }
    }

    private void DestroyRolledWheels()
    {
        foreach (var each in new[] { rolledColor, rolledShadow, rolledWire, rolledMaterial })
            if (each is { } value) device.DestroyPipeline(value, null);
    }

    private void DrawRover(CommandBuffer cb, GpuMesh rover, TerrainPush frame, bool sceneColor)
    {
        var push = frame;
        roverColor = sceneColor;
        if (RoverMotion is { } motion)
        {
            push = Moved(motion);
            PushRover(cb, push);
            roverPushes[0] = push;
            for (var i = 0; i < RoverSuspension.Arms; i++) roverPushes[1 + i] = RoverArms is { } arms ? Moved(arms[i]) : push;
            for (var i = 0; i < RoverSuspension.Necks; i++)
                roverPushes[1 + RoverSuspension.Arms + i] = RoverNecks is { } necks ? Moved(necks[i]) : roverPushes[1 + (i / 2 * 2) + (1 - (i % 2))];
        }

        if (!sceneColor || !DrawRoverMaterialColor(cb, rover, push))
        {
            cb.BindVertexBuffer(0, rover.Buffer);
            DrawRoverSpan(cb, layout, 0, rover.Count, 0);
        }

        if (RoverMotion is not null) PushRover(cb, frame); // everything after it stays where it is

        TerrainPush Moved(Matrix4x4 by) => new(MeshMotion.View(by, frame.ViewProjection), MeshMotion.Sun(by, frame.LightX),
            MeshMotion.Sun(by, frame.LightY), MeshMotion.Sun(by, frame.LightDepth), frame.Viewport);
    }

    // Some consecutive vertices of the rover, whichever buffer holds them. "source" is where they are in the rover's own mesh.
    // Each part's share is drawn with that part's push constants; afterwards the body's are back.
    private void DrawRoverSpan(CommandBuffer cb, VkPipelineLayout bound, int first, int count, int source)
    {
        var rolls = rolledColor is null ? null : RoverRolls;
        if (RoverMotion is null || (RoverArms is null && RoverNecks is null && rolls is null) || RoverRuns is not { } runs)
        {
            cb.Draw(count, 1, first, 0);
            return;
        }

        var end = source + count;
        if (rolls is not null)
        {
            var wheels = runs.First(run => run.Wheel >= 0).First; // the mesh ends with them
            if (end > wheels)
            {
                DrawRolledWheels(cb, bound, first, Math.Max(source, wheels), end, source, rolls);
                end = Math.Max(source, wheels);
            }

            if (end == source) return;
        }

        if (RoverArms is null && RoverNecks is null)
        {
            cb.Draw(end - source, 1, first, 0);
            return;
        }

        for (var part = roverPushes.Length - 1; part >= 0; part--)
        {
            PushPart(cb, bound, roverPushes[part]);
            foreach (var run in runs)
            {
                var (from, to) = (Math.Max(run.First, source), Math.Min(run.First + run.Count, end));
                if (run.Part == part && from < to) cb.Draw(to - from, 1, first + from - source, 0);
            }
        }
    }

    private void DrawRolledWheels(CommandBuffer cb, VkPipelineLayout bound, int first, int start, int end, int source, IReadOnlyList<float> rolls)
    {
        var textured = materialWheels is not null && bound.Equals(wheelLayout);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, (textured ? rolledMaterial : !roverColor ? rolledShadow : Wireframe ? rolledWire : rolledColor)!.Value);
        for (var wheel = 0; wheel < rolls.Count; wheel++)
        {
            var pushed = false;
            foreach (var run in RoverRuns!)
            {
                var (from, to) = (Math.Max(run.First, start), Math.Min(run.First + run.Count, end));
                if (run.Wheel != wheel || from >= to) continue;
                if (!pushed)
                {
                    var p = roverPushes[run.Part];
                    PushPart(cb, bound, new TerrainPush(p.ViewProjection, p.LightX, p.LightY, p.LightDepth, p.Viewport, PilotShaderSources.RolledWheel(wheel, rolls[wheel])));
                    pushed = true;
                }

                cb.Draw(to - from, 1, first + from - source, 0);
            }
        }

        cb.BindPipeline(VkPipelineBindPoint.Graphics, textured ? wheelPipeline : !roverColor ? shadowPipeline : Wireframe ? wirePipeline!.Value : pipeline);
        PushPart(cb, bound, roverPushes[0]);
    }

    private static void PushPart(CommandBuffer cb, VkPipelineLayout bound, TerrainPush push) =>
        cb.PushConstants(bound, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));

    private void PushRover(CommandBuffer cb, TerrainPush push) =>
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0,
            new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
}

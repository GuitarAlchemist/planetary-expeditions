using System.Numerics;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>The darkness and the words of the demo's round, over whatever the frame shows. Nothing is made before it is first asked for.</summary>
internal sealed unsafe partial class VulkanRenderer
{
    private VkPipeline? circuitVeilLook;
    private GpuMesh? circuitVeil;

    /// <summary>From the next frame on. Position.Z of each vertex is its opacity. Empty: nothing is drawn, and the picture is what it was without this.</summary>
    internal void SetCircuitVeil(Vertex[] veil)
    {
        if (veil.Length == 0 && circuitVeil is null) return;
        if (veil.Length > 0 && circuitVeilLook is null)
        {
            var fragment = Shader(device, ShaderSources.Compile(Path.Combine(ShaderSources.Folder, "hud-backplate.frag"), ShaderKind.FragmentShader));
            try { circuitVeilLook = Pipeline(device, layout, DisplayPass, vertexModule, fragment, veil: true); }
            finally { device.DestroyShaderModule(fragment, null); }
        }

        Retire(circuitVeil);
        circuitVeil = veil.Length == 0 ? null : Upload(veil.AsSpan());
    }

    private void DrawCircuitVeil(CommandBuffer cb)
    {
        if (circuitVeil is not { } veil || circuitVeilLook is not { } look) return;
        // Words of the scene lie at the same depth and were drawn first: without a fresh depth they would shine through the dark.
        cb.ClearAttachments(
            [new VkClearAttachment { AspectMask = VkImageAspectFlags.DepthBit, ClearValue = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } } }],
            [new VkClearRect { Rect = new VkRect2D { Extent = extent }, LayerCount = 1 }]);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, look);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, layout, TerrainShaderBindings.ShadowSet, [shadowSet], []);
        var push = new TerrainPush(Matrix4x4.Identity, default, default, default, new Vector2(extent.Width, extent.Height));
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        Draw(cb, veil);
    }

    // The card is idle already.
    private void CloseCircuitVeil()
    {
        Destroy(circuitVeil);
        circuitVeil = null;
        if (circuitVeilLook is { } look) device.DestroyPipeline(look, null);
        circuitVeilLook = null;
    }
}

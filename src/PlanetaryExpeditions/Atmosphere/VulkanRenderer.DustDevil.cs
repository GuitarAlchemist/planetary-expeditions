using System.Globalization;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? dustDevil;
    private VkPipeline? dustDevilPipeline;

    /// <summary>Adds the opt-in dust devil to Jezero's frames. Without this call no pipeline is made and nothing is drawn.</summary>
    public void SetDustDevil(DustDevil devil)
    {
        if (dustDevil is not null || dustDevilPipeline is not null) throw new InvalidOperationException("The dust devil is already set.");
        var vertex = Shader(device, ShaderSources.Compile(PilotShader("dust-devil.vert"), ShaderKind.VertexShader));
        try
        {
            var fragment = Shader(device, PilotShaderSources.DustDevilFragment(ShaderSources.Folder, devil.Wanted.Probe));
            try { dustDevilPipeline = Pipeline(device, layout, renderPass, vertex, fragment, veil: true); }
            finally { device.DestroyShaderModule(fragment, null); }
        }
        finally { device.DestroyShaderModule(vertex, null); }

        dustDevil = Upload(devil.Card());
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"DUST DEVIL {(devil.Wanted.Probe ? "probe" : "on")}: an illustration at second {devil.Wanted.Seconds:R} of a made-up path, foot at {devil.Foot} (east, up, south); not an observed event."));
    }

    // After everything solid, so ground, rocks and robots in front of it hide it; it writes no depth and is in no shadow
    // map. Never on the moons, which have no air, nor over the triangles' edges.
    private void DrawDustDevil(CommandBuffer cb)
    {
        if (dustDevil is not { } card || dustDevilPipeline is not { } veil || moonDestination is not null || Wireframe) return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics, veil);
        Draw(cb, card);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, pipeline);
    }

    private void DestroyDustDevil()
    {
        if (dustDevil is { } card) Destroy(card);
        if (dustDevilPipeline is { } veil) device.DestroyPipeline(veil, null);
        dustDevil = null;
        dustDevilPipeline = null;
    }
}

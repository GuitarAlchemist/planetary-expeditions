using System.Globalization;
using System.Numerics;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? dustDevil;
    private VkPipeline? dustDevilPipeline;
    private Func<float,float,float?>? dustGround;
    private Vector3 dustFoot;

    /// <summary>Adds the opt-in dust devil to Jezero's frames. Without this call no pipeline is made and nothing is drawn.</summary>
    public void SetDustDevil(DustDevil devil, Func<float,float,float?>? ground = null)
    {
        if (dustDevil is not null || dustDevilPipeline is not null) throw new InvalidOperationException("The dust devil is already set.");
        dustGround = ground;
        dustFoot = devil.Foot;
        var vertex = Shader(device, PilotShaderSources.DustDevilVertex(ShaderSources.Folder, weather is not null));
        try
        {
            var fragment = Shader(device, PilotShaderSources.DustDevilFragment(ShaderSources.Folder, devil.Wanted.Probe, devil.Wanted.Gust));
            try { dustDevilPipeline = Pipeline(device, layout, renderPass, vertex, fragment, veil: true); }
            finally { device.DestroyShaderModule(fragment, null); }
        }
        finally { device.DestroyShaderModule(vertex, null); }

        dustDevil = Upload(devil.Card());
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"DUST DEVIL {(devil.Wanted.Probe ? "probe" : "on")}{(devil.Wanted.Gust ? " + localized ground veil" : "")}: an illustration at second {devil.Wanted.Seconds:R} of a made-up path, foot at {devil.Foot} (east, up, south); not an observed event."));
    }

    // After everything solid, so ground, rocks and robots in front of it hide it; it writes no depth and is in no shadow
    // map. Never on the moons, which have no air, nor over the triangles' edges.
    private void DrawDustDevil(CommandBuffer cb, TerrainPush push)
    {
        if (!dustVisible || dustDevil is not { } card || dustDevilPipeline is not { } veil || moonDestination is not null || Wireframe) return;
        if (weather is not null)
        {
            if (weather.DustAt(weatherSceneSecond) is not { } moment ||
                DustDevil.FootAt(moment.Seconds, dustGround) is not { } foot) return;
            if(moonMesh is not null && !(moonDustExclusion?.Clear(push.ViewProjection,foot) ?? false)) return;
            var moved = new TerrainPush(push.ViewProjection, push.LightX with { W = foot.X }, push.LightY with { W = foot.Y },
                push.LightDepth with { W = foot.Z }, new Vector2(moment.Seconds, moment.Opacity));
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, 0, new ReadOnlySpan<byte>(&moved, sizeof(TerrainPush)));
        }
        if(weather is null && moonMesh is not null && !(moonDustExclusion?.Clear(push.ViewProjection,dustFoot) ?? false)) return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics, veil);
        Draw(cb, card);
        if (weather is not null)
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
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

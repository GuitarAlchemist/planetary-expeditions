using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>A place's measured square: one more mesh, with a look of its own over the same maps and the same light as the site bricks.</summary>
internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? measuredGround;
    private VkPipeline? measuredLook;

    // What the photos show of it, in a third set of its own: the site bricks' set and layout stay as they are. Only for a place that brings such maps.
    private readonly List<MaterialTexture> measuredMaps = [];
    private DescriptorSetLayoutEx? measuredSetLayout;
    private DescriptorPoolEx? measuredPool;
    private VkDescriptorSet measuredSet; // freed with its pool
    private VkPipelineLayout? measuredLayout;

    /// <returns>Bytes on the card.</returns>
    private long SetMeasuredGround(SiteBricks bricks, MeasuredGround ground)
    {
        if (!siteReady) throw new InvalidOperationException("the measured ground needs the site bricks");
        if (ground.Maps.Count > 0) SetMeasuredMaps(ground.Maps);
        CardStep?.Invoke("measured ground shader");
        var code = PilotShaderSources.SiteTerrain(ShaderSources.Folder, bricks.Glsl + ground.Glsl, "measuredGround(n,toSun,visibility,sky)", AtmosphereEnabled || dustyPlace, MeasuredInclude(ground.Maps.Count > 0));
        CardStep?.Invoke("measured ground shader module");
        var fragment = Shader(device, code);
        try { CardStep?.Invoke("measured ground pipeline"); measuredLook = Pipeline(device, measuredLayout ?? siteLayout!.Value, renderPass, vertexModule, fragment); }
        finally { device.DestroyShaderModule(fragment, null); }
        var (corners, common) = ground.Mesh();
        measuredGround = Upload(corners.AsSpan()) with { Dunes = common }; // refused: the look and the maps go with the rest of the place

        Console.WriteLine($"MEASURED GROUND {bricks.Id}: {measuredGround.Count / 3} triangles take the place of the tile there; ground, not rock{(ground.Maps.Count > 0 ? "; slabs and gravel seen in the photo drawn over it" : "")}.");
        return ((long)measuredGround.Count * sizeof(Vertex)) + ground.Maps.Sum(m => m.Texels.LongLength);
    }

    internal static string MeasuredInclude(bool detailed) => detailed ? "#include \"site/s5-sol-detail.glsl\"" : "#include \"site/s5-sol-mesure.glsl\"";

    private void SetMeasuredMaps(IReadOnlyList<MeasuredGround.Map> maps)
    {
        foreach (var map in maps) measuredMaps.Add(LoadMaterialTexture(map.Texels, map.Size, map.Size, map.Layers, VkFormat.R8G8B8A8UNorm, name: map.Name));
        CardStep?.Invoke("measured ground set layout");
        measuredSetLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings = Enumerable.Range(0, maps.Count).Select(i => new VkDescriptorSetLayoutBinding
                { Binding = i, DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = VkShaderStageFlags.FragmentBit }).ToArray(),
        }, null);
        CardStep?.Invoke("measured ground pool");
        measuredPool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets = 1, PoolSizes = [new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = maps.Count }]
        }, null);
        CardStep?.Invoke("measured ground set");
        measuredSet = device.AllocateDescriptorSet(measuredPool, measuredSetLayout);
        for (var i = 0; i < maps.Count; i++)
        {
            var info = new VkDescriptorImageInfo { Sampler = siteSampler!.Value, ImageView = measuredMaps[i].View, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
            device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = measuredSet, DstBinding = i, DescriptorCount = 1,
                DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &info }], []);
        }

        CardStep?.Invoke("measured ground pipeline layout");
        measuredLayout = device.CreatePipelineLayout([shadowSetLayout, siteSetLayout!, measuredSetLayout],
            [new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, Size = ByteSize.Of<TerrainPush>() }], null);
    }

    private void DrawMeasuredGround(CommandBuffer cb, TerrainPush push)
    {
        if (measuredGround is null) return;
        if (measuredLayout is { } own)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics, measuredLook!.Value);
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, own, 0, [shadowSet, siteSet, measuredSet], []);
            cb.PushConstants(own, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        }
        else BindSite(cb, push, measuredLook!.Value);
        cb.BindVertexBuffer(0, measuredGround.Buffer);
        cb.Draw(measuredGround.Count - measuredGround.Dunes, 1, 0, 0);
        BindSite(cb, push, siteGround!.Value); // near the border: the common look, so that the square has no outline
        cb.Draw(measuredGround.Dunes, 1, measuredGround.Count - measuredGround.Dunes, 0);
    }

    // Only while the card is idle. Safe on what was half made, and on nothing.
    private void DestroyMeasuredGround()
    {
        if (measuredGround is not null) Destroy(measuredGround);
        if (measuredLook is { } look) device.DestroyPipeline(look, null);
        if (measuredLayout is { } own) device.DestroyPipelineLayout(own, null);
        measuredPool?.Dispose();
        measuredSetLayout?.Dispose();
        foreach (var map in measuredMaps)
        {
            device.DestroyImageView(map.View, null);
            device.DestroyImage(map.Image, null);
            device.FreeMemory(map.Memory, null);
        }

        measuredMaps.Clear();
        (measuredGround, measuredLook, measuredLayout, measuredPool, measuredSetLayout, measuredSet) = (null, null, null, null, null, default);
    }
}

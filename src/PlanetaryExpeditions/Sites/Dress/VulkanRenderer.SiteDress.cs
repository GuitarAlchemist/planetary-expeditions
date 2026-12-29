using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>What a dressed place adds to a visit: its stones, its hills, its surface and a fine shadow map. All null, and nothing runs, elsewhere.</summary>
internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? dressStones, dressHills;
    private VkPipeline? dressLook;
    private VkPipelineLayout? dressLayout;
    private DescriptorSetLayoutEx? dressSetLayout;
    private DescriptorPoolEx? dressPool;
    private VkDescriptorSet dressSet;
    private VkImage? closeShadowImage;
    private VkDeviceMemory? closeShadowMemory;
    private VkImageView? closeShadowView;
    private VkFramebuffer? closeShadowFramebuffer;
    private VkSampler? closeShadowSampler;
    private Vector3 closeShadowCenter;
    private MaterialTexture[] dressPictures = [];
    private VkSampler? dressPictureSampler;

    /// <summary>Returns the bytes it put on the card. If it fails, <see cref="DestroySiteDress"/> frees what was made.</summary>
    private long SetSiteDress(SiteDress dress)
    {
        const int size = CloseShadow.MapSize;
        CardStep?.Invoke("dress shader");
        var code = dress.Fragment(ShaderSources.Folder); // before the card is asked for anything
        dressStones = Upload(dress.Stones.AsSpan());
        dressHills = Upload(dress.Hills.AsSpan());
        closeShadowCenter = dress.CloseShadow;
        CardStep?.Invoke("dress shadow image");
        var image = device.CreateImage(DepthImage(size, size, VkImageUsageFlags.SampledBit), null);
        closeShadowImage = image;
        CardStep?.Invoke("dress shadow memory");
        var memory = device.AllocateMemory(physical, image, VkMemoryPropertyFlags.DeviceLocalBit, null);
        closeShadowMemory = memory;
        device.BindImageMemory(image, memory, ByteSize.Zero);
        CardStep?.Invoke("dress shadow view");
        var attachment = device.CreateImageView(View(image, DepthFormat, VkImageAspectFlags.DepthBit), null);
        closeShadowView = attachment;
        CardStep?.Invoke("dress framebuffer");
        closeShadowFramebuffer = device.CreateFramebuffer(new VkFramebufferCreateInfo { RenderPass = shadowPass, AttachmentCount = 1, Attachments = &attachment, Width = size, Height = size, Layers = 1 }, null);
        CardStep?.Invoke("dress sampler");
        var sampler = device.CreateSampler(new VkSamplerCreateInfo // texelFetch only: no filter, no comparison
        {
            AddressModeU = VkSamplerAddressMode.ClampToEdge, AddressModeV = VkSamplerAddressMode.ClampToEdge, AddressModeW = VkSamplerAddressMode.ClampToEdge, MaxAnisotropy = 1f,
        }, null);
        closeShadowSampler = sampler;
        // The surface's own pictures follow the shadow map. A place without any keeps a set of one.
        var pictures = new List<MaterialTexture>();
        foreach (var p in dress.Pictures)
        {
            pictures.Add(LoadMaterialTexture(p.Texels, p.Width, p.Height, 1, p.Format, bytesPerPixel: p.BytesPerTexel, allMips: p.Mips, name: p.Name));
            dressPictures = [.. pictures];
        }

        CardStep?.Invoke("dress set layout");
        dressSetLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings = [.. Enumerable.Range(0, 1 + pictures.Count).Select(i => new VkDescriptorSetLayoutBinding { Binding = i, DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = VkShaderStageFlags.FragmentBit })],
        }, null);
        CardStep?.Invoke("dress pool");
        dressPool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo { MaxSets = 1, PoolSizes = [new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1 + pictures.Count }] }, null);
        CardStep?.Invoke("dress set");
        dressSet = device.AllocateDescriptorSet(dressPool, dressSetLayout);
        var info = new VkDescriptorImageInfo { Sampler = sampler, ImageView = attachment, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal };
        device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = dressSet, DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &info }], []);
        if (pictures.Count > 0)
        {
            CardStep?.Invoke("dress picture sampler");
            var smooth = device.CreateSampler(new VkSamplerCreateInfo
            {
                MagFilter = VkFilter.Linear, MinFilter = VkFilter.Linear, MipmapMode = VkSamplerMipmapMode.Linear,
                AddressModeU = VkSamplerAddressMode.ClampToEdge, AddressModeV = VkSamplerAddressMode.ClampToEdge, AddressModeW = VkSamplerAddressMode.ClampToEdge, MaxLod = 16f, MaxAnisotropy = 1f,
            }, null);
            dressPictureSampler = smooth;
            for (var i = 0; i < pictures.Count; i++)
            {
                var picture = new VkDescriptorImageInfo { Sampler = smooth, ImageView = pictures[i].View, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
                device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = dressSet, DstBinding = 1 + i, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &picture }], []);
            }
        }

        CardStep?.Invoke("dress pipeline layout");
        var made = device.CreatePipelineLayout([shadowSetLayout, dressSetLayout],
            [new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, Size = ByteSize.Of<TerrainPush>() }], null);
        dressLayout = made;
        CardStep?.Invoke("dress shader module");
        var fragment = Shader(device, code);
        try { CardStep?.Invoke("dress pipeline"); dressLook = Pipeline(device, made, renderPass, vertexModule, fragment); }
        finally { device.DestroyShaderModule(fragment, null); }
        return ((long)dressStones.Count + dressHills.Count) * sizeof(Vertex) + ((long)size * size * 4) + dress.Pictures.Sum(p => (long)p.Texels.Length);
    }

    /// <summary>The ground of a dressed place, its stones and its hills, all in one surface. False: the place wears nothing.</summary>
    private bool DrawDressed(CommandBuffer cb, TerrainPush push, GpuMesh ground)
    {
        if (dressLook is not { } look || dressLayout is not { } own) return false;
        cb.BindPipeline(VkPipelineBindPoint.Graphics, look);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, own, 0, [shadowSet, dressSet], []);
        cb.PushConstants(own, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        Draw(cb, ground);
        Draw(cb, dressStones!);
        Draw(cb, dressHills!);
        return true;
    }

    /// <summary>The wide map's pass once more, with its two sideways axes narrowed, and the wide axes again after it.</summary>
    private void DrawCloseShadow(CommandBuffer cb, TerrainPush push)
    {
        if (dressLook is null || closeShadowFramebuffer is not { } target) return;
        var (x, y) = CloseShadow.Axes(push.LightX, push.LightY, closeShadowCenter);
        var near = new TerrainPush(push.ViewProjection, x, y, push.LightDepth, push.Viewport, push.RockToneGain);
        var area = new VkExtent2D { Width = CloseShadow.MapSize, Height = CloseShadow.MapSize };
        var clear = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } };
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&near, sizeof(TerrainPush)));
        cb.BeginRenderPass(new VkRenderPassBeginInfo { RenderPass = shadowPass, Framebuffer = target, RenderArea = new VkRect2D { Extent = area }, ClearValueCount = 1, ClearValues = &clear }, VkSubpassContents.Inline);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, shadowPipeline);
        SetArea(cb, area);
        DrawPlaceShadows(cb);
        cb.EndRenderPass();
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
    }

    /// <summary>Only while the card is idle. Safe on a dress that was half made.</summary>
    private void DestroySiteDress()
    {
        Destroy(dressStones);
        Destroy(dressHills);
        if (dressLook is { } look) device.DestroyPipeline(look, null);
        if (dressLayout is { } own) device.DestroyPipelineLayout(own, null);
        dressPool?.Dispose();
        dressSetLayout?.Dispose();
        if (dressPictureSampler is { } smooth) device.DestroySampler(smooth, null);
        foreach (var picture in dressPictures)
        {
            device.DestroyImageView(picture.View, null);
            device.DestroyImage(picture.Image, null);
            device.FreeMemory(picture.Memory, null);
        }

        (dressPictures, dressPictureSampler) = ([], null);
        if (closeShadowSampler is { } sampler) device.DestroySampler(sampler, null);
        if (closeShadowFramebuffer is { } target) device.DestroyFramebuffer(target, null);
        if (closeShadowView is { } view) device.DestroyImageView(view, null);
        if (closeShadowImage is { } image) device.DestroyImage(image, null);
        if (closeShadowMemory is { } memory) device.FreeMemory(memory, null);
        (dressStones, dressHills, dressLook, dressLayout, dressPool, dressSetLayout) = (null, null, null, null, null, null);
        (closeShadowSampler, closeShadowFramebuffer, closeShadowView, closeShadowImage, closeShadowMemory) = (null, null, null, null, null);
    }
}

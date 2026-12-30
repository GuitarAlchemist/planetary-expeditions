using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    // Null until it exists on the card. What exists is owned from that moment on, whether or not the rest is ever made.
    private readonly MaterialTexture?[] siteTextures = new MaterialTexture?[3];
    private VkSampler? siteSampler;
    private DescriptorSetLayoutEx? siteSetLayout;
    private DescriptorPoolEx? sitePool;
    private VkDescriptorSet siteSet; // freed with its pool
    private VkPipelineLayout? siteLayout;
    private VkPipeline? siteGround, siteStonesLook;
    private GpuMesh? siteStones;
    private bool siteReady;

    /// <summary>
    /// For the checks only, and null in the app: told before each thing that a texture, a mesh or a place is about to ask of the card.
    /// What it throws is met exactly as a refusal of the card at that very step.
    /// </summary>
    internal Action<string>? CardStep { get; set; }

    /// <summary>Set when the settings of the site bricks may change while the scene runs.</summary>
    public SiteBricksTuner? SiteTuner { get; set; }

    /// <summary>Same descriptor shape and pass as the local soil, which it replaces on the primary ground only. All of it, or nothing.</summary>
    public void SetSiteBricks(SiteBricks site)
    {
        if (siteReady || texturedTerrainReady) throw new InvalidDataException("Site bricks and the local soil cannot both color the ground.");
        CardStep?.Invoke("site shaders");
        var code = CompileSite(site.Glsl); // before the card is asked for anything: a shader that fails has nothing to give back
        try { MakeSiteBricks(site, code); }
        catch
        {
            DestroySiteBricks();
            throw;
        }
    }

    private void MakeSiteBricks(SiteBricks site, (byte[] Ground, byte[] Stones) code)
    {
        siteTextures[0] = LoadMaterialTexture(site.Near.Texels, site.Near.Size, site.Near.Size, 1, VkFormat.R16G16B16A16SFloat, bytesPerPixel: 8, name: "site near");
        siteTextures[1] = LoadMaterialTexture(site.Far.Texels, site.Far.Size, site.Far.Size, 1, VkFormat.R16G16B16A16SFloat, bytesPerPixel: 8, name: "site far");
        siteTextures[2] = LoadMaterialTexture(site.StoneCells.Texels, site.StoneCells.Size, site.StoneCells.Size, site.StoneCells.Layers, VkFormat.R16G16B16A16SFloat, bytesPerPixel: 8, allMips: false, name: "site stones");
        CardStep?.Invoke("site sampler");
        var sampler = device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter = VkFilter.Linear, MinFilter = VkFilter.Linear, MipmapMode = VkSamplerMipmapMode.Linear,
            AddressModeU = VkSamplerAddressMode.ClampToEdge, AddressModeV = VkSamplerAddressMode.ClampToEdge,
            AddressModeW = VkSamplerAddressMode.ClampToEdge, MaxLod = 16f, MaxAnisotropy = 1f,
        }, null);
        siteSampler = sampler;
        CardStep?.Invoke("site set layout");
        siteSetLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings = Enumerable.Range(0, siteTextures.Length).Select(i => new VkDescriptorSetLayoutBinding
                { Binding = i, DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = VkShaderStageFlags.FragmentBit }).ToArray(),
        }, null);
        CardStep?.Invoke("site pool");
        sitePool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets = 1, PoolSizes = [new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = siteTextures.Length }]
        }, null);
        CardStep?.Invoke("site set");
        siteSet = device.AllocateDescriptorSet(sitePool, siteSetLayout);
        for (var i = 0; i < siteTextures.Length; i++)
        {
            var info = new VkDescriptorImageInfo { Sampler = sampler, ImageView = siteTextures[i]!.Value.View, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
            device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = siteSet, DstBinding = i, DescriptorCount = 1,
                DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &info }], []);
        }
        CardStep?.Invoke("site pipeline layout");
        siteLayout = device.CreatePipelineLayout([shadowSetLayout, siteSetLayout],
            [new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, Size = ByteSize.Of<TerrainPush>() }], null);
        (siteGround, siteStonesLook) = SiteLooks(code);
        // Ledges, then dunes, follow the stones in one buffer: the shadow map draws all, the picture gives the dunes the ground's look.
        if (site.Stones.Length > 0) siteStones = site.Dunes.Length + site.Ledges.Length == 0 ? Upload(site.Stones) : Upload([.. site.Stones, .. site.Ledges, .. site.Dunes]) with { Dunes = site.Dunes.Length };
        siteReady = true;
        Console.WriteLine($"SITE BRICKS {site.Id}: ground read in orbital photos, {site.Stones.Length / 3} triangles of invented stones; terrain mesh, contact and walking unchanged.");
        if (site.Dunes.Length > 0) Console.WriteLine($"SITE BRICKS {site.Id}: {site.Dunes.Length / 3} triangles of small dunes{(SiteStones.Dunes ? "" : ", for the eye only; nothing touches them")}.");
        if (site.Ledges.Length > 0) Console.WriteLine($"SITE BRICKS {site.Id}: {site.Ledges.Length / 3} triangles of ledges, for the eye only; nothing touches them.");
    }

    /// <summary>The two fragment shaders for these settings. Touches no Vulkan object, so it can run beside the frames.</summary>
    public (byte[] Ground, byte[] Stones) CompileSite(string glsl) =>
        (PilotShaderSources.SiteTerrain(ShaderSources.Folder, glsl, "siteSurface(litTerrain,n,toSun,visibility,sky)", AtmosphereEnabled || dustyPlace),
         PilotShaderSources.SiteTerrain(ShaderSources.Folder, glsl, "standingStone(n,toSun,visibility,sky)", AtmosphereEnabled || dustyPlace));

    /// <summary>Puts new settings on the screen. The old looks go only once both new ones exist, so a failure leaves the picture as it was.</summary>
    public void RetuneSite((byte[] Ground, byte[] Stones) code)
    {
        if (!siteReady) throw new InvalidOperationException("no site bricks to tune");
        var (ground, stones) = SiteLooks(code);
        device.WaitIdle(); // Only when a setting changed; never on an ordinary frame.
        device.DestroyPipeline(siteGround!.Value, null);
        device.DestroyPipeline(siteStonesLook!.Value, null);
        (siteGround, siteStonesLook) = (ground, stones);
    }

    private (VkPipeline Ground, VkPipeline Stones) SiteLooks((byte[] Ground, byte[] Stones) code)
    {
        var ground = Look(code.Ground);
        try { return (ground, Look(code.Stones)); }
        catch { device.DestroyPipeline(ground, null); throw; }

        VkPipeline Look(byte[] spirv)
        {
            CardStep?.Invoke("site shader module");
            var fragment = Shader(device, spirv);
            try { CardStep?.Invoke("site pipeline"); return Pipeline(device, siteLayout!.Value, renderPass, vertexModule, fragment); }
            finally { device.DestroyShaderModule(fragment, null); }
        }
    }

    /// <summary>Draws the loaded tile, any neighbor and the distant terrain with the same bricks: they read the same maps by place, so the shared edge does not show.</summary>
    private bool DrawSiteGround(CommandBuffer cb, TerrainPush push, GpuMesh? part)
    {
        if (!siteReady || Wireframe || part is null || !(ReferenceEquals(part, mesh) || neighbors.Contains(part) || ReferenceEquals(part, distant))) return false;
        BindSite(cb, push, siteGround!.Value);
        Draw(cb, part);
        if (siteStones is not null && ReferenceEquals(part, mesh))
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics, siteStonesLook!.Value);
            DrawSiteStones(cb, push, siteStones);
        }
        cb.BindPipeline(VkPipelineBindPoint.Graphics, pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, layout, 0, [shadowSet], []);
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        return true;
    }

    /// <summary>The stones with the look already bound, then the dunes with the ground's.</summary>
    private void DrawSiteStones(CommandBuffer cb, TerrainPush push, GpuMesh stones)
    {
        cb.BindVertexBuffer(0, stones.Buffer);
        cb.Draw(stones.Count - stones.Dunes, 1, 0, 0);
        if (stones.Dunes == 0) return;
        BindSite(cb, push, siteGround!.Value); // a dune is ground: same shader, same maps, read by place
        cb.Draw(stones.Dunes, 1, stones.Count - stones.Dunes, 0);
    }

    private void BindSite(CommandBuffer cb, TerrainPush push, VkPipeline look)
    {
        cb.BindPipeline(VkPipelineBindPoint.Graphics, look);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, siteLayout!.Value, 0, [shadowSet, siteSet], []);
        cb.PushConstants(siteLayout.Value, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
    }

    /// <summary>Only while the card is idle. Safe on bricks that were half made, and on none.</summary>
    private void DestroySiteBricks()
    {
        siteReady = false;
        Destroy(siteStones);
        if (siteGround is { } ground) device.DestroyPipeline(ground, null);
        if (siteStonesLook is { } stones) device.DestroyPipeline(stones, null);
        if (siteLayout is { } own) device.DestroyPipelineLayout(own, null);
        sitePool?.Dispose();
        siteSetLayout?.Dispose();
        if (siteSampler is { } sampler) device.DestroySampler(sampler, null);
        foreach (var made in siteTextures)
        {
            if (made is not { } texture) continue;
            device.DestroyImageView(texture.View, null);
            device.DestroyImage(texture.Image, null);
            device.FreeMemory(texture.Memory, null);
        }

        ForgetSiteBricks();
    }

    // The names only: whoever called holds what they stood for, or has freed it.
    private void ForgetSiteBricks()
    {
        Array.Clear(siteTextures);
        (siteSampler, siteSetLayout, sitePool, siteSet, siteLayout) = (null, null, null, default, null);
        (siteGround, siteStonesLook, siteStones, siteReady) = (null, null, null, false);
    }
}

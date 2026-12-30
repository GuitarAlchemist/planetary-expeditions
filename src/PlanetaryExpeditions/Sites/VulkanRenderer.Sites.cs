using System.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>
/// Another place on the same window. Jezero's scene is not taken down: it stays on the card, untouched and undrawn, so that
/// coming back shows the same picture at once. A place owns all it adds, and gives it back when one leaves.
/// </summary>
internal sealed unsafe partial class VulkanRenderer
{
    // What the site bricks hold for one place. The renderer has room for one, so Jezero's waits here.
    private readonly record struct BricksKept(MaterialTexture?[] Textures, VkSampler? Sampler, DescriptorSetLayoutEx? SetLayout, DescriptorPoolEx? Pool, VkDescriptorSet Set, VkPipelineLayout? Layout,
        VkPipeline? Ground, VkPipeline? Stones, GpuMesh? StoneMesh, bool Ready, SiteBricksTuner? Tuner, bool LocalSoil, float RockTone, bool Shadows);

    private sealed record Visited(GpuMesh Near, GpuMesh? Around, GpuMesh Sky, VkPipeline Look, BricksKept Jezero)
    {
        public GpuMesh? Text { get; set; }
    }

    private Visited? visited;
    private GpuMesh? siteMenu;

    // The place's air belongs to the place, whatever the ordinary scene was started with.
    private bool dustyPlace;

    // How far the clear light may go here, when that is on.
    private float placeExposure = float.PositiveInfinity;

    internal bool AtPlace => visited is not null;

    internal int ShadowTexels => shadowSize;

    /// <summary>What the place being visited holds on the graphics card, in bytes of vertices and textures. 0 at Jezero.</summary>
    internal long PlaceBytes { get; private set; }

    /// <summary>Puts a place on the screen, from the next frame on. If it fails, Jezero is there as before.</summary>
    internal void EnterPlace(SiteScene scene)
    {
        if (visited is not null) throw new InvalidOperationException("leave the first place before the next one");
        device.WaitIdle();
        var kept = new BricksKept([.. siteTextures], siteSampler, siteSetLayout, sitePool, siteSet, siteLayout, siteGround, siteStonesLook, siteStones, siteReady, SiteTuner, texturedTerrainReady, RockToneGain, Shadows);
        ForgetSiteBricks(); // Jezero's are kept above: a place that fails half way must not free or lose them
        (SiteTuner, texturedTerrainReady) = (null, false);
        (RockToneGain, Shadows, dustyPlace) = (1, true, scene.Look == SiteLook.Bricks && !scene.ClearAir);
        placeExposure = PlaceExposure.AtMost(scene.Id);
        GpuMesh? near = null, around = null, sky = null;
        VkPipeline? look = null;
        try
        {
            near = Upload(scene.Near.AsSpan());
            if (scene.Around is { } beyond) around = Upload(beyond.AsSpan());
            var toSun = Geometry.SunDirection(scene.Sun);
            sky = Upload(DaySkyGradient.Vertices(DaySkyGradient.Sample(toSun.Y)));
            CardStep?.Invoke("place shader");
            var fragment = Shader(device, scene.Look switch
            {
                _ when scene.Look == SiteLook.Plain || scene.ClearAir => ShaderSources.Compile(Path.Combine(ShaderSources.Folder, "terrain.frag"), Brutal.ShaderCApi.ShaderKind.FragmentShader),
                SiteLook.ThinAir => PlaceAir.Fragment(ShaderSources.Folder, scene.AnchorElevation),
                _ => PilotShaderSources.Terrain(ShaderSources.Folder, dust: false, grain: false, atmosphere: true, cloudSky: CloudSky, skyHue: scene.Measured?.SkyHue ?? ""),
            });
            try { CardStep?.Invoke("place pipeline"); look = Pipeline(device, layout, renderPass, vertexModule, fragment); }
            finally { device.DestroyShaderModule(fragment, null); }
            if (scene.Bricks is { } bricks) SetSiteBricks(bricks);
            PlaceBytes = ((long)near.Count + (around?.Count ?? 0) + sky.Count + (siteStones?.Count ?? 0)) * sizeof(Vertex)
                + (scene.Bricks is { } b ? b.Near.Texels.LongLength + b.Far.Texels.LongLength + b.StoneCells.Texels.LongLength : 0);
            if (scene is { Bricks: { } under, Measured: { } measured }) PlaceBytes += SetMeasuredGround(under, measured);
            if (scene.Dress is { } dress) PlaceBytes += SetSiteDress(dress);
            visited = new(near, around, sky, look.Value, kept);
        }
        catch
        {
            Free(near, around, sky, look, kept);
            throw;
        }
    }

    /// <summary>Back to Jezero as it was left. All that the place had on the card is freed.</summary>
    internal void LeavePlace()
    {
        if (visited is not { } place) return;
        visited = null;
        Retire(place.Text);
        Free(place.Near, place.Around, place.Sky, place.Look, place.Jezero);
    }

    private void Free(GpuMesh? near, GpuMesh? around, GpuMesh? sky, VkPipeline? look, BricksKept jezero)
    {
        device.WaitIdle();
        DestroyMeasuredGround();
        DestroySiteBricks();
        DestroySiteDress();
        jezero.Textures.CopyTo(siteTextures, 0);
        (siteSampler, siteSetLayout, sitePool, siteSet, siteLayout) = (jezero.Sampler, jezero.SetLayout, jezero.Pool, jezero.Set, jezero.Layout);
        (siteGround, siteStonesLook, siteStones, siteReady, SiteTuner) = (jezero.Ground, jezero.Stones, jezero.StoneMesh, jezero.Ready, jezero.Tuner);
        (texturedTerrainReady, RockToneGain, Shadows, dustyPlace, PlaceBytes) = (jezero.LocalSoil, jezero.RockTone, jezero.Shadows, false, 0);
        placeExposure = float.PositiveInfinity;
        Destroy(near);
        Destroy(around);
        Destroy(sky);
        if (look is { } pipelineOfPlace) device.DestroyPipeline(pipelineOfPlace, null);
    }

    /// <summary>The lines over a place, from the next frame on.</summary>
    internal void SetPlaceWords(Vertex[] words)
    {
        if (visited is not { } place) return;
        Retire(place.Text);
        place.Text = words.Length == 0 ? null : Upload(words.AsSpan());
    }

    /// <summary>The menu, over Jezero or over a place. Empty takes it away.</summary>
    internal void SetPlaceMenu(Vertex[] menu)
    {
        if (menu.Length == 0 && siteMenu is null) return;
        Retire(siteMenu);
        siteMenu = menu.Length == 0 ? null : Upload(menu.AsSpan());
    }

    // Words change several times a second. The old ones go once no frame on its way can still read them, without stopping the card.
    private readonly Queue<(GpuMesh Mesh, int Frame)> retiredWords = [];

    private void Retire(GpuMesh? words)
    {
        while (retiredWords.TryPeek(out var old) && frame - old.Frame > FramesInFlight) Destroy(retiredWords.Dequeue().Mesh);
        if (words is not null) retiredWords.Enqueue((words, frame));
    }

    /// <summary>At the end, before the renderer goes: whatever a visit or the menu still holds.</summary>
    internal void CloseSites()
    {
        LeavePlace();
        device.WaitIdle();
        Destroy(siteMenu);
        siteMenu = null;
        CloseCircuitVeil();
        while (retiredWords.TryDequeue(out var old)) Destroy(old.Mesh);
    }

    private void DrawPlaceMenu(CommandBuffer cb)
    {
        if (siteMenu is { } menu) Draw(cb, menu);
    }

    /// <summary>In the shadow pass, a place draws its own ground and stones and nothing of Jezero's.</summary>
    private bool DrawPlaceShadows(CommandBuffer cb)
    {
        if (visited is not { } place) return false;
        Draw(cb, place.Near);
        if (measuredGround is not null) Draw(cb, measuredGround);
        if (siteStones is not null) Draw(cb, siteStones);
        if (dressStones is not null) Draw(cb, dressStones);
        return true;
    }

    /// <summary>The whole picture of a place in the window's pass: sky, far relief, ground, words. False at Jezero.</summary>
    private bool DrawPlace(CommandBuffer cb, TerrainPush push, Matrix4x4 aroundProjection, int slot, int imageIndex)
    {
        if (visited is not { } place) return false;
        cb.BindPipeline(VkPipelineBindPoint.Graphics, place.Look);
        Push(Seen(push.ViewProjection, Vector2.One)); // the sky's own square, from 0 to 1
        Draw(cb, place.Sky);
        ClearDepth();
        if (place.Around is { } around)
        {
            Ground(Seen(aroundProjection, push.Viewport), around);
            ClearDepth();
        }

        if (!DrawDressed(cb, push, place.Near)) Ground(push, place.Near);
        DrawMeasuredGround(cb, push);
        if (siteReady && siteStones is not null)
        {
            BindSite(cb, push, siteStonesLook!.Value);
            DrawSiteStones(cb, push, siteStones);
        }

        cb.BindPipeline(VkPipelineBindPoint.Graphics, place.Look);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, layout, TerrainShaderBindings.ShadowSet, [shadowSet], []);
        Push(push);
        BeginHdrDisplay(cb, slot, imageIndex, push);
        DrawPlaceMenu(cb);
        if (place.Text is not null) Draw(cb, place.Text);
        return true;

        TerrainPush Seen(Matrix4x4 view, Vector2 viewport) => new(view, push.LightX, push.LightY, push.LightDepth, viewport);

        void Ground(TerrainPush view, GpuMesh part)
        {
            if (siteReady) BindSite(cb, view, siteGround!.Value);
            else
            {
                cb.BindPipeline(VkPipelineBindPoint.Graphics, place.Look);
                Push(view);
            }

            Draw(cb, part);
        }

        void Push(TerrainPush view) => cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&view, sizeof(TerrainPush)));

        void ClearDepth() => cb.ClearAttachments(
            [new VkClearAttachment { AspectMask = VkImageAspectFlags.DepthBit, ClearValue = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } } }],
            [new VkClearRect { Rect = new VkRect2D { Extent = extent }, LayerCount = 1 }]);
    }
}

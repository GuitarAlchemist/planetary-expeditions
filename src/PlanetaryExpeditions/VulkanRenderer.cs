// Adapted from GuitarAlchemist/ga-brutal, HallSlice (MIT): the Vulkan setup, frame loop, capture and mesh buffer.
// See THIRD_PARTY.md for the revision and what changed.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Brutal;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.ShaderCApi;
using Brutal.Strings;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>
/// Draws meshes, lit by one sun and casting their shadows, into a window of any size. It can save the frame it presents.
/// </summary>
internal sealed unsafe partial class VulkanRenderer : IDisposable
{
    private const int FramesInFlight = 2;
    private const VkFormat ColorFormat = VkFormat.B8G8R8A8SRGB;
    private const VkFormat DepthFormat = VkFormat.D32SFloat;
    private readonly int shadowSize = Environment.GetEnvironmentVariable("PLANETARY_FINE_SHADOW_MAP") == "1" ? 4096 : 2048;

    private const string DustExperimentVariable = "PLANETARY_DUST_EXPERIMENT";
    private static readonly string DustEnabledGlsl =
        Environment.GetEnvironmentVariable(DustExperimentVariable) == "1" ? "true" : "false";

    private const string GroundGrainExperimentVariable = "PLANETARY_GRAIN_EXPERIMENT";
    private static readonly string GroundGrainEnabledGlsl =
        Environment.GetEnvironmentVariable(GroundGrainExperimentVariable) == "1" ? "true" : "false";

    // Diagnostic only: remove the 3 x 3 loop while retaining the linear comparison sampler.
    private const string CenterShadowTapVariable = "PLANETARY_CENTER_SHADOW_TAP";
    private static readonly string CenterShadowTapGlsl =
        Environment.GetEnvironmentVariable(CenterShadowTapVariable) == "1" ? "true" : "false";

    private static readonly string ShadowWalkProbeGlsl =
        Environment.GetEnvironmentVariable("PLANETARY_SHADOW_WALK_PROBE") == "1" ? "true" : "false";
    private static readonly string ShadowWalkShiftGlsl =
        Environment.GetEnvironmentVariable("PLANETARY_SHADOW_WALK_SHIFT") == "1" ? "0.5" : "0.0";



    private readonly Instance instance;
    private readonly VkSurfaceKHR surface;
    private readonly PhysicalDevice physical;
    private readonly Device device;
    private readonly Queue queue;
    private readonly VkRenderPass renderPass;
    private readonly VkRenderPass shadowPass;
    private readonly VkImage shadowImage;
    private readonly VkDeviceMemory shadowMemory;
    private readonly VkImageView shadowView;
    private readonly VkFramebuffer shadowFramebuffer;
    private readonly VkSampler shadowSampler;
    private readonly DescriptorSetLayoutEx shadowSetLayout;
    private readonly DescriptorPoolEx descriptorPool;
    private readonly VkDescriptorSet shadowSet;
    private readonly VkShaderModule shadowModule;
    private readonly VkPipeline shadowPipeline;
    private readonly VkShaderModule vertexModule;
    private readonly VkShaderModule fragmentModule;
    private readonly VkPipelineLayout layout;
    private readonly VkPipeline pipeline;
    private readonly VkPipeline airlessPipeline; // the same one, unless the atmosphere is on: then for the moons
    private readonly WeatherMotion? weather;
    private double weatherSceneSecond;
    public void SetWeatherSceneSecond(double second) => weatherSceneSecond = second;
    private readonly VkPipeline? cloudSkyPipeline; // the sky alone, with ice clouds: ground, robots and moons keep theirs
    private readonly VkPipeline? wirePipeline;
    private readonly VkCommandPool[] pools = new VkCommandPool[FramesInFlight];
    private readonly CommandBuffer[] commands = new CommandBuffer[FramesInFlight];
    private readonly VkFence[] fences = new VkFence[FramesInFlight];
    private readonly VkSemaphore[] acquired = new VkSemaphore[FramesInFlight];

    // Everything sized to the window, made and destroyed together.
    private VkExtent2D extent;
    private VkSwapchainKHR swapchain;
    private VkImage[] images = [];
    private VkImageView[] views = [];
    private VkFramebuffer[] framebuffers = [];
    private VkSemaphore[] renderDone = [];
    private VkImage depthImage;
    private VkDeviceMemory depthMemory;
    private VkImageView depthView;
    private VkBuffer readback;
    private VkDeviceMemory readbackMemory;
    private nint readbackMapped;
    private bool stale;

    private GpuMesh? mesh;
    private GpuMesh? pilotRover;
    private GpuMesh? pilotHelicopter;

    public void SetPilotRobots(Vertex[] rover, Vertex[] helicopter)
    {
        pilotRover = rover.Length == 0 ? null : Upload(rover);
        pilotHelicopter = helicopter.Length == 0 ? null : Upload(helicopter);
    }

    public void SetPilotHelicopter(Vertex[] geometry)
    {
        sampledFlight = null; // Legacy static/capture geometry supersedes the instanced flight.
        device.WaitIdle(); // Capture prototype only; not for timing or production animation.
        Destroy(pilotHelicopter);
        pilotHelicopter = geometry.Length == 0 ? null : Upload(geometry);
    }
    private readonly List<GpuMesh> neighbors = [];
    private GpuMesh? distant;
    private GpuMesh? overlay;
    private GpuMesh? daySky;
    private int? skySample;
    private const string DaySkyExperimentVariable = "PLANETARY_SKY_STUDY";
    private static readonly bool DaySkyEnabled = Environment.GetEnvironmentVariable(DaySkyExperimentVariable) == "1" || AtmosphereEnabled;
    private int frame;
    private RockIndirectGpu? rockIndirect;
    private RockIndirectPlan? rockIndirectPlan;
    private int rockIndirectSlot=-1;
    private bool reportedRockIndirect;



    public VulkanRenderer(GlfwWindow window, TerrainShaders shaders, VkSampleCountFlags samples = SceneMultisampling.Off, WeatherMotion? weatherMotion = null)
    {
        sceneSamples = samples;
        hdrEnabled=HdrComposite.Parse(Environment.GetEnvironmentVariable(HdrComposite.Variable),Environment.GetEnvironmentVariable(HdrComposite.ClearVariable),samples);
        var glfwExtensions = Glfw.GetRequiredInstanceExtensions(out var extensionCount);
        var extensions = new HashSet<string>();
        for (var i = 0; i < extensionCount; i++)
        {
            extensions.Add(Marshal.PtrToStringUTF8((nint)glfwExtensions[i])!);
        }

        int? loaderVersion=null;
        try
        {
            int rawLoader=0;
            Vulkan.EnumerateInstanceVersion(&rawLoader);
            if(rawLoader!=0)loaderVersion=rawLoader;
        }
        catch(Exception e) when(e is EntryPointNotFoundException or VkResultError) { /* unavailable loader query: preserve previous request */ }
        var api=VulkanApiPolicy.Select(loaderVersion,Environment.GetEnvironmentVariable(VulkanApiPolicy.Variable));
        Console.WriteLine($"VULKAN API loader {api.LoaderText}; requested {api.RequestedText} ({api.Reason})");
        instance = Vulkan.CreateInstance(new Instance.CreateInfo
        {
            AppInfo = new VkApplicationInfo { ApiVersion = api.Requested },
            EnabledExtensions = extensions,
            EnabledLayers = [],
        });
        if (Glfw.CreateWindowSurface(instance.VkHandle, window, out var rawSurface) != 0)
        {
            throw new InvalidOperationException("No window surface");
        }

        surface = new VkSurfaceKHR((nint)rawSurface);
        (physical, var family) = PickGpu(instance, surface);
        var gpuProperties=physical.GetProperties();
        Console.WriteLine($"GPU type {gpuProperties.DeviceType}; Vulkan physical device {VulkanApiPolicy.Version.Decode(gpuProperties.ApiVersion)}; effective core API {VulkanApiPolicy.Effective(api,gpuProperties.ApiVersion)}");
        var rockMode=RockIndirectPlan.Parse(Environment.GetEnvironmentVariable(RockIndirectPlan.Variable));
        if (MultisamplingRefusal(physical, samples, hdrEnabled ? HdrComposite.Format : ColorFormat) is { } refusal)
        {
            instance.DestroySurfaceKHR(surface, null);
            instance.Dispose();
            throw new MultisamplingUnsupportedException(refusal);
        }

        if(hdrEnabled&&((FormatSamples(physical,HdrComposite.Format,HdrComposite.ColorUsage)&SceneMultisampling.Off)==0||
            !physical.GetFormatProperties(HdrComposite.Format).OptimalTilingFeatures.HasFlag(HdrComposite.RequiredFeatures)))
        {
            instance.DestroySurfaceKHR(surface,null);
            instance.Dispose();
            throw new HdrCompositeUnsupportedException("RGBA16F sampled color attachment with blending unsupported on selected GPU.");
        }
        if (Multisampled) Console.WriteLine($"MSAA on: {(int)samples} samples in the window's pass, averaged into its image; one in the shadow map.");

        var supported=physical.GetFeatures();
        int rockCapacity=0;
        bool indirectSupported=false;
        if(rockMode!=RockIndirectPlan.Mode.Off&&supported.MultiDrawIndirect)
        {
            rockCapacity=RockIndirectPlan.Capacity(gpuProperties.Limits.MaxDrawIndirectCount);
            if(rockCapacity>1)
            {
                var queueFamilies=new VkQueueFamilyProperties[physical.GetQueueFamilyProperties_Count()];
                physical.GetQueueFamilyProperties_Write(queueFamilies);
                indirectSupported=queueFamilies[family].QueueFlags.HasFlag(VkQueueFlags.ComputeBit);
            }
        }
        var features = new VkPhysicalDeviceFeatures { FillModeNonSolid = supported.FillModeNonSolid,MultiDrawIndirect=indirectSupported };
        Console.WriteLine(indirectSupported?"VULKAN optional multiDrawIndirect enabled for rock culling; no DLAA/DLSS enabled.":"VULKAN features unchanged: swapchain + supported FillModeNonSolid; no new 1.4 feature chain or DLAA/DLSS enabled.");
        var priority = 1.0f;
        var queueInfo = new VkDeviceQueueCreateInfo { QueueFamilyIndex = family, QueueCount = 1, QueuePriorities = &priority };
        device = physical.CreateDevice(new Device.CreateInfo
        {
            Extensions = ["VK_KHR_swapchain"],
            Features = &features,
            QueueCreateInfos = new ReadOnlySpan<VkDeviceQueueCreateInfo>(&queueInfo, 1),
        });
        queue = device.GetQueue(family, 0);
        InitializePipelineCache();

        // Captures write BGRA bytes as they are, so the window must offer that format.
        var formats = new VkSurfaceFormatKHR[physical.GetSurfaceFormatsKHR_Count(surface)];
        physical.GetSurfaceFormatsKHR_Write(surface, formats);
        if (!formats.Any(f => f.Format == ColorFormat && f.ColorSpace == VkColorSpaceKHR.SRGBNonlinearKHR))
        {
            throw new NotSupportedException("The window offers no sRGB BGRA format");
        }

        renderPass = hdrEnabled?CreateHdrScenePass(device,samples):CreateRenderPass(device, samples);
        InitializeHdrComposite();
        CreateSwapchain(physical.GetSurfaceCapabilitiesKHR(surface));

        // The shadow map: what the sun sees, as depths. Beyond its edge everything is lit.
        shadowPass = CreateShadowPass(device);
        shadowImage = device.CreateImage(DepthImage(shadowSize, shadowSize, VkImageUsageFlags.SampledBit), null);
        shadowMemory = device.AllocateMemory(physical, shadowImage, VkMemoryPropertyFlags.DeviceLocalBit, null);
        device.BindImageMemory(shadowImage, shadowMemory, ByteSize.Zero);
        shadowView = device.CreateImageView(View(shadowImage, DepthFormat, VkImageAspectFlags.DepthBit), null);
        var shadowAttachment = shadowView;
        shadowFramebuffer = device.CreateFramebuffer(new VkFramebufferCreateInfo
        {
            RenderPass = shadowPass,
            AttachmentCount = 1,
            Attachments = &shadowAttachment,
            Width = shadowSize,
            Height = shadowSize,
            Layers = 1,
        }, null);
        shadowSampler = device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter = VkFilter.Linear,
            MinFilter = VkFilter.Linear,
            AddressModeU = VkSamplerAddressMode.ClampToBorder,
            AddressModeV = VkSamplerAddressMode.ClampToBorder,
            AddressModeW = VkSamplerAddressMode.ClampToBorder,
            BorderColor = VkBorderColor.FloatOpaqueWhite,
            CompareEnable = true,
            CompareOp = VkCompareOp.LessOrEqual,
            MaxAnisotropy = 1f,
        }, null);
        shadowSetLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings = [new VkDescriptorSetLayoutBinding { Binding = TerrainShaderBindings.ShadowBinding, DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = VkShaderStageFlags.FragmentBit }],
        }, null);
        descriptorPool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets = 1,
            PoolSizes = [new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1 }],
        }, null);
        shadowSet = device.AllocateDescriptorSet(descriptorPool, shadowSetLayout);
        var shadowInfo = new VkDescriptorImageInfo { Sampler = shadowSampler, ImageView = shadowView, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal };
        device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = shadowSet, DstBinding = TerrainShaderBindings.ShadowBinding, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &shadowInfo }], []);

        shadowModule = Shader(device, shaders.Shadow);
        vertexModule = Shader(device, shaders.Vertex);
        fragmentModule = Shader(device, PilotLookEnabled ? CompilePilotLook() : shaders.Fragment);
        weather = weatherMotion;
        var pushRange = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,
            Offset = ByteSize.Zero,
            Size = ByteSize.Of<TerrainPush>(),
        };
        layout = device.CreatePipelineLayout([shadowSetLayout], [pushRange], null);
        airlessPipeline = Pipeline(device, layout, renderPass, vertexModule, fragmentModule);
        pipeline = airlessPipeline;
        if (AtmosphereEnabled)
        {
            var air = Shader(device, CompilePilotLook(atmosphere: true));
            try { pipeline = Pipeline(device, layout, renderPass, vertexModule, air); }
            finally { device.DestroyShaderModule(air, null); }
            Console.WriteLine("ATMOSPHERE on: dust haze and glow around the sun at Jezero, none on the moons; assumed amounts, not measured.");
            if (CloudSky is { } sky)
            {
                var cloudy = Shader(device, CompilePilotLook(atmosphere: true, cloudSky: weather is not null && sky == PilotShaderSources.CloudySky ? PilotShaderSources.MovingCloudySky : sky));
                try { cloudSkyPipeline = Pipeline(device, layout, renderPass, vertexModule, cloudy); }
                finally { device.DestroyShaderModule(cloudy, null); }
                Console.WriteLine($"MARS CLOUDS on ({sky}): a thin ice sheet at an assumed 45 km, seeded, {(weather is null ? "still" : "illustrative motion")}; not observed weather.");
            }
        }
        else if (CloudSky is not null) Console.WriteLine("MARS CLOUDS off: they need PLANETARY_ATMOSPHERE=1.");
        wirePipeline = features.FillModeNonSolid ? Pipeline(device, layout, renderPass, vertexModule, fragmentModule, VkPolygonMode.Line) : null;
        shadowPipeline = Pipeline(device, layout, shadowPass, shadowModule, fragment: null);
        InitializeHdrHud(shaders);
        InitializeTvBackplates();

        for (var i = 0; i < FramesInFlight; i++)
        {
            pools[i] = device.CreateCommandPool(new VkCommandPoolCreateInfo { QueueFamilyIndex = family }, null);
            commands[i] = device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool = pools[i], Level = VkCommandBufferLevel.Primary });
            fences[i] = device.CreateFence(new VkFenceCreateInfo { Flags = VkFenceCreateFlags.SignaledBit }, null);
            acquired[i] = device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
        }
        if(indirectSupported)
        {
            try{rockIndirect=new RockIndirectGpu(device,physical,FramesInFlight,rockCapacity,rockMode==RockIndirectPlan.Mode.Verify);}
            catch(Exception e) when(e is InvalidDataException or VkResultError or NotSupportedException or IOException)
            {Console.WriteLine("ROCK INDIRECT FALLBACK: "+e.Message);}
        }
        else if(rockMode!=RockIndirectPlan.Mode.Off)Console.WriteLine("ROCK INDIRECT UNAVAILABLE: selected graphics/present queue or multiDrawIndirect capability missing; direct draws retained.");
    }

    /// <summary>The size of the frames drawn, in pixels.</summary>
    public (int Width, int Height) Size => (extent.Width, extent.Height);

    /// <summary>How many times the window was resized or restored. It tells a caller when to report a new size.</summary>
    public int Rebuilds { get; private set; }

    /// <summary>Whether things cast shadows. Without them the sun still shades every slope the same way.</summary>
    public bool Shadows { get; set; } = true;

    /// <summary>Linear multiplier for the rock material (PLANETARY_ROCK_LOOK=1), from the next frame on. 1 changes nothing.</summary>
    public float RockToneGain { get; set; } = 1f;

    /// <summary>
    /// Draws the triangles' edges only, to tell a gap in the ground from dark ground. GPUs that can't do it ignore it.
    /// </summary>
    public bool Wireframe { get; set => field = value && wirePipeline is not null; }

    /// <summary>
    /// Whether the window can be drawn to. Resizing or minimizing it invalidates the swapchain, which is rebuilt here
    /// at the window's size, once it has one.
    /// </summary>
    public bool Ready()
    {
        var caps = physical.GetSurfaceCapabilitiesKHR(surface);
        if (caps.CurrentExtent.Width == 0 || caps.CurrentExtent.Height == 0)
        {
            stale = true; // minimized: the old swapchain may not survive it
            return false;
        }

        if (stale || caps.CurrentExtent.Width != extent.Width || caps.CurrentExtent.Height != extent.Height)
        {
            ValidateHdrExtent(caps.CurrentExtent); // refuse a resize before destroying the last valid swapchain
            device.WaitIdle();
            DestroySwapchain();
            CreateSwapchain(caps);
            stale = false;
            Rebuilds++;
        }

        return true;
    }

    /// <summary>Replaces the mesh, once the GPU is done with the old one.</summary>
    public void SetMesh(StageMesh stageMesh)
    {
        device.WaitIdle();
        Destroy(mesh);
        mesh = null;
        // Validate original authored ranges before HDR replaces screen labels by degenerate geometry.
        var nextIndirectPlan=rockIndirect is null?null:RockIndirectPlan.Create(stageMesh,rockIndirect.Capacity);
        if(hdrEnabled)
        {
            Destroy(hdrStageLabels);hdrStageLabels=null;
            var separated=HdrComposite.SeparateLabels(stageMesh);
            stageMesh=separated.World;
            if(separated.Labels.Length>0)hdrStageLabels=Upload(separated.Labels);
        }
        mesh = Upload(stageMesh);
        rockIndirectPlan=nextIndirectPlan;
        if(rockIndirect is not null&&rockIndirectPlan is null)Console.WriteLine("ROCK INDIRECT FALLBACK: no supported rock LOD groups; direct draws retained.");
    }

    // The whole mesh, or if it has finer levels, those the last update chose.
    private static void Draw(CommandBuffer cb, GpuMesh part)
    {
        cb.BindVertexBuffer(0, part.Buffer);
        if (part.Lod is not { } lod)
        {
            cb.Draw(part.Count, 1, 0, 0);
            return;
        }

        foreach (var range in lod.Draws)
        {
            cb.Draw(range.Count, 1, range.First, 0);
        }
    }

    /// <summary>Uploads a stage's mesh. The levels it draws start afresh and belong to this copy alone.</summary>
    private GpuMesh Upload(StageMesh stageMesh) => Upload(stageMesh.Vertices.AsSpan()) with { Lod = PebbleLod.For(stageMesh), Painted = stageMesh.Painted };

    /// <summary>
    /// Copies a mesh to memory the GPU can read, without drawing it. Any thread may call it while frames are drawn:
    /// it uses no queue or command buffer, and nothing else knows the new buffer yet.
    /// </summary>
    public GpuMesh Upload(ReadOnlySpan<Vertex> vertices)
    {
        if (vertices.Length == 0)
            throw new ArgumentException("A vertex buffer needs at least one vertex.", nameof(vertices));

        var size = new ByteSize(checked((nuint)vertices.Length * (nuint)sizeof(Vertex)));
        CardStep?.Invoke("vertex buffer");
        var buffer = device.CreateBuffer(new VkBufferCreateInfo { Size = size, Usage = VkBufferUsageFlags.VertexBufferBit, SharingMode = VkSharingMode.Exclusive }, null);
        VkDeviceMemory? memory = null;
        try
        {
            CardStep?.Invoke("vertex memory");
            var allocation = AllocateForVertices(buffer);
            memory = allocation;
            device.BindBufferMemory(buffer, allocation, memoryOffset: ByteSize.Zero);
            var mapped = device.MapMemory<Vertex>(new MapInfo(allocation) { Region = new MapRegion { Size = size } });
            try
            {
                vertices.CopyTo(new Span<Vertex>((Vertex*)mapped, vertices.Length));
            }
            finally
            {
                device.UnmapMemory(allocation);
            }

            return new GpuMesh(buffer, allocation, vertices.Length);
        }
        catch
        {
            // No command buffer or queue has seen this resource, so it can be rolled back immediately.
            device.DestroyBuffer(buffer, null);
            if (memory is { } allocated)
                device.FreeMemory(allocated, null);
            throw;
        }
    }

    /// <summary>
    /// The GPU's own memory if the app can write to it. Otherwise the computer's, which the GPU then reads across the
    /// bus for every frame.
    /// </summary>
    private VkDeviceMemory AllocateForVertices(VkBuffer buffer)
    {
        const VkMemoryPropertyFlags writable = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit;
        const VkMemoryPropertyFlags onGpu = writable | VkMemoryPropertyFlags.DeviceLocalBit;
        var kinds = physical.GetMemoryProperties();
        for (var i = 0; i < kinds.MemoryTypeCount; i++)
        {
            if ((kinds.MemoryTypes[i].PropertyFlags & onGpu) == onGpu)
            {
                try
                {
                    return device.AllocateMemory(physical, buffer, onGpu, null);
                }
                catch (VkResultError e) when (e.Result == VkResult.ErrorOutOfDeviceMemory)
                {
                    break; // without resizable BAR only a small part is writable, and it can be full
                }
            }
        }

        return device.AllocateMemory(physical, buffer, writable, null);
    }

    /// <summary>Draws an uploaded mesh from the next frame on, before the main mesh, which is left alone.</summary>
    public void AddNeighbor(GpuMesh uploaded) => neighbors.Add(uploaded);

    /// <summary>
    /// Draws distant scenery behind everything else, from the next frame on. It gets its own depth range, so that
    /// 20 km and 0.1 m both keep their precision; nothing near can be behind it.
    /// </summary>
    public void SetDistant(GpuMesh uploaded) => distant = distant is null ? uploaded : throw new InvalidOperationException("The distant terrain is already set");

    /// <summary>Label text drawn over everything, from the next frame on.</summary>
    public void SetOverlay(GpuMesh uploaded) => overlay = overlay is null ? uploaded : throw new InvalidOperationException("The overlay is already set");

    /// <summary>Releases an upload that was never handed to the draw loop.</summary>
    public void ReleaseUnusedNeighbor(GpuMesh? uploaded) => Destroy(uploaded);

    /// <summary>Draws and presents one frame, saving it as a PNG if a path is given.</summary>
    /// <param name="sunView">World to the sun's view: orthographic, x and y from -1 to 1, depth from 0 to 1.</param>
    /// <returns>False when the frame could not be drawn: see <see cref="Ready"/>.</returns>
    /// <param name="distantViewProjection">The same view with near and far planes for the distant terrain.</param>
    public bool DrawFrame(Matrix4x4 viewProjection, Matrix4x4 distantViewProjection, Matrix4x4 sunView, string? capturePath)
    {
        if (solarDisc is not null) SolarDisc.Direction(sunView); // refuses a light without direction before anything is recorded

        // A new palette is only uploaded when the sampled sun elevation changes.
        // Replace it before resetting this frame's fence, once prior draws finish.
        if (DaySkyEnabled && !Wireframe)
        {
            var awayFromSun = Vector3.Normalize(new Vector3(sunView.M13, sunView.M23, sunView.M33));
            var next = DaySkyGradient.Sample(-awayFromSun.Y);
            if (skySample != next)
            {
                var replacement = Upload(DaySkyGradient.Vertices(next));
                device.WaitIdle();
                Destroy(daySky);
                daySky = replacement;
                skySample = next;
            }
        }

        if (visited is null) mesh?.Lod?.Update(viewProjection, extent.Height);
        var slot = frame % FramesInFlight;
        device.WaitForFences([fences[slot]], true, -1);
        rockIndirect?.VerifyCompleted(slot);
        var imageIndex = 0;
        if (IsOutOfDate(() => device.AcquireNextImageKHR(swapchain, -1, acquired[slot], default, out imageIndex)))
        {
            stale = true;
            return false;
        }

        PrepareMarsHud(slot);
        PrepareFictionalRobots(slot);
        PrepareFlightPose(slot); // fence above guarantees that this mapped slot is no longer in use.
        rockIndirectSlot=visited is null&&rockIndirect?.Prepare(slot,rockIndirectPlan,mesh?.Lod,viewProjection,Wireframe)>0?slot:-1;
        if(rockIndirectSlot>=0&&!reportedRockIndirect){Console.WriteLine("ROCK INDIRECT: camera-only compute → indirect draw for existing rock LOD ranges; shadow draws unchanged.");reportedRockIndirect=true;}
        device.ResetFences([fences[slot]]);
        device.ResetCommandPool(pools[slot], VkCommandPoolResetFlags.None);

        var cb = commands[slot];
        cb.Begin(new VkCommandBufferBeginInfo { Flags = VkCommandBufferUsageFlags.OneTimeSubmitBit });
        BeginStamps(cb, slot);
        if(rockIndirectSlot>=0)rockIndirect!.Record(cb,slot);
        var push = new TerrainPush(
            viewProjection,
            new Vector4(sunView.M11, sunView.M21, sunView.M31, sunView.M41),
            new Vector4(sunView.M12, sunView.M22, sunView.M32, sunView.M42),
            new Vector4(sunView.M13, sunView.M23, sunView.M33, sunView.M43),
            new Vector2(extent.Width, extent.Height),
            RockToneGain);
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));

        var shadowExtent = new VkExtent2D { Width = shadowSize, Height = shadowSize };
        var shadowClear = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } };
        cb.BeginRenderPass(new VkRenderPassBeginInfo
        {
            RenderPass = shadowPass,
            Framebuffer = shadowFramebuffer,
            RenderArea = new VkRect2D { Extent = shadowExtent },
            ClearValueCount = 1,
            ClearValues = &shadowClear,
        }, VkSubpassContents.Inline);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, shadowPipeline);
        SetArea(cb, shadowExtent);
        if (Shadows)
        {
            DrawMeshes(cb, push);
        }

        cb.EndRenderPass();
        DrawCloseShadow(cb, push);
        Stamp(cb, 1);

        var clears = stackalloc VkClearValue[2];
        clears[0] = new VkClearValue { Color = new VkClearColorValue { Float32 = moonDestination is not null ? new float4(.001f,.001f,.002f,1f) : new float4(0.015f, 0.018f, 0.03f, 1f) } };
        clears[1] = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } };
        cb.BeginRenderPass(new VkRenderPassBeginInfo
        {
            RenderPass = renderPass,
            Framebuffer = hdrEnabled?hdrTargets[slot].Framebuffer:framebuffers[imageIndex],
            RenderArea = new VkRect2D { Extent = extent },
            ClearValueCount = 2,
            ClearValues = clears,
        }, VkSubpassContents.Inline);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, Wireframe ? wirePipeline!.Value : moonDestination is null ? pipeline : airlessPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, layout, TerrainShaderBindings.ShadowSet, [shadowSet], []);
        SetArea(cb, extent);
        if (DrawPlace(cb, push, distantViewProjection, slot, imageIndex)) goto drawn;
        if (moonDestination is null && daySky is not null && !Wireframe)
        {
            // Reuse the existing unlit screen-space vertex path, in normalized rather than pixel coordinates.
            var skyPush = new TerrainPush(push.ViewProjection,push.LightX,push.LightY,push.LightDepth,Vector2.One);
            if (weather is not null && cloudSkyPipeline is not null)
            {
                // The sky pass does not need the sun-view translation. Its two spare scalars carry only cloud advection.
                var drift = weather.CloudOffset(weatherSceneSecond);
                skyPush = new TerrainPush(push.ViewProjection,push.LightX with { W = drift.X },push.LightY with { W = drift.Y },push.LightDepth,Vector2.One);
            }
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&skyPush, sizeof(TerrainPush)));
            cb.BindVertexBuffer(0, daySky.Buffer);
            if (cloudsVisible && cloudSkyPipeline is { } cloudy) cb.BindPipeline(VkPipelineBindPoint.Graphics, cloudy);
            cb.Draw(daySky.Count, 1, 0, 0);
            if (cloudsVisible && cloudSkyPipeline is not null) cb.BindPipeline(VkPipelineBindPoint.Graphics, pipeline);
            cb.ClearAttachments(
                [new VkClearAttachment { AspectMask = VkImageAspectFlags.DepthBit, ClearValue = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } } }],
                [new VkClearRect { Rect = new VkRect2D { Extent = extent }, LayerCount = 1 }]);
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        }
        DrawSpaceSky(cb,push,mars:false);
        DrawSolarDisc(cb);
        DrawSpaceSky(cb,push,mars:true);
        if (moonDestination is null) DrawMoonSky(cb,push);
        if (moonDestination is null && distant is not null)
        {
            // Distant terrain first with its own depth range, then a fresh depth for everything near.
            var far = new TerrainPush(distantViewProjection,push.LightX,push.LightY,push.LightDepth,push.Viewport);
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&far, sizeof(TerrainPush)));
            if (!DrawSiteGround(cb, far, distant))
            {
                cb.BindVertexBuffer(0, distant.Buffer);
                cb.Draw(distant.Count, 1, 0, 0);
            }
            cb.ClearAttachments(
                [new VkClearAttachment { AspectMask = VkImageAspectFlags.DepthBit, ClearValue = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } } }],
                [new VkClearRect { Rect = new VkRect2D { Extent = extent }, LayerCount = 1 }]);
            cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(TerrainPush)));
        }

        // Labels and map share one depth and the first drawn stays: the open catalogue map goes first, the scene's notice behind it. HDR already does so.
        if(JezeroPlaces.Enabled&&LocationMapOpen&&!hdrEnabled&&moonDestination is null)DrawMarsHud(cb);
        DrawMeshes(cb, push, sceneColor: true);
        if (moonDestination is null && materialHelicopter is not null && !Wireframe && (sampledFlight is null || flightMaterialParts is null))
        {
            DrawMaterialHelicopter(cb,push);
            cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
            cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
                new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        }
        DrawDustDevil(cb,push);
        BeginHdrDisplay(cb,slot,imageIndex,push);
        DrawPlaceMenu(cb);
        if(LocationMapOpen) DrawMarsHud(cb); // opaque map in front of world labels
        if(hdrEnabled&&hdrStageLabels is {} labels)Draw(cb,labels);
        if ((exploreHud ?? (moonDestination is null && tvHudVertices.Length==0 ? robotHud ?? overlay : null)) is { } visibleOverlay)
        {
            cb.BindVertexBuffer(0, visibleOverlay.Buffer);
            cb.Draw(visibleOverlay.Count, 1, 0, 0);
        }
        if(!LocationMapOpen) DrawMarsHud(cb);
        DrawFictionalRobotNotice(cb);
        DrawTelescopeOverlay(cb);
        drawn:
        DrawCircuitVeil(cb);
        cb.EndRenderPass();
        Stamp(cb, 2);
        if (capturePath is not null)
        {
            cb.PipelineBarrier(VkPipelineStageFlags.ColorAttachmentOutputBit, VkPipelineStageFlags.TransferBit, VkDependencyFlags.None, [], [],
                [Barrier(images[imageIndex], VkImageLayout.PresentSrcKHR, VkImageLayout.TransferSrcOptimal, VkAccessFlags.ColorAttachmentWriteBit, VkAccessFlags.TransferReadBit)]);
            cb.CopyImageToBuffer(images[imageIndex], VkImageLayout.TransferSrcOptimal, readback,
                [new VkBufferImageCopy { ImageSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, LayerCount = 1 }, ImageExtent = new VkExtent3D { Width = extent.Width, Height = extent.Height, Depth = 1 } }]);
            cb.PipelineBarrier(VkPipelineStageFlags.TransferBit, VkPipelineStageFlags.BottomOfPipeBit, VkDependencyFlags.None, [], [],
                [Barrier(images[imageIndex], VkImageLayout.TransferSrcOptimal, VkImageLayout.PresentSrcKHR, default, default)]);
        }

        cb.End();

        var waitStage = VkPipelineStageFlags.ColorAttachmentOutputBit;
        var commandHandle = cb.Handle;
        var waitSemaphore = acquired[slot];
        var signalSemaphore = renderDone[imageIndex];
        queue.Submit(
            [
                new VkSubmitInfo
                {
                    WaitSemaphoreCount = 1,
                    WaitSemaphores = &waitSemaphore,
                    WaitDstStageMask = &waitStage,
                    CommandBufferCount = 1,
                    CommandBuffers = &commandHandle,
                    SignalSemaphoreCount = 1,
                    SignalSemaphores = &signalSemaphore,
                },
            ],
            fences[slot]);
        if(rockIndirectSlot>=0)rockIndirect!.Submitted(slot);
        RecordVisualSubmit(capturePath is not null);
        var presentedSwapchain = swapchain;
        var presentIndex = imageIndex;
        var presentInfo = new VkPresentInfoKHR
        {
            WaitSemaphoreCount = 1,
            WaitSemaphores = &signalSemaphore,
            SwapchainCount = 1,
            Swapchains = &presentedSwapchain,
            ImageIndices = &presentIndex,
        };
        stale = IsOutOfDate(() => queue.PresentKHR(presentInfo));
        frame++;
        if (!stale) ReportPipelineCacheFirstFrame();

        if (capturePath is not null)
        {
            device.WaitIdle();
            rockIndirect?.VerifyCompleted(slot);
            Png.Save(capturePath, new ReadOnlySpan<byte>((byte*)readbackMapped, extent.Width * extent.Height * 4), extent.Width, extent.Height);
        }

        return true;
    }

    private void DrawMeshes(CommandBuffer cb, TerrainPush push, bool sceneColor=false)
    {
        if (DrawPlaceShadows(cb) || DrawMoonDestination(cb,sceneColor))return;
        foreach (var part in neighbors.Append(mesh!).Append(pilotRover).Append(sampledFlight is not null || sceneColor && materialHelicopter is not null && !Wireframe ? null : pilotHelicopter))
        {
            if (part is null) continue;
            if (sceneColor && (DrawSiteGround(cb,push,part) || (ReferenceEquals(part,mesh) && DrawTexturedTerrain(cb,push)))) continue;
            if (ReferenceEquals(part,pilotRover)) DrawRover(cb,part,push,sceneColor);
            else if(sceneColor&&ReferenceEquals(part,mesh)&&TryDrawRockIndirect(cb,part))continue;
            else Draw(cb, part);
        }
        if (!sceneColor && siteStones is not null) Draw(cb,siteStones); // their shadows
        DrawFictionalRobots(cb,sceneColor);
        DrawFlightParts(cb, sceneColor, push);
        DrawMonocycle(cb,push,sceneColor);
    }

    private bool TryDrawRockIndirect(CommandBuffer cb,GpuMesh part)=>rockIndirectSlot>=0&&ReferenceEquals(part,mesh)&&rockIndirect!.Draw(cb,rockIndirectSlot,part.Buffer);

    private static void SetArea(CommandBuffer cb, VkExtent2D area)
    {
        cb.SetViewport(firstViewport: 0, [new VkViewport { Width = area.Width, Height = area.Height, MinDepth = 0f, MaxDepth = 1f }]);
        cb.SetScissor(firstScissor: 0, [new VkRect2D { Extent = area }]);
    }

    /// <summary>Destroys everything in reverse order of creation.</summary>
    public void Dispose()
    {
        device.WaitIdle();
        rockIndirect?.Dispose();
        SaveStamps();
        visualTiming?.Dispose();
        Destroy(mesh);
        neighbors.ForEach(Destroy);
        DestroySiteBricks();
        DestroyLocalTerrainMaterial();
        DestroyMaterialPilot();
        DestroyRoverWheelMaterials();
        DestroyRoverBodyMaterials();
        DestroyRoverMetalMaterials();
        DestroyMoonSky();
        DestroyDustDevil();
        DestroySolarDisc();
        DestroyMoonDestinations();
        DestroySpaceSky();
        DestroyExploreWheel();
        DestroyMarsHud();
        DestroyFictionalRobots();
        DestroyRobotHud();
        Destroy(pilotRover);
        DestroyFlightParts();
        DestroyRolledWheels();
        DestroyMonocycle();
        Destroy(pilotHelicopter);
        Destroy(distant);
        DestroyTelescopeOverlay();
        Destroy(overlay);
        Destroy(daySky);
        for (var i = 0; i < FramesInFlight; i++)
        {
            device.DestroySemaphore(acquired[i], null);
            device.DestroyFence(fences[i], null);
            device.DestroyCommandPool(pools[i], null);
        }

        device.DestroyPipeline(shadowPipeline, null);
        device.DestroyPipeline(pipeline, null);
        if (AtmosphereEnabled) device.DestroyPipeline(airlessPipeline, null);
        if (cloudSkyPipeline is { } cloudy) device.DestroyPipeline(cloudy, null);
        if (wirePipeline is { } wires)
        {
            device.DestroyPipeline(wires, null);
        }

        if(hdrEnabled){DestroySwapchain();DestroyHdrComposite();}
        device.DestroyPipelineLayout(layout, null);
        device.DestroyShaderModule(vertexModule, null);
        device.DestroyShaderModule(fragmentModule, null);
        device.DestroyShaderModule(shadowModule, null);
        descriptorPool.Dispose();
        shadowSetLayout.Dispose();
        device.DestroySampler(shadowSampler, null);
        device.DestroyFramebuffer(shadowFramebuffer, null);
        device.DestroyImageView(shadowView, null);
        device.DestroyImage(shadowImage, null);
        device.FreeMemory(shadowMemory, null);
        device.DestroyRenderPass(shadowPass, null);
        if(!hdrEnabled)DestroySwapchain();
        device.DestroyRenderPass(renderPass, null);
        DisposePipelineCache();
        device.Dispose();
        instance.DestroySurfaceKHR(surface, null);
        instance.Dispose();
    }

    /// <summary>The window's images with what each needs, the depth buffer and the capture buffer.</summary>
    private void CreateSwapchain(VkSurfaceCapabilitiesKHR caps)
    {
        ValidateHdrExtent(caps.CurrentExtent);
        extent = caps.CurrentExtent;
        var imageCount = Math.Max(caps.MinImageCount, 3);
        if (caps.MaxImageCount != 0)
        {
            imageCount = Math.Min(imageCount, caps.MaxImageCount);
        }

        swapchain = device.CreateSwapchainKHR(new VkSwapchainCreateInfoKHR
        {
            Surface = surface,
            MinImageCount = imageCount,
            ImageFormat = ColorFormat,
            ImageColorSpace = VkColorSpaceKHR.SRGBNonlinearKHR,
            ImageExtent = extent,
            ImageArrayLayers = 1,
            ImageUsage = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.TransferSrcBit,
            ImageSharingMode = VkSharingMode.Exclusive,
            PreTransform = caps.CurrentTransform,
            CompositeAlpha = VkCompositeAlphaFlagsKHR.OpaqueBitKHR,
            PresentMode = VkPresentModeKHR.FifoKHR,
            Clipped = true,
        }, null);
        images = new VkImage[device.GetSwapchainImagesKHR_Count(swapchain)];
        device.GetSwapchainImagesKHR_Write(swapchain, images);

        CreateSceneColor();
        depthImage = device.CreateImage(DepthImage(extent.Width, extent.Height) with { Samples = WindowMultisampled ? sceneSamples : SceneMultisampling.Off }, null);
        depthMemory = device.AllocateMemory(physical, depthImage, VkMemoryPropertyFlags.DeviceLocalBit, null);
        device.BindImageMemory(depthImage, depthMemory, ByteSize.Zero);
        depthView = device.CreateImageView(View(depthImage, DepthFormat, VkImageAspectFlags.DepthBit), null);

        views = new VkImageView[images.Length];
        framebuffers = new VkFramebuffer[images.Length];
        renderDone = new VkSemaphore[images.Length];
        var attached = stackalloc VkImageView[] { default, depthView, default }; // in the order of the pass's attachments
        for (var i = 0; i < images.Length; i++)
        {
            views[i] = device.CreateImageView(View(images[i], ColorFormat, VkImageAspectFlags.ColorBit), null);
            attached[0] = WindowMultisampled ? sceneColorView : views[i];
            attached[2] = views[i]; // read only when multisampled
            framebuffers[i] = device.CreateFramebuffer(new VkFramebufferCreateInfo
            {
                RenderPass = DisplayPass,
                AttachmentCount = WindowMultisampled ? 3 : 2,
                Attachments = attached,
                Width = extent.Width,
                Height = extent.Height,
                Layers = 1,
            }, null);
            renderDone[i] = device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
        }

        CreateHdrTargets();
        var readbackSize = new ByteSize((nuint)(extent.Width * extent.Height * 4));
        readback = device.CreateBuffer(new VkBufferCreateInfo { Size = readbackSize, Usage = VkBufferUsageFlags.TransferDstBit, SharingMode = VkSharingMode.Exclusive }, null);
        readbackMemory = device.AllocateMemory(physical, readback, VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit, null);
        device.BindBufferMemory(readback, readbackMemory, memoryOffset: ByteSize.Zero);
        readbackMapped = (nint)(byte*)device.MapMemory<byte>(new MapInfo(readbackMemory) { Region = new MapRegion { Size = readbackSize } });
    }

    private void DestroySwapchain()
    {
        for (var i = 0; i < images.Length; i++)
        {
            device.DestroySemaphore(renderDone[i], null);
            device.DestroyFramebuffer(framebuffers[i], null);
            device.DestroyImageView(views[i], null);
        }

        DestroyHdrTargets();
        device.UnmapMemory(readbackMemory);
        device.DestroyBuffer(readback, null);
        device.FreeMemory(readbackMemory, null);
        device.DestroyImageView(depthView, null);
        device.DestroyImage(depthImage, null);
        device.FreeMemory(depthMemory, null);
        DestroySceneColor();
        device.DestroySwapchainKHR(swapchain, null);
    }

    /// <summary>The bindings report an out-of-date swapchain as a result or as an exception.</summary>
    private static bool IsOutOfDate(Func<VkResult> call)
    {
        try
        {
            return call() == VkResult.ErrorOutOfDateKHR;
        }
        catch (VkResultError e) when (e.Result == VkResult.ErrorOutOfDateKHR)
        {
            return true;
        }
    }

    private void Destroy(GpuMesh? old)
    {
        if (old is not null)
        {
            device.DestroyBuffer(old.Buffer, null);
            device.FreeMemory(old.Memory, null);
        }
    }

    /// <summary>A mesh in memory the GPU can read. The renderer frees it once it is drawn.</summary>
    internal sealed record GpuMesh(VkBuffer Buffer, VkDeviceMemory Memory, int Count, PebbleLod? Lod = null, int? Painted = null, int Dunes = 0);

    /// <summary>The first GPU, discrete ones first, with a queue family that draws and presents to the window.</summary>
    private static (PhysicalDevice Gpu, int Family) PickGpu(Instance instance, VkSurfaceKHR surface)
    {
        foreach (var gpu in instance.PhysicalDevices.OrderBy(p => p.GetProperties().DeviceType == VkPhysicalDeviceType.DiscreteGpu ? 0 : 1))
        {
            var families = new VkQueueFamilyProperties[gpu.GetQueueFamilyProperties_Count()];
            gpu.GetQueueFamilyProperties_Write(families);
            for (var i = 0; i < families.Length; i++)
            {
                if (families[i].QueueFlags.HasFlag(VkQueueFlags.GraphicsBit) && gpu.GetSurfaceSupportKHR(i, surface))
                {
                    return (gpu, i);
                }
            }
        }

        throw new NotSupportedException("No GPU can draw and present to this window");
    }

    private static VkImageCreateInfo DepthImage(int width, int height, VkImageUsageFlags extraUsage = default) => new()
    {
        ImageType = VkImageType._2D,
        Format = DepthFormat,
        Extent = new VkExtent3D { Width = width, Height = height, Depth = 1 },
        MipLevels = 1,
        ArrayLayers = 1,
        Samples = VkSampleCountFlags._1Bit,
        Tiling = VkImageTiling.Optimal,
        Usage = VkImageUsageFlags.DepthStencilAttachmentBit | extraUsage,
        SharingMode = VkSharingMode.Exclusive,
        InitialLayout = VkImageLayout.Undefined,
    };

    /// <summary>Depth only, kept for the window's pass to read. It waits for the previous frame's reads.</summary>
    private static VkRenderPass CreateShadowPass(Device device)
    {
        var attachment = new VkAttachmentDescription
        {
            Format = DepthFormat,
            Samples = VkSampleCountFlags._1Bit,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            StencilLoadOp = VkAttachmentLoadOp.DontCare,
            StencilStoreOp = VkAttachmentStoreOp.DontCare,
            InitialLayout = VkImageLayout.Undefined,
            FinalLayout = VkImageLayout.DepthStencilReadOnlyOptimal,
        };
        var depthRef = new VkAttachmentReference { Attachment = 0, Layout = VkImageLayout.DepthStencilAttachmentOptimal };
        var subpass = new VkSubpassDescription { PipelineBindPoint = VkPipelineBindPoint.Graphics, DepthStencilAttachment = &depthRef };
        var dependencies = stackalloc VkSubpassDependency[]
        {
            new()
            {
                SrcSubpass = VK.SUBPASS_EXTERNAL,
                DstSubpass = 0,
                SrcStageMask = VkPipelineStageFlags.FragmentShaderBit | VkPipelineStageFlags.LateFragmentTestsBit,
                DstStageMask = VkPipelineStageFlags.EarlyFragmentTestsBit,
                SrcAccessMask = VkAccessFlags.DepthStencilAttachmentWriteBit,
                DstAccessMask = VkAccessFlags.DepthStencilAttachmentReadBit | VkAccessFlags.DepthStencilAttachmentWriteBit,
            },
            new()
            {
                SrcSubpass = 0,
                DstSubpass = VK.SUBPASS_EXTERNAL,
                SrcStageMask = VkPipelineStageFlags.LateFragmentTestsBit,
                DstStageMask = VkPipelineStageFlags.FragmentShaderBit,
                SrcAccessMask = VkAccessFlags.DepthStencilAttachmentWriteBit,
                DstAccessMask = VkAccessFlags.ShaderReadBit,
            },
        };
        return device.CreateRenderPass(new VkRenderPassCreateInfo
        {
            AttachmentCount = 1,
            Attachments = &attachment,
            SubpassCount = 1,
            Subpasses = &subpass,
            DependencyCount = 2,
            Dependencies = dependencies,
        }, null);
    }

    /// <summary>One subpass: colour to present, depth cleared and discarded. Several samples end averaged in the window's image.</summary>
    private static VkRenderPass CreateRenderPass(Device device, VkSampleCountFlags samples)
    {
        var attachments = SceneMultisampling.Attachments(ColorFormat, DepthFormat, samples);
        var resolveRef = new VkAttachmentReference { Attachment = 2, Layout = VkImageLayout.ColorAttachmentOptimal };
        var colorRef = new VkAttachmentReference { Attachment = 0, Layout = VkImageLayout.ColorAttachmentOptimal };
        var depthRef = new VkAttachmentReference { Attachment = 1, Layout = VkImageLayout.DepthStencilAttachmentOptimal };
        var subpass = new VkSubpassDescription
        {
            PipelineBindPoint = VkPipelineBindPoint.Graphics,
            ColorAttachmentCount = 1,
            ColorAttachments = &colorRef,
            ResolveAttachments = samples == SceneMultisampling.Off ? null : &resolveRef,
            DepthStencilAttachment = &depthRef,
        };
        var dependency = SceneMultisampling.Dependency(samples);
        fixed (VkAttachmentDescription* described = attachments)
        {
            return device.CreateRenderPass(new VkRenderPassCreateInfo
            {
                AttachmentCount = attachments.Length,
                Attachments = described,
                SubpassCount = 1,
                Subpasses = &subpass,
                DependencyCount = 1,
                Dependencies = &dependency,
            }, null);
        }
    }

    /// <summary>A colour image's layout change.</summary>
    private static VkImageMemoryBarrier Barrier(VkImage image, VkImageLayout from, VkImageLayout to, VkAccessFlags src, VkAccessFlags dst) => new()
    {
        SrcAccessMask = src,
        DstAccessMask = dst,
        OldLayout = from,
        NewLayout = to,
        SrcQueueFamilyIndex = VK.QUEUE_FAMILY_IGNORED,
        DstQueueFamilyIndex = VK.QUEUE_FAMILY_IGNORED,
        Image = image,
        SubresourceRange = new VkImageSubresourceRange { AspectMask = VkImageAspectFlags.ColorBit, LevelCount = 1, LayerCount = 1 },
    };

    private static VkImageViewCreateInfo View(VkImage image, VkFormat format, VkImageAspectFlags aspect) => new()
    {
        Image = image,
        ViewType = VkImageViewType._2D,
        Format = format,
        SubresourceRange = new VkImageSubresourceRange { AspectMask = aspect, LevelCount = 1, LayerCount = 1 },
    };

    private static VkShaderModule Shader(Device device, byte[] spirv)
    {
        fixed (byte* code = spirv)
        {
            return device.CreateShaderModule(new VkShaderModuleCreateInfo { CodeSize = (ByteSize64)(nuint)spirv.Length, Code = (int*)code }, null);
        }
    }

    /// <summary>
    /// A mesh pipeline uses its pass's sample count. Without a fragment shader it writes biased shadow depths at 1x.
    /// addLight adds light; veil also dims what is behind by its alpha. Neither writes depth.
    /// </summary>
    private VkPipeline Pipeline(Device device, VkPipelineLayout layout, VkRenderPass renderPass, VkShaderModule vertex, VkShaderModule? fragment, VkPolygonMode polygons = VkPolygonMode.Fill, bool addLight=false, bool veil=false, bool instancePose=false, bool fictionalSurface=false,bool vertexless=false,bool oneSample=false)
    {
        if(instancePose&&fictionalSurface||vertexless&&(instancePose||fictionalSurface))throw new ArgumentException("Exclusive vertex binding variants.");
        var entry = "main"u8;
        fixed (byte* entryName = entry)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[]
            {
                new() { Stage = VkShaderStageFlags.VertexBit, Module = vertex, Name = entryName },
                new() { Stage = VkShaderStageFlags.FragmentBit, Module = fragment ?? default, Name = entryName },
            };
            var bindings = stackalloc VkVertexInputBindingDescription[]
            {
                new() { Binding = 0, Stride = ByteSize.Of<Vertex>(), InputRate = VkVertexInputRate.Vertex },
                new() { Binding = 1, Stride = new ByteSize((nuint)(FlightPresentation.LeanEnabled?32:16)), InputRate = VkVertexInputRate.Instance },
            };
            var attributes = stackalloc VkVertexInputAttributeDescription[]
            {
                new() { Location = VertexLayout.PositionLocation, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = new ByteSize(VertexLayout.Position) },
                new() { Location = VertexLayout.NormalLocation, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = new ByteSize(VertexLayout.Normal) },
                new() { Location = VertexLayout.ColorLocation, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = new ByteSize(VertexLayout.Color) },
                new() { Location = VertexLayout.FlightPoseLocation, Binding = 1, Format = VkFormat.R32G32B32A32SFloat, Offset = ByteSize.Zero },
                new() { Location = VertexLayout.FlightLeanLocation, Binding = 1, Format = VkFormat.R32G32B32A32SFloat, Offset = new ByteSize(16) },
            };
            if(fictionalSurface)
            {
                bindings[1]=new(){Binding=1,Stride=ByteSize.Of<Vector3>(),InputRate=VkVertexInputRate.Vertex};
                attributes[3]=new(){Location=VertexLayout.FictionalSurfaceLocation,Binding=1,Format=VkFormat.R32G32B32SFloat,Offset=ByteSize.Zero};
            }
            var vertexInput = new VkPipelineVertexInputStateCreateInfo
            {
                VertexBindingDescriptionCount = vertexless?0:instancePose||fictionalSurface ? 2 : 1,
                VertexBindingDescriptions = vertexless?null:bindings,
                VertexAttributeDescriptionCount = vertexless?0:fictionalSurface?4:instancePose ? (FlightPresentation.LeanEnabled?5:4) : 3,
                VertexAttributeDescriptions = vertexless?null:attributes,
            };
            var assembly = new VkPipelineInputAssemblyStateCreateInfo { Topology = VkPrimitiveTopology.TriangleList };
            var viewport = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
            var raster = new VkPipelineRasterizationStateCreateInfo
            {
                PolygonMode = polygons,
                CullMode = VkCullModeFlags.None,
                FrontFace = VkFrontFace.CounterClockwise,
                LineWidth = 1f,
                // Keeps a sunlit surface from shadowing itself through the map's coarse texels.
                DepthBiasEnable = fragment is null,
                DepthBiasConstantFactor = 2f,
                DepthBiasSlopeFactor = 2.5f,
            };
            var multisample = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = SceneMultisampling.PipelineSamples(fragment is not null && !oneSample, sceneSamples) };
            var depth = new VkPipelineDepthStencilStateCreateInfo { DepthTestEnable = true, DepthWriteEnable = !(addLight || veil), DepthCompareOp = VkCompareOp.Less };
            var blendAttachment = new VkPipelineColorBlendAttachmentState
            {
                ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit | VkColorComponentFlags.ABit,
                BlendEnable=addLight || veil, SrcColorBlendFactor=VkBlendFactor.One,
                DstColorBlendFactor=veil ? VkBlendFactor.OneMinusSrcAlpha : VkBlendFactor.One,
                ColorBlendOp=VkBlendOp.Add, SrcAlphaBlendFactor=VkBlendFactor.Zero, DstAlphaBlendFactor=VkBlendFactor.One,
                AlphaBlendOp=VkBlendOp.Add,
            };
            var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = fragment is null ? 0 : 1, Attachments = &blendAttachment };
            var dynamicStates = stackalloc VkDynamicState[] { VkDynamicState.Viewport, VkDynamicState.Scissor };
            var dynamic = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dynamicStates };

            var cacheStart = cacheStartupClock is null ? 0L : System.Diagnostics.Stopwatch.GetTimestamp();
            VkPipeline pipeline;
            device.CreateGraphicsPipelines(
                pipelineCache,
                [
                    new VkGraphicsPipelineCreateInfo
                    {
                        StageCount = fragment is null ? 1 : 2,
                        Stages = stages,
                        VertexInputState = &vertexInput,
                        InputAssemblyState = &assembly,
                        ViewportState = &viewport,
                        RasterizationState = &raster,
                        MultisampleState = &multisample,
                        DepthStencilState = &depth,
                        ColorBlendState = &blend,
                        DynamicState = &dynamic,
                        Layout = layout,
                        RenderPass = renderPass,
                        Subpass = 0,
                    },
                ],
                default,
                new ReadOnlySpan<VkPipeline>(&pipeline, 1));
            PipelineCompiled(cacheStart);
            return pipeline;
        }
    }
}

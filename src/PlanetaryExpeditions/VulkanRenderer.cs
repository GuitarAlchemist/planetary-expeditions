// Adapted from GuitarAlchemist/ga-brutal, HallSlice (MIT): the Vulkan setup, frame loop, capture and mesh buffer.
// See THIRD_PARTY.md for the revision and what changed.

using System.Numerics;
using System.Runtime.CompilerServices;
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
internal sealed unsafe class VulkanRenderer : IDisposable
{
    private const int FramesInFlight = 2;
    private const int ApiVersion13 = (1 << 22) | (3 << 12);
    private const VkFormat ColorFormat = VkFormat.B8G8R8A8SRGB;
    private const VkFormat DepthFormat = VkFormat.D32SFloat;
    private const int ShadowSize = 2048;

    private const string PushBlock = """
        layout(push_constant) uniform Push
        {
            mat4 viewProj;
            vec4 light[3]; // rows taking a world position to the shadow map's x, y and depth
            vec2 viewport;
        } pc;
        """;

    private const string VertexShader = $$"""
        #version 450
        {{PushBlock}}
        layout(location = 0) in vec3 inPos;
        layout(location = 1) in vec3 inNormal;
        layout(location = 2) in vec3 inColor;
        layout(location = 0) out vec3 vNormal;
        layout(location = 1) out vec3 vColor;
        layout(location = 2) out vec3 vPos;
        void main()
        {
            // A zero normal marks label text, placed in pixels from the window's top left corner.
            bool label = dot(inNormal, inNormal) == 0.0;
            gl_Position = label ? vec4(inPos.xy / pc.viewport * 2.0 - 1.0, 0.0, 1.0) : pc.viewProj * vec4(inPos, 1.0);
            vNormal = inNormal;
            vColor = inColor;
            vPos = inPos;
        }
        """;

    private const string ShadowShader = $$"""
        #version 450
        {{PushBlock}}
        layout(location = 0) in vec3 inPos;
        layout(location = 1) in vec3 inNormal;
        void main()
        {
            // Label text casts no shadow: it goes outside the map.
            vec4 p = vec4(inPos, 1.0);
            gl_Position = dot(inNormal, inNormal) == 0.0 ? vec4(2.0) : vec4(dot(pc.light[0], p), dot(pc.light[1], p), dot(pc.light[2], p), 1.0);
        }
        """;

    private const string FragmentShader = $$"""
        #version 450
        {{PushBlock}}
        layout(location = 0) in vec3 vNormal;
        layout(location = 1) in vec3 vColor;
        layout(location = 2) in vec3 vPos;
        layout(set = 0, binding = 0) uniform sampler2DShadow shadowMap;
        layout(location = 0) out vec4 outColor;

        // How much of the sun reaches the point: 0 in full shadow, softened over 3 x 3 texels.
        float sunlight()
        {
            vec4 p = vec4(vPos, 1.0);
            vec3 at = vec3(vec2(dot(pc.light[0], p), dot(pc.light[1], p)) * 0.5 + 0.5, min(dot(pc.light[2], p), 1.0)); // past the map's depth: lit
            vec2 texel = 1.0 / vec2(textureSize(shadowMap, 0));
            float lit = 0.0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    lit += texture(shadowMap, at + vec3(vec2(x, y) * texel, 0.0));
            return lit / 9.0;
        }

        void main()
        {
            if (dot(vNormal, vNormal) == 0.0)
            {
                outColor = vec4(vColor, 1.0);
                return;
            }

            vec3 n = normalize(vNormal);
            vec3 toSun = -normalize(pc.light[2].xyz); // depth grows away from the sun
            float sun = max(dot(n, toSun), 0.0) * sunlight();
            float sky = 0.5 + 0.5 * n.y;
            outColor = vec4(vColor * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);
        }
        """;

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
    private readonly List<GpuMesh> neighbors = [];
    private int frame;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Push(Matrix4x4 ViewProjection, Vector4 LightX, Vector4 LightY, Vector4 LightDepth, Vector2 Viewport);

    public VulkanRenderer(GlfwWindow window)
    {
        var glfwExtensions = Glfw.GetRequiredInstanceExtensions(out var extensionCount);
        var extensions = new HashSet<string>();
        for (var i = 0; i < extensionCount; i++)
        {
            extensions.Add(Marshal.PtrToStringUTF8((nint)glfwExtensions[i])!);
        }

        instance = Vulkan.CreateInstance(new Instance.CreateInfo
        {
            AppInfo = new VkApplicationInfo { ApiVersion = ApiVersion13 },
            EnabledExtensions = extensions,
            EnabledLayers = [],
        });
        if (Glfw.CreateWindowSurface(instance.VkHandle, window, out var rawSurface) != 0)
        {
            throw new InvalidOperationException("No window surface");
        }

        surface = new VkSurfaceKHR((nint)rawSurface);
        (physical, var family) = PickGpu(instance, surface);
        Console.WriteLine($"GPU type {physical.GetProperties().DeviceType}");

        var features = new VkPhysicalDeviceFeatures { FillModeNonSolid = physical.GetFeatures().FillModeNonSolid };
        var priority = 1.0f;
        var queueInfo = new VkDeviceQueueCreateInfo { QueueFamilyIndex = family, QueueCount = 1, QueuePriorities = &priority };
        device = physical.CreateDevice(new Device.CreateInfo
        {
            Extensions = ["VK_KHR_swapchain"],
            Features = &features,
            QueueCreateInfos = new ReadOnlySpan<VkDeviceQueueCreateInfo>(&queueInfo, 1),
        });
        queue = device.GetQueue(family, 0);

        // Captures write BGRA bytes as they are, so the window must offer that format.
        var formats = new VkSurfaceFormatKHR[physical.GetSurfaceFormatsKHR_Count(surface)];
        physical.GetSurfaceFormatsKHR_Write(surface, formats);
        if (!formats.Any(f => f.Format == ColorFormat && f.ColorSpace == VkColorSpaceKHR.SRGBNonlinearKHR))
        {
            throw new NotSupportedException("The window offers no sRGB BGRA format");
        }

        renderPass = CreateRenderPass(device);
        CreateSwapchain(physical.GetSurfaceCapabilitiesKHR(surface));

        // The shadow map: what the sun sees, as depths. Beyond its edge everything is lit.
        shadowPass = CreateShadowPass(device);
        shadowImage = device.CreateImage(DepthImage(ShadowSize, ShadowSize, VkImageUsageFlags.SampledBit), null);
        shadowMemory = device.AllocateMemory(physical, shadowImage, VkMemoryPropertyFlags.DeviceLocalBit, null);
        device.BindImageMemory(shadowImage, shadowMemory, ByteSize.Zero);
        shadowView = device.CreateImageView(View(shadowImage, DepthFormat, VkImageAspectFlags.DepthBit), null);
        var shadowAttachment = shadowView;
        shadowFramebuffer = device.CreateFramebuffer(new VkFramebufferCreateInfo
        {
            RenderPass = shadowPass,
            AttachmentCount = 1,
            Attachments = &shadowAttachment,
            Width = ShadowSize,
            Height = ShadowSize,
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
            Bindings = [new VkDescriptorSetLayoutBinding { DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = VkShaderStageFlags.FragmentBit }],
        }, null);
        descriptorPool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets = 1,
            PoolSizes = [new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1 }],
        }, null);
        shadowSet = device.AllocateDescriptorSet(descriptorPool, shadowSetLayout);
        var shadowInfo = new VkDescriptorImageInfo { Sampler = shadowSampler, ImageView = shadowView, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal };
        device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = shadowSet, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &shadowInfo }], []);

        shadowModule = Shader(device, ShadowShader, ShaderKind.VertexShader, "shadow.vert");
        vertexModule = Shader(device, VertexShader, ShaderKind.VertexShader, "scene.vert");
        fragmentModule = Shader(device, FragmentShader, ShaderKind.FragmentShader, "scene.frag");
        var pushRange = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,
            Offset = ByteSize.Zero,
            Size = ByteSize.Of<Push>(),
        };
        layout = device.CreatePipelineLayout([shadowSetLayout], [pushRange], null);
        pipeline = Pipeline(device, layout, renderPass, vertexModule, fragmentModule);
        wirePipeline = features.FillModeNonSolid ? Pipeline(device, layout, renderPass, vertexModule, fragmentModule, VkPolygonMode.Line) : null;
        shadowPipeline = Pipeline(device, layout, shadowPass, shadowModule, fragment: null);

        for (var i = 0; i < FramesInFlight; i++)
        {
            pools[i] = device.CreateCommandPool(new VkCommandPoolCreateInfo { QueueFamilyIndex = family }, null);
            commands[i] = device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool = pools[i], Level = VkCommandBufferLevel.Primary });
            fences[i] = device.CreateFence(new VkFenceCreateInfo { Flags = VkFenceCreateFlags.SignaledBit }, null);
            acquired[i] = device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
        }
    }

    /// <summary>The size of the frames drawn, in pixels.</summary>
    public (int Width, int Height) Size => (extent.Width, extent.Height);

    /// <summary>How many times the window was resized or restored. It tells a caller when to report a new size.</summary>
    public int Rebuilds { get; private set; }

    /// <summary>Whether things cast shadows. Without them the sun still shades every slope the same way.</summary>
    public bool Shadows { get; set; } = true;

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
            device.WaitIdle();
            DestroySwapchain();
            CreateSwapchain(caps);
            stale = false;
            Rebuilds++;
        }

        return true;
    }

    /// <summary>Replaces the mesh, once the GPU is done with the old one.</summary>
    public void SetMesh(Vertex[] vertices)
    {
        device.WaitIdle();
        Destroy(mesh);
        mesh = null;
        mesh = Upload(vertices);
    }

    /// <summary>
    /// Copies a mesh to memory the GPU can read, without drawing it. Any thread may call it while frames are drawn:
    /// it uses no queue or command buffer, and nothing else knows the new buffer yet.
    /// </summary>
    public GpuMesh Upload(Vertex[] vertices)
    {
        if (vertices.Length == 0)
            throw new ArgumentException("A vertex buffer needs at least one vertex.", nameof(vertices));

        var size = new ByteSize(checked((nuint)vertices.Length * (nuint)sizeof(Vertex)));
        var buffer = device.CreateBuffer(new VkBufferCreateInfo { Size = size, Usage = VkBufferUsageFlags.VertexBufferBit, SharingMode = VkSharingMode.Exclusive }, null);
        VkDeviceMemory? memory = null;
        try
        {
            var allocation = AllocateForVertices(buffer);
            memory = allocation;
            device.BindBufferMemory(buffer, allocation, memoryOffset: ByteSize.Zero);
            var mapped = device.MapMemory<Vertex>(new MapInfo(allocation) { Region = new MapRegion { Size = size } });
            try
            {
                vertices.AsSpan().CopyTo(new Span<Vertex>((Vertex*)mapped, vertices.Length));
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

    /// <summary>Releases an upload that was never handed to the draw loop.</summary>
    public void ReleaseUnusedNeighbor(GpuMesh? uploaded) => Destroy(uploaded);

    /// <summary>Draws and presents one frame, saving it as a PNG if a path is given.</summary>
    /// <param name="sunView">World to the sun's view: orthographic, x and y from -1 to 1, depth from 0 to 1.</param>
    /// <returns>False when the frame could not be drawn: see <see cref="Ready"/>.</returns>
    public bool DrawFrame(Matrix4x4 viewProjection, Matrix4x4 sunView, string? capturePath)
    {
        var slot = frame % FramesInFlight;
        device.WaitForFences([fences[slot]], true, -1);
        var imageIndex = 0;
        if (IsOutOfDate(() => device.AcquireNextImageKHR(swapchain, -1, acquired[slot], default, out imageIndex)))
        {
            stale = true;
            return false;
        }

        device.ResetFences([fences[slot]]);
        device.ResetCommandPool(pools[slot], VkCommandPoolResetFlags.None);

        var cb = commands[slot];
        cb.Begin(new VkCommandBufferBeginInfo { Flags = VkCommandBufferUsageFlags.OneTimeSubmitBit });
        var push = new Push(
            viewProjection,
            new Vector4(sunView.M11, sunView.M21, sunView.M31, sunView.M41),
            new Vector4(sunView.M12, sunView.M22, sunView.M32, sunView.M42),
            new Vector4(sunView.M13, sunView.M23, sunView.M33, sunView.M43),
            new Vector2(extent.Width, extent.Height));
        cb.PushConstants(layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, offset: 0, new ReadOnlySpan<byte>(&push, sizeof(Push)));

        var shadowExtent = new VkExtent2D { Width = ShadowSize, Height = ShadowSize };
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
            DrawMeshes(cb);
        }

        cb.EndRenderPass();

        var clears = stackalloc VkClearValue[2];
        clears[0] = new VkClearValue { Color = new VkClearColorValue { Float32 = new float4(0.015f, 0.018f, 0.03f, 1f) } };
        clears[1] = new VkClearValue { DepthStencil = new VkClearDepthStencilValue { Depth = 1f } };
        cb.BeginRenderPass(new VkRenderPassBeginInfo
        {
            RenderPass = renderPass,
            Framebuffer = framebuffers[imageIndex],
            RenderArea = new VkRect2D { Extent = extent },
            ClearValueCount = 2,
            ClearValues = clears,
        }, VkSubpassContents.Inline);
        cb.BindPipeline(VkPipelineBindPoint.Graphics, Wireframe ? wirePipeline!.Value : pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics, layout, 0, [shadowSet], []);
        SetArea(cb, extent);
        DrawMeshes(cb);
        cb.EndRenderPass();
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

        if (capturePath is not null)
        {
            device.WaitIdle();
            Png.Save(capturePath, new ReadOnlySpan<byte>((byte*)readbackMapped, extent.Width * extent.Height * 4), extent.Width, extent.Height);
        }

        return true;
    }

    private void DrawMeshes(CommandBuffer cb)
    {
        foreach (var part in neighbors.Append(mesh!))
        {
            cb.BindVertexBuffer(0, part.Buffer);
            cb.Draw(part.Count, 1, 0, 0);
        }
    }

    private static void SetArea(CommandBuffer cb, VkExtent2D area)
    {
        cb.SetViewport(firstViewport: 0, [new VkViewport { Width = area.Width, Height = area.Height, MinDepth = 0f, MaxDepth = 1f }]);
        cb.SetScissor(firstScissor: 0, [new VkRect2D { Extent = area }]);
    }

    /// <summary>Destroys everything in reverse order of creation.</summary>
    public void Dispose()
    {
        device.WaitIdle();
        Destroy(mesh);
        neighbors.ForEach(Destroy);
        for (var i = 0; i < FramesInFlight; i++)
        {
            device.DestroySemaphore(acquired[i], null);
            device.DestroyFence(fences[i], null);
            device.DestroyCommandPool(pools[i], null);
        }

        device.DestroyPipeline(shadowPipeline, null);
        device.DestroyPipeline(pipeline, null);
        if (wirePipeline is { } wires)
        {
            device.DestroyPipeline(wires, null);
        }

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
        DestroySwapchain();
        device.DestroyRenderPass(renderPass, null);
        device.Dispose();
        instance.DestroySurfaceKHR(surface, null);
        instance.Dispose();
    }

    /// <summary>The window's images with what each needs, the depth buffer and the capture buffer.</summary>
    private void CreateSwapchain(VkSurfaceCapabilitiesKHR caps)
    {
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

        depthImage = device.CreateImage(DepthImage(extent.Width, extent.Height), null);
        depthMemory = device.AllocateMemory(physical, depthImage, VkMemoryPropertyFlags.DeviceLocalBit, null);
        device.BindImageMemory(depthImage, depthMemory, ByteSize.Zero);
        depthView = device.CreateImageView(View(depthImage, DepthFormat, VkImageAspectFlags.DepthBit), null);

        views = new VkImageView[images.Length];
        framebuffers = new VkFramebuffer[images.Length];
        renderDone = new VkSemaphore[images.Length];
        var pair = stackalloc VkImageView[] { default, depthView };
        for (var i = 0; i < images.Length; i++)
        {
            views[i] = device.CreateImageView(View(images[i], ColorFormat, VkImageAspectFlags.ColorBit), null);
            pair[0] = views[i];
            framebuffers[i] = device.CreateFramebuffer(new VkFramebufferCreateInfo
            {
                RenderPass = renderPass,
                AttachmentCount = 2,
                Attachments = pair,
                Width = extent.Width,
                Height = extent.Height,
                Layers = 1,
            }, null);
            renderDone[i] = device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
        }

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

        device.UnmapMemory(readbackMemory);
        device.DestroyBuffer(readback, null);
        device.FreeMemory(readbackMemory, null);
        device.DestroyImageView(depthView, null);
        device.DestroyImage(depthImage, null);
        device.FreeMemory(depthMemory, null);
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
    internal sealed record GpuMesh(VkBuffer Buffer, VkDeviceMemory Memory, int Count);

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

    /// <summary>One subpass: colour to present, depth cleared and discarded.</summary>
    private static VkRenderPass CreateRenderPass(Device device)
    {
        Span<VkAttachmentDescription> attachments =
        [
            new()
            {
                Format = ColorFormat,
                Samples = VkSampleCountFlags._1Bit,
                LoadOp = VkAttachmentLoadOp.Clear,
                StoreOp = VkAttachmentStoreOp.Store,
                StencilLoadOp = VkAttachmentLoadOp.DontCare,
                StencilStoreOp = VkAttachmentStoreOp.DontCare,
                InitialLayout = VkImageLayout.Undefined,
                FinalLayout = VkImageLayout.PresentSrcKHR,
            },
            new()
            {
                Format = DepthFormat,
                Samples = VkSampleCountFlags._1Bit,
                LoadOp = VkAttachmentLoadOp.Clear,
                StoreOp = VkAttachmentStoreOp.DontCare,
                StencilLoadOp = VkAttachmentLoadOp.DontCare,
                StencilStoreOp = VkAttachmentStoreOp.DontCare,
                InitialLayout = VkImageLayout.Undefined,
                FinalLayout = VkImageLayout.DepthStencilAttachmentOptimal,
            },
        ];
        var colorRef = new VkAttachmentReference { Attachment = 0, Layout = VkImageLayout.ColorAttachmentOptimal };
        var depthRef = new VkAttachmentReference { Attachment = 1, Layout = VkImageLayout.DepthStencilAttachmentOptimal };
        var subpass = new VkSubpassDescription
        {
            PipelineBindPoint = VkPipelineBindPoint.Graphics,
            ColorAttachmentCount = 1,
            ColorAttachments = &colorRef,
            DepthStencilAttachment = &depthRef,
        };
        var dependency = new VkSubpassDependency
        {
            SrcSubpass = VK.SUBPASS_EXTERNAL,
            DstSubpass = 0,
            SrcStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.LateFragmentTestsBit,
            DstStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.EarlyFragmentTestsBit,
            DstAccessMask = VkAccessFlags.ColorAttachmentWriteBit | VkAccessFlags.DepthStencilAttachmentWriteBit,
        };
        return device.CreateRenderPass(new VkRenderPassCreateInfo
        {
            AttachmentCount = attachments.Length,
            Attachments = (VkAttachmentDescription*)Unsafe.AsPointer(ref attachments[0]),
            SubpassCount = 1,
            Subpasses = &subpass,
            DependencyCount = 1,
            Dependencies = &dependency,
        }, null);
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

    private static VkShaderModule Shader(Device device, string source, ShaderKind kind, string name)
    {
        var compiler = ShaderC.CreateCompiler();
        var options = ShaderC.CreateCompilerOptions();
        using var result = compiler.Compile(Encoding.UTF8.GetBytes(source), kind, Utf8.GetBytes(name + "\0"), Utf8.GetBytes("main\0"), options);
        var module = device.CreateShaderModule(new VkShaderModuleCreateInfo { CodeSize = result.GetLength(), Code = (int*)result.GetBytes() }, null);
        options.Dispose();
        compiler.Dispose();
        return module;
    }

    /// <summary>A pipeline for the mesh. Without a fragment shader it writes biased depths only, for the shadow map.</summary>
    private static VkPipeline Pipeline(Device device, VkPipelineLayout layout, VkRenderPass renderPass, VkShaderModule vertex, VkShaderModule? fragment, VkPolygonMode polygons = VkPolygonMode.Fill)
    {
        var entry = "main"u8;
        fixed (byte* entryName = entry)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[]
            {
                new() { Stage = VkShaderStageFlags.VertexBit, Module = vertex, Name = entryName },
                new() { Stage = VkShaderStageFlags.FragmentBit, Module = fragment ?? default, Name = entryName },
            };
            var binding = new VkVertexInputBindingDescription { Binding = 0, Stride = ByteSize.Of<Vertex>(), InputRate = VkVertexInputRate.Vertex };
            var attributes = stackalloc VkVertexInputAttributeDescription[]
            {
                new() { Location = 0, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = ByteSize.Zero },
                new() { Location = 1, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = ByteSize.Of<float>(3) },
                new() { Location = 2, Binding = 0, Format = VkFormat.R32G32B32SFloat, Offset = ByteSize.Of<float>(6) },
            };
            var vertexInput = new VkPipelineVertexInputStateCreateInfo
            {
                VertexBindingDescriptionCount = 1,
                VertexBindingDescriptions = &binding,
                VertexAttributeDescriptionCount = 3,
                VertexAttributeDescriptions = attributes,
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
            var multisample = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags._1Bit };
            var depth = new VkPipelineDepthStencilStateCreateInfo { DepthTestEnable = true, DepthWriteEnable = true, DepthCompareOp = VkCompareOp.Less };
            var blendAttachment = new VkPipelineColorBlendAttachmentState
            {
                ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit | VkColorComponentFlags.ABit,
            };
            var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = fragment is null ? 0 : 1, Attachments = &blendAttachment };
            var dynamicStates = stackalloc VkDynamicState[] { VkDynamicState.Viewport, VkDynamicState.Scissor };
            var dynamic = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dynamicStates };

            VkPipeline pipeline;
            device.CreateGraphicsPipelines(
                default,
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
            return pipeline;
        }
    }
}

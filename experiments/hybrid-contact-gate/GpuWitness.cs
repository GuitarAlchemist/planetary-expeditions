using System.Numerics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.Pointers;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace HybridContact;

/// <summary>
/// Builds one BLAS and one TLAS over the witness box, traces the witness rays in a compute shader and reads them back.
/// No window, no swapchain, no image. It owns everything it creates. Only --gpu reaches this class.
/// </summary>
internal static unsafe class GpuWitness
{
    private const int Vulkan12 = (1 << 22) | (2 << 12), Vulkan13 = (1 << 22) | (3 << 12);
    private const uint Unwritten = 0xDEADBEEF;
    private const VkMemoryPropertyFlags HostMemory = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit;

    /// <returns>The results, or null with the reasons when no GPU here can do it.</returns>
    internal static WitnessResult[]? Run(byte[] spirv, bool validate, out string report)
    {
        // Undone in reverse order, whatever step fails.
        var cleanup = new Stack<Action>();
        try
        {
            var instance = Vulkan.CreateInstance(new Instance.CreateInfo
            {
                AppInfo = new VkApplicationInfo { ApiVersion = Vulkan13 },
                EnabledExtensions = [],
                EnabledLayers = validate ? ["VK_LAYER_KHRONOS_validation"] : [],
            });
            cleanup.Push(instance.Dispose);

            var refusals = new List<string>();
            foreach (var gpu in instance.PhysicalDevices.OrderBy(p => p.GetProperties().DeviceType == VkPhysicalDeviceType.DiscreteGpu ? 0 : 1))
            {
                var families = new VkQueueFamilyProperties[gpu.GetQueueFamilyProperties_Count()];
                gpu.GetQueueFamilyProperties_Write(families);
                var family = Array.FindIndex(families, f => f.QueueFlags.HasFlag(VkQueueFlags.ComputeBit));
                var properties = gpu.GetProperties();
                var mode = ContactGate.Probe(gpu, requested: true, vulkan12: properties.ApiVersion >= Vulkan12, computeQueue: family >= 0);
                if (!mode.Enabled)
                {
                    refusals.Add($"{properties.DeviceType}: {mode.Reason}");
                    continue;
                }

                report = $"{properties.DeviceType}, queue family {family}, validation layer {(validate ? "requested" : "off")}";
                return Trace(gpu, family, spirv, cleanup);
            }

            report = refusals.Count == 0 ? "no Vulkan GPU" : string.Join("; ", refusals);
            return null;
        }
        finally
        {
            while (cleanup.TryPop(out var undo)) undo();
        }
    }

    private static WitnessResult[] Trace(PhysicalDevice physical, int family, byte[] spirv, Stack<Action> cleanup)
    {
        // Enable exactly what the witness uses, not everything the GPU reports.
        var query = new VkPhysicalDeviceRayQueryFeaturesKHR { RayQuery = true };
        var accel = new VkPhysicalDeviceAccelerationStructureFeaturesKHR { Next = &query, AccelerationStructure = true };
        var core12 = new VkPhysicalDeviceVulkan12Features { Next = &accel, BufferDeviceAddress = true };
        var priority = 1f;
        var queueInfo = new VkDeviceQueueCreateInfo { QueueFamilyIndex = family, QueueCount = 1, QueuePriorities = &priority };
        var device = physical.CreateDevice(new Device.CreateInfo
        {
            Extensions = [.. ContactGate.RequiredExtensions],
            QueueCreateInfos = new ReadOnlySpan<VkDeviceQueueCreateInfo>(&queueInfo, 1),
            Next = &core12,
        });
        cleanup.Push(device.Dispose);
        var queue = device.GetQueue(family, 0);

        var limits = new VkPhysicalDeviceAccelerationStructurePropertiesKHR();
        var properties = new VkPhysicalDeviceProperties2 { Next = &limits };
        physical.GetProperties2(ref properties);
        var scratchAlignment = (ulong)Math.Max(1, limits.MinAccelerationStructureScratchOffsetAlignment);

        const VkBufferUsageFlags buildInput = VkBufferUsageFlags.AccelerationStructureBuildInputReadOnlyBitKHR | VkBufferUsageFlags.ShaderDeviceAddressBit;

        // Bottom level: the box's triangles.
        Vector3[] vertices = WitnessScene.Triangles();
        var vertexBuffer = HostBuffer<Vector3>(vertices, buildInput);
        var triangles = new VkAccelerationStructureGeometryKHR
        {
            GeometryType = VkGeometryTypeKHR.TrianglesKHR,
            Flags = VkGeometryFlagsKHR.OpaqueBitKHR,
            Geometry = new VkAccelerationStructureGeometryDataKHR
            {
                Triangles = new VkAccelerationStructureGeometryTrianglesDataKHR
                {
                    VertexFormat = VkFormat.R32G32B32SFloat,
                    VertexData = new VkDeviceOrHostAddressConstKHR { DeviceAddress = device.GetBufferDeviceAddress(vertexBuffer.Buffer) },
                    VertexStride = new ByteSize64((ulong)sizeof(Vector3)),
                    MaxVertex = vertices.Length - 1,
                    IndexType = VkIndexType.NoneKHR,
                },
            },
        };
        var (bottom, bottomBuild) = Structure(VkAccelerationStructureTypeKHR.BottomLevelKHR, &triangles, vertices.Length / 3);

        // Top level: one instance of it, where it stands.
        var bottomInfo = new VkAccelerationStructureDeviceAddressInfoKHR { AccelerationStructure = bottom };
        var instanceBuffer = HostBuffer<VkAccelerationStructureInstanceKHR>([Instance(device.GetAccelerationStructureDeviceAddressKHR(in bottomInfo).Value)], buildInput);
        var instanceAddress = device.GetBufferDeviceAddress(instanceBuffer.Buffer);
        if (instanceAddress.Value % 16 != 0) throw new InvalidOperationException("The instance buffer is not aligned to 16 bytes");
        var instances = new VkAccelerationStructureGeometryKHR
        {
            GeometryType = VkGeometryTypeKHR.InstancesKHR,
            Flags = VkGeometryFlagsKHR.OpaqueBitKHR,
            Geometry = new VkAccelerationStructureGeometryDataKHR
            {
                Instances = new VkAccelerationStructureGeometryInstancesDataKHR { Data = new VkDeviceOrHostAddressConstKHR { DeviceAddress = instanceAddress } },
            },
        };
        var (top, topBuild) = Structure(VkAccelerationStructureTypeKHR.TopLevelKHR, &instances, 1);

        // Rays in, results out. Results start as a marker, so that a dispatch that writes nothing cannot pass.
        var rays = WitnessScene.Cases.Select(c => c.Ray).ToArray();
        var unwritten = new WitnessResult[rays.Length];
        Array.Fill(unwritten, new WitnessResult(Unwritten, float.NaN, float.NaN, Unwritten));
        var rayBuffer = HostBuffer<WitnessRay>(rays, VkBufferUsageFlags.StorageBufferBit);
        var resultBuffer = HostBuffer<WitnessResult>(unwritten, VkBufferUsageFlags.StorageBufferBit);

        var setLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings =
            [
                new VkDescriptorSetLayoutBinding { Binding = 0, DescriptorType = VkDescriptorType.AccelerationStructureKHR, DescriptorCount = 1, StageFlags = VkShaderStageFlags.ComputeBit },
                new VkDescriptorSetLayoutBinding { Binding = 1, DescriptorType = VkDescriptorType.StorageBuffer, DescriptorCount = 1, StageFlags = VkShaderStageFlags.ComputeBit },
                new VkDescriptorSetLayoutBinding { Binding = 2, DescriptorType = VkDescriptorType.StorageBuffer, DescriptorCount = 1, StageFlags = VkShaderStageFlags.ComputeBit },
            ],
        }, null);
        cleanup.Push(setLayout.Dispose);
        var pool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets = 1,
            PoolSizes =
            [
                new VkDescriptorPoolSize { Type = VkDescriptorType.AccelerationStructureKHR, DescriptorCount = 1 },
                new VkDescriptorPoolSize { Type = VkDescriptorType.StorageBuffer, DescriptorCount = 2 },
            ],
        }, null);
        cleanup.Push(pool.Dispose);
        var set = device.AllocateDescriptorSet(pool, setLayout);
        var topWrite = new VkWriteDescriptorSetAccelerationStructureKHR { AccelerationStructureCount = 1, AccelerationStructures = &top };
        var rayInfo = new VkDescriptorBufferInfo { Buffer = rayBuffer.Buffer, Range = rayBuffer.Size };
        var resultInfo = new VkDescriptorBufferInfo { Buffer = resultBuffer.Buffer, Range = resultBuffer.Size };
        device.UpdateDescriptorSets(
        [
            new VkWriteDescriptorSet { Next = &topWrite, DstSet = set, DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.AccelerationStructureKHR },
            new VkWriteDescriptorSet { DstSet = set, DstBinding = 1, DescriptorCount = 1, DescriptorType = VkDescriptorType.StorageBuffer, BufferInfo = &rayInfo },
            new VkWriteDescriptorSet { DstSet = set, DstBinding = 2, DescriptorCount = 1, DescriptorType = VkDescriptorType.StorageBuffer, BufferInfo = &resultInfo },
        ], []);

        var layout = device.CreatePipelineLayout([setLayout], [], null);
        cleanup.Push(() => device.DestroyPipelineLayout(layout, null));
        VkShaderModule module;
        fixed (byte* code = spirv)
            module = device.CreateShaderModule(new VkShaderModuleCreateInfo { CodeSize = new ByteSize((nuint)spirv.Length), Code = (int*)code }, null);
        cleanup.Push(() => device.DestroyShaderModule(module, null));
        VkPipeline pipeline;
        fixed (byte* main = "main\0"u8)
            pipeline = device.CreateComputePipeline(default, new VkComputePipelineCreateInfo
            {
                Stage = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.ComputeBit, Module = module, Name = main },
                Layout = layout,
            }, null);
        cleanup.Push(() => device.DestroyPipeline(pipeline, null));

        var commandPool = device.CreateCommandPool(new VkCommandPoolCreateInfo { QueueFamilyIndex = family }, null);
        cleanup.Push(() => device.DestroyCommandPool(commandPool, null));
        var fence = device.CreateFence(new VkFenceCreateInfo(), null);
        cleanup.Push(() => device.DestroyFence(fence, null));
        var cb = device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool = commandPool, Level = VkCommandBufferLevel.Primary });
        cb.Begin(new VkCommandBufferBeginInfo { Flags = VkCommandBufferUsageFlags.OneTimeSubmitBit });
        var one = new VkAccelerationStructureBuildRangeInfoKHR { PrimitiveCount = vertices.Length / 3 };
        cb.BuildAccelerationStructuresKHR([bottomBuild], [new Ptr<VkAccelerationStructureBuildRangeInfoKHR>(&one)]);
        Wait(VkPipelineStageFlags.AccelerationStructureBuildBitKHR, VkAccessFlags.AccelerationStructureWriteBitKHR,
            VkPipelineStageFlags.AccelerationStructureBuildBitKHR, VkAccessFlags.AccelerationStructureReadBitKHR);
        var single = new VkAccelerationStructureBuildRangeInfoKHR { PrimitiveCount = 1 };
        cb.BuildAccelerationStructuresKHR([topBuild], [new Ptr<VkAccelerationStructureBuildRangeInfoKHR>(&single)]);
        Wait(VkPipelineStageFlags.AccelerationStructureBuildBitKHR, VkAccessFlags.AccelerationStructureWriteBitKHR,
            VkPipelineStageFlags.ComputeShaderBit, VkAccessFlags.AccelerationStructureReadBitKHR);
        cb.BindPipeline(VkPipelineBindPoint.Compute, pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Compute, layout, 0, [set], []);
        cb.Dispatch(rays.Length, 1, 1);
        Wait(VkPipelineStageFlags.ComputeShaderBit, VkAccessFlags.ShaderWriteBit, VkPipelineStageFlags.HostBit, VkAccessFlags.HostReadBit);
        cb.End();

        var handle = cb.Handle;
        queue.Submit([new VkSubmitInfo { CommandBufferCount = 1, CommandBuffers = &handle }], fence);
        cleanup.Push(device.WaitIdle); // first undone: nothing is destroyed while the GPU may use it
        var fiveSeconds = 5_000_000_000L; // in nanoseconds; nint, so 64-bit only
        var waited = device.WaitForFences([fence], true, checked((nint)fiveSeconds));
        if (waited != VkResult.Success) throw new InvalidOperationException($"The GPU did not finish: {waited}");

        var results = new WitnessResult[rays.Length];
        var mapped = (WitnessResult*)device.MapMemory<WitnessResult>(new MapInfo(resultBuffer.Memory) { Region = new MapRegion { Size = resultBuffer.MapSize } });
        try { new ReadOnlySpan<WitnessResult>(mapped, results.Length).CopyTo(results); }
        finally { device.UnmapMemory(resultBuffer.Memory); }
        return results;

        void Wait(VkPipelineStageFlags from, VkAccessFlags written, VkPipelineStageFlags to, VkAccessFlags read) =>
            cb.PipelineBarrier(from, to, VkDependencyFlags.None, [new VkMemoryBarrier { SrcAccessMask = written, DstAccessMask = read }], [], []);

        // Creates the structure, its storage and its own scratch memory. The build itself is recorded later.
        (VkAccelerationStructureKHR, VkAccelerationStructureBuildGeometryInfoKHR) Structure(
            VkAccelerationStructureTypeKHR type, VkAccelerationStructureGeometryKHR* geometry, int primitives)
        {
            var build = new VkAccelerationStructureBuildGeometryInfoKHR
            {
                Type = type,
                Flags = VkBuildAccelerationStructureFlagsKHR.PreferFastTraceBitKHR,
                Mode = VkBuildAccelerationStructureModeKHR.BuildKHR,
                GeometryCount = 1,
                Geometries = geometry,
            };
            var sizes = new VkAccelerationStructureBuildSizesInfoKHR();
            // The binding declares sizes as "in", yet Vulkan writes to it: refuse the zeros it started with.
            device.GetAccelerationStructureBuildSizesKHR(VkAccelerationStructureBuildTypeKHR.DeviceKHR, in build, [primitives], in sizes);
            if (sizes.AccelerationStructureSize.Bytes == 0 || sizes.BuildScratchSize.Bytes == 0)
                throw new InvalidOperationException($"No build sizes for {type}");
            var storage = Allocate(sizes.AccelerationStructureSize.Bytes,
                VkBufferUsageFlags.AccelerationStructureStorageBitKHR | VkBufferUsageFlags.ShaderDeviceAddressBit, VkMemoryPropertyFlags.DeviceLocalBit);
            var structure = device.CreateAccelerationStructureKHR(new VkAccelerationStructureCreateInfoKHR
            {
                Buffer = storage.Buffer, Size = sizes.AccelerationStructureSize, Type = type,
            }, null);
            cleanup.Push(() => device.DestroyAccelerationStructureKHR(structure, null));
            // The address itself must be aligned, so leave room to move it up.
            var scratch = Allocate(sizes.BuildScratchSize.Bytes + scratchAlignment,
                VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit, VkMemoryPropertyFlags.DeviceLocalBit);
            var address = device.GetBufferDeviceAddress(scratch.Buffer).Value;
            build.DstAccelerationStructure = structure;
            build.ScratchData = new VkDeviceOrHostAddressKHR { DeviceAddress = new VkDeviceAddress(AlignUp(address, scratchAlignment)) };
            return (structure, build);
        }

        OwnedBuffer HostBuffer<T>(ReadOnlySpan<T> data, VkBufferUsageFlags usage) where T : unmanaged
        {
            var buffer = Allocate((ulong)data.Length * (ulong)sizeof(T), usage, HostMemory);
            var target = (T*)device.MapMemory<T>(new MapInfo(buffer.Memory) { Region = new MapRegion { Size = buffer.MapSize } });
            try { data.CopyTo(new Span<T>(target, data.Length)); }
            finally { device.UnmapMemory(buffer.Memory); }
            return buffer;
        }

        OwnedBuffer Allocate(ulong bytes, VkBufferUsageFlags usage, VkMemoryPropertyFlags wanted)
        {
            var buffer = device.CreateBuffer(new VkBufferCreateInfo { Size = new ByteSize((nuint)bytes), Usage = usage, SharingMode = VkSharingMode.Exclusive }, null);
            cleanup.Push(() => device.DestroyBuffer(buffer, null));
            var needs = device.GetBufferMemoryRequirements(buffer);
            var kinds = physical.GetMemoryProperties();
            var type = -1;
            for (var i = 0; i < kinds.MemoryTypeCount && type < 0; i++)
                if (((uint)needs.MemoryTypeBits >> i & 1) != 0 && (kinds.MemoryTypes[i].PropertyFlags & wanted) == wanted) type = i;
            if (type < 0) throw new NotSupportedException($"No memory type offers {wanted}");
            var addressable = new VkMemoryAllocateFlagsInfo { Flags = VkMemoryAllocateFlags.DeviceAddressBit };
            var info = new VkMemoryAllocateInfo { AllocationSize = needs.Size, MemoryTypeIndex = type };
            if (usage.HasFlag(VkBufferUsageFlags.ShaderDeviceAddressBit)) info.Next = &addressable;
            var memory = device.AllocateMemory(in info, null);
            cleanup.Push(() => device.FreeMemory(memory, null));
            device.BindBufferMemory(buffer, memory, ByteSize.Zero);
            return new(buffer, memory, bytes);
        }
    }

    internal static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) / alignment * alignment;

    /// <summary>The box where it stands, seen by rays whose mask includes the caster's.</summary>
    internal static VkAccelerationStructureInstanceKHR Instance(ulong bottomAddress) => new()
    {
        Transform = new VkTransformMatrixKHR { X = new float4(1, 0, 0, 0), Y = new float4(0, 1, 0, 0), Z = new float4(0, 0, 1, 0) },
        AccelerationStructureReference = (nint)bottomAddress,
        Mask = (int)WitnessScene.CasterMask,
        Flags = VkGeometryInstanceFlagsKHR.TriangleFacingCullDisableBitKHR,
    };

    private readonly record struct OwnedBuffer(VkBuffer Buffer, VkDeviceMemory Memory, ulong Bytes)
    {
        public ByteSize64 Size => new(Bytes);
        public ByteSize MapSize => new((nuint)Bytes);
    }
}

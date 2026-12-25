using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace HybridContact;

// Decision is pure; the live feature probe below is compiled but never invoked in CPU tests.
internal readonly record struct RaySupport(bool Vulkan12, bool RayQuery, bool AccelerationStructure,
    bool BufferDeviceAddress, bool ComputeQueue, IReadOnlySet<string> Extensions);

internal readonly record struct ContactMode(bool Enabled, string Reason);

internal static class ContactGate
{
    internal static readonly string[] RequiredExtensions = ["VK_KHR_acceleration_structure", "VK_KHR_ray_query", "VK_KHR_deferred_host_operations"];
    internal static ContactMode Choose(bool requested, RaySupport support)
    {
        if (!requested) return new(false, "not requested");
        if (!support.Vulkan12) return new(false, "Vulkan 1.2 required for core buffer address/SPIR-V dependencies");
        if (!support.BufferDeviceAddress) return new(false, "buffer device address missing");
        if (!support.AccelerationStructure) return new(false, "acceleration structure feature missing");
        if (!support.RayQuery) return new(false, "ray query feature missing");
        if (!support.ComputeQueue) return new(false, "chosen queue cannot build acceleration structures");
        foreach (var extension in RequiredExtensions)
            if (!support.Extensions.Contains(extension)) return new(false, extension + " missing");
        return new(true, "requested and capable; AS build and descriptor checks still required");
    }

    // Matches existing Colossus BRUTAL feature-chain API. Queue and API version selection belong to the host.
    // No instance, window or device is created by this experiment.
    internal static unsafe ContactMode Probe(PhysicalDevice physical, bool requested, bool vulkan12, bool computeQueue)
    {
        if (!requested) return new(false, "not requested");
        var query = new VkPhysicalDeviceRayQueryFeaturesKHR();
        var accel = new VkPhysicalDeviceAccelerationStructureFeaturesKHR { Next = &query };
        var core12 = new VkPhysicalDeviceVulkan12Features { Next = &accel };
        var features = new VkPhysicalDeviceFeatures2 { Next = &core12 };
        physical.GetFeatures2(ref features);
        return Choose(requested, new(vulkan12, query.RayQuery, accel.AccelerationStructure,
            core12.BufferDeviceAddress, computeQueue, new HashSet<string>(physical.ExtensionNames, StringComparer.Ordinal)));
    }

    // Model exactly the shader's policy after ray hit testing. Not an actual ray or GPU model.
    internal static float Combine(float raster, float forwardDepth, float sunY, bool neighborhood, bool hit)
    {
        if (!neighborhood || sunY <= 0 || forwardDepth <= 0 || forwardDepth >= 20 || raster <= 0 || !hit) return raster;
        var t = Math.Clamp((forwardDepth - 15f) / 5f, 0f, 1f);
        return Math.Min(raster, t * t * (3 - 2 * t));
    }
}

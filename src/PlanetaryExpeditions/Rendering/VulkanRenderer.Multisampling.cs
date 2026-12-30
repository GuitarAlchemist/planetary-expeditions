using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>The multisampled colour image, with PLANETARY_MSAA=2 only. Off, none of it is created.</summary>
internal sealed unsafe partial class VulkanRenderer
{
    private readonly VkSampleCountFlags sceneSamples;
    private VkImage sceneColorImage;
    private VkDeviceMemory sceneColorMemory;
    private VkImageView sceneColorView;

    private bool Multisampled => sceneSamples != SceneMultisampling.Off;
    /// <summary>The window's own pass. One sample when the scene is drawn apart first: only the scene has edges to smooth.</summary>
    private bool WindowMultisampled => Multisampled && !hdrEnabled;

    /// <summary>Asks the GPU itself, for these formats and uses, before any device or image exists.</summary>
    private static string? MultisamplingRefusal(PhysicalDevice gpu, VkSampleCountFlags samples, VkFormat color)
    {
        if (samples == SceneMultisampling.Off) return null;
        var limits = gpu.GetProperties().Limits;
        return SceneMultisampling.Refusal(samples, limits.FramebufferColorSampleCounts, limits.FramebufferDepthSampleCounts,
            FormatSamples(gpu, color, SceneMultisampling.ColorUsage), FormatSamples(gpu, DepthFormat, VkImageUsageFlags.DepthStencilAttachmentBit));
    }

    private static VkSampleCountFlags FormatSamples(PhysicalDevice gpu, VkFormat format, VkImageUsageFlags usage)
    {
        try
        {
            return gpu.GetImageFormatProperties(format, VkImageType._2D, VkImageTiling.Optimal, usage, default).SampleCounts;
        }
        catch (VkResultError e) when (e.Result == VkResult.ErrorFormatNotSupported)
        {
            return default;
        }
    }

    // Made and destroyed with the swapchain, so it always has the window's size. The device is idle both times.
    private void CreateSceneColor()
    {
        if (!WindowMultisampled) return;
        sceneColorImage = device.CreateImage(DepthImage(extent.Width, extent.Height) with { Format = ColorFormat, Samples = sceneSamples, Usage = SceneMultisampling.ColorUsage }, null);
        sceneColorMemory = device.AllocateMemory(physical, sceneColorImage, VkMemoryPropertyFlags.DeviceLocalBit, null);
        device.BindImageMemory(sceneColorImage, sceneColorMemory, ByteSize.Zero);
        sceneColorView = device.CreateImageView(View(sceneColorImage, ColorFormat, VkImageAspectFlags.ColorBit), null);
    }

    private void DestroySceneColor()
    {
        if (!WindowMultisampled) return;
        device.DestroyImageView(sceneColorView, null);
        device.DestroyImage(sceneColorImage, null);
        device.FreeMemory(sceneColorMemory, null);
    }
}

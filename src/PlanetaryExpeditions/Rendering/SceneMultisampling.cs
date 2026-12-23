using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>
/// The rules for opt-in multisampling of the window's pass: what PLANETARY_MSAA may say, what the GPU must support and
/// what the pass looks like. No device is needed, so experiments/msaa-check checks them on the CPU.
/// The shadow map always keeps one sample.
/// </summary>
internal static class SceneMultisampling
{
    internal const string Variable = "PLANETARY_MSAA";
    internal const VkSampleCountFlags Off = VkSampleCountFlags._1Bit;

    /// <summary>What the multisampled colour image is used for. Its samples never leave the pass: only the average does.</summary>
    internal const VkImageUsageFlags ColorUsage = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.TransientAttachmentBit;

    /// <summary>Unset, empty, "off" and "1" leave it off; "2" asks for two samples. Anything else is refused, never rounded.</summary>
    internal static VkSampleCountFlags Parse(string? value) => value switch
    {
        null or "" or "off" or "1" => Off,
        "2" => VkSampleCountFlags._2Bit,
        _ => throw new InvalidDataException($"{Variable}='{value}' is not supported: use off, 1 or 2"),
    };

    /// <summary>Why this GPU cannot do it, or null. The limits cover any attachment; the formats, the two used here.</summary>
    internal static string? Refusal(VkSampleCountFlags samples, VkSampleCountFlags colorLimit, VkSampleCountFlags depthLimit,
        VkSampleCountFlags colorFormat, VkSampleCountFlags depthFormat)
    {
        if (samples == Off) return null;
        var missing = new List<string>();
        if ((colorLimit & samples) == 0) missing.Add("colour framebuffers");
        if ((depthLimit & samples) == 0) missing.Add("depth framebuffers");
        if ((colorFormat & samples) == 0) missing.Add("the window's colour format");
        if ((depthFormat & samples) == 0) missing.Add("the depth format");
        return missing.Count == 0 ? null : $"{Variable}={(int)samples}: this GPU has no {(int)samples}-sample support for {string.Join(", ", missing)}";
    }

    /// <summary>Colour then depth, as ever. With several samples, a third: the window's image, which gets their average.</summary>
    internal static VkAttachmentDescription[] Attachments(VkFormat color, VkFormat depth, VkSampleCountFlags samples)
    {
        var toWindow = new VkAttachmentDescription
        {
            Format = color,
            Samples = Off,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            StencilLoadOp = VkAttachmentLoadOp.DontCare,
            StencilStoreOp = VkAttachmentStoreOp.DontCare,
            InitialLayout = VkImageLayout.Undefined,
            FinalLayout = VkImageLayout.PresentSrcKHR,
        };
        var depths = new VkAttachmentDescription
        {
            Format = depth,
            Samples = samples,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.DontCare,
            StencilLoadOp = VkAttachmentLoadOp.DontCare,
            StencilStoreOp = VkAttachmentStoreOp.DontCare,
            InitialLayout = VkImageLayout.Undefined,
            FinalLayout = VkImageLayout.DepthStencilAttachmentOptimal,
        };
        if (samples == Off) return [toWindow, depths];

        var manySamples = toWindow with { Samples = samples, StoreOp = VkAttachmentStoreOp.DontCare, FinalLayout = VkImageLayout.ColorAttachmentOptimal };
        return [manySamples, depths, toWindow with { LoadOp = VkAttachmentLoadOp.DontCare }];
    }

    /// <summary>
    /// What the pass waits for. Both frames in flight use the same colour and depth images, on one queue. With several
    /// samples it names the previous frame's writes too, so this frame's clears cannot overtake them. Off, it is unchanged.
    /// </summary>
    internal static VkSubpassDependency Dependency(VkSampleCountFlags samples)
    {
        const VkAccessFlags writes = VkAccessFlags.ColorAttachmentWriteBit | VkAccessFlags.DepthStencilAttachmentWriteBit;
        var dependency = new VkSubpassDependency
        {
            SrcSubpass = VK.SUBPASS_EXTERNAL,
            DstSubpass = 0,
            SrcStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.LateFragmentTestsBit,
            DstStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.EarlyFragmentTestsBit,
            DstAccessMask = writes,
        };
        if (samples == Off) return dependency;

        const VkPipelineStageFlags stages = VkPipelineStageFlags.ColorAttachmentOutputBit
            | VkPipelineStageFlags.EarlyFragmentTestsBit | VkPipelineStageFlags.LateFragmentTestsBit;
        return dependency with
        {
            SrcStageMask = stages,
            DstStageMask = stages,
            SrcAccessMask = writes,
            DstAccessMask = writes | VkAccessFlags.ColorAttachmentReadBit | VkAccessFlags.DepthStencilAttachmentReadBit,
        };
    }

    /// <summary>A pipeline's samples must be its pass's. Only the shadow map's pipeline has no fragment shader.</summary>
    internal static VkSampleCountFlags PipelineSamples(bool drawsColor, VkSampleCountFlags samples) => drawsColor ? samples : Off;
}

/// <summary>Multisampling was asked for and the GPU cannot do it. The app says so and stops, rather than drawing without it.</summary>
internal sealed class MultisamplingUnsupportedException(string message) : NotSupportedException(message);

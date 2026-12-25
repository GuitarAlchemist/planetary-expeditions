using System.Collections.Immutable;
using System.Numerics;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>Opt-in, native-resolution scene-referred HDR contract (not HDR monitor output).
/// The composite consumes a floating color image, then draws an independent LDR HUD.</summary>
internal static class HdrComposite
{
    internal const string Variable="PLANETARY_HDR_COMPOSITE";
    internal const VkFormat Format=VkFormat.R16G16B16A16SFloat;
    internal const VkImageUsageFlags ColorUsage=VkImageUsageFlags.ColorAttachmentBit|VkImageUsageFlags.SampledBit;
    internal const int MaxPixels=3840*2160;
    internal const VkFormatFeatureFlags RequiredFeatures=VkFormatFeatureFlags.ColorAttachmentBit|VkFormatFeatureFlags.ColorAttachmentBlendBit|VkFormatFeatureFlags.SampledImageBit;
    internal static bool Parse(string? value,VkSampleCountFlags samples)
    {
        var enabled=value switch{null or "" or "0" or "off"=>false,"1"=>true,_=>throw new InvalidDataException($"{Variable}='{value}': use 0, off or 1.")};
        if(enabled&&samples!=SceneMultisampling.Off)throw new InvalidDataException($"{Variable}=1 currently requires PLANETARY_MSAA=off (native 1x); no silent sample change.");
        return enabled;
    }
    internal static void CheckExtent(int width,int height)
    {
        if(width<=0||height<=0||(long)width*height>MaxPixels)throw new InvalidDataException("HDR prototype supports at most 3840x2160 pixels (native resolution).");
    }
    internal static VkAttachmentDescription[] Attachments(VkFormat depth)
    {
        var a=SceneMultisampling.Attachments(Format,depth,SceneMultisampling.Off);
        a[0]=a[0] with{FinalLayout=VkImageLayout.ShaderReadOnlyOptimal};
        return a;
    }
    internal static VkSubpassDependency[] Dependencies()=>[
        new(){SrcSubpass=VK.SUBPASS_EXTERNAL,DstSubpass=0,
            SrcStageMask=VkPipelineStageFlags.TopOfPipeBit,
            DstStageMask=VkPipelineStageFlags.ColorAttachmentOutputBit|VkPipelineStageFlags.EarlyFragmentTestsBit,
            DstAccessMask=VkAccessFlags.ColorAttachmentWriteBit|VkAccessFlags.DepthStencilAttachmentWriteBit},
        new(){SrcSubpass=0,DstSubpass=VK.SUBPASS_EXTERNAL,
            SrcStageMask=VkPipelineStageFlags.ColorAttachmentOutputBit,DstStageMask=VkPipelineStageFlags.FragmentShaderBit,
            SrcAccessMask=VkAccessFlags.ColorAttachmentWriteBit,DstAccessMask=VkAccessFlags.ShaderReadBit}];
    // A StageMesh has fixed LOD and painted ranges. Keep them bit-for-bit:
    // replace screen-label triangles by invisible degenerate triples in the
    // world upload and render their original vertices after tone mapping.
    internal static (StageMesh World,Vertex[] Labels) SeparateLabels(StageMesh source)
    {
        ImmutableArray<Vertex>.Builder? world=null;var labels=new List<Vertex>();
        var v=source.Vertices;
        for(int i=0;i+2<v.Length;i+=3)
        {
            if(v[i].Normal!=Vector3.Zero||v[i+1].Normal!=Vector3.Zero||v[i+2].Normal!=Vector3.Zero)continue;
            world??=v.ToBuilder();
            var hidden=new Vertex(Vector3.Zero,Vector3.UnitY,Vector3.Zero);
            for(int j=0;j<3;j++){labels.Add(v[i+j]);world[i+j]=hidden;}
        }
        return (world is null?source:new StageMesh(world.ToImmutable(),source.Lod,source.Painted),[..labels]);
    }
}
internal sealed class HdrCompositeUnsupportedException(string message):NotSupportedException(message);

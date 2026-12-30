using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>Opt-in, native-resolution scene-referred HDR contract (not HDR monitor output).
/// The composite consumes a floating color image, then draws an independent LDR HUD.</summary>
internal static class HdrComposite
{
    internal const string Variable="PLANETARY_HDR_COMPOSITE";
    /// <summary>The whole picture as a camera set for the ground would show it: one exposure for the sky, the ground, the stones and the robots, and
    /// highlights that bend before white. Off when absent. It uses the floating picture of the composite, without its curve and its glow.</summary>
    internal const string ClearVariable="PLANETARY_CLEAR_LIGHT";
    internal const float ClearLight=3.6f; // so that the ground at the Jezero arrival is as clear as in a Navcam picture (sol 709), whose own exposure is not known
    internal const VkFormat Format=VkFormat.R16G16B16A16SFloat;
    internal const VkImageUsageFlags ColorUsage=VkImageUsageFlags.ColorAttachmentBit|VkImageUsageFlags.SampledBit;
    internal const int MaxPixels=3840*2160;
    internal const VkFormatFeatureFlags RequiredFeatures=VkFormatFeatureFlags.ColorAttachmentBit|VkFormatFeatureFlags.ColorAttachmentBlendBit|VkFormatFeatureFlags.SampledImageBit;
    /// <summary>How many times brighter, or 0 when the setting is off.</summary>
    internal static float ParseClear(string? value)=>value switch
    {
        null or "" or "0" or "off"=>0,"1"=>ClearLight,
        _=>float.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var times)&&times is >1 and <=4?times:throw new InvalidDataException($"{ClearVariable}='{value}': use 0, off, 1, or a number above 1 up to 4.")
    };
    internal static string ClearDefine(float times)=>times>0?"#define CLEAR_LIGHT\n":"";
    /// <summary>What NASA calls white-balanced: the whole picture as under the Earth's daylight, instead of what an eye would see on Mars. One gain a
    /// colour, chosen so that the sky at the Jezero arrival has the mean hue of the sky in three pictures published so (PIA16800, PIA20284,
    /// PIA16768), and so that its ground is as clear as before. It is a way to show a picture: no light and no ground of the scene changes.</summary>
    internal static readonly Vector3 EarthWhites=new(.84f,1.05f,1.5f);
    /// <summary>What the picture is multiplied by before its highlights bend.</summary>
    /// <param name="atMost">How far the place lets it go.</param>
    internal static Vector4 Exposure(float times,float atMost,bool earthWhites)=>new(MathF.Min(times,atMost)*(earthWhites?EarthWhites:Vector3.One),0);
    /// <summary>Whether the scene goes through a floating picture: for the composite, or for the clear light. Not both: each has its own curve.</summary>
    internal static bool Parse(string? value,string? clear,VkSampleCountFlags samples)
    {
        if(ParseClear(clear)<=0)return Parse(value,samples);
        if(Parse(value,SceneMultisampling.Off))throw new InvalidDataException($"{ClearVariable} and {Variable} each set the picture's curve: use one.");
        return true; // with one sample or two: the samples are averaged before the curve
    }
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
    /// <summary>The scene's pass. With several samples, the picture that the curve reads is the third attachment, which gets their average.</summary>
    internal static VkAttachmentDescription[] Attachments(VkFormat depth,VkSampleCountFlags samples=SceneMultisampling.Off)
    {
        var a=SceneMultisampling.Attachments(Format,depth,samples);
        var read=samples==SceneMultisampling.Off?0:2;
        a[read]=a[read] with{FinalLayout=VkImageLayout.ShaderReadOnlyOptimal};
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

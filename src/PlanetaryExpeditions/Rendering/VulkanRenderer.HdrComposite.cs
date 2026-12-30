using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly bool hdrEnabled;
    private float hdrClear; // times brighter, 0 when off

    /// <summary>Whether the colours of the picture can be changed: only with the clear light, which draws the scene apart first.</summary>
    internal bool HasEarthWhites=>hdrClear>0;

    /// <summary>The picture white-balanced as NASA publishes some, from the next frame on. It stays from place to place, and is off at the start.</summary>
    internal bool EarthWhites{get;set;}
    private VkRenderPass hdrDisplayPass;
    private VkPipeline hdrCompositePipeline,hdrHudPipeline;
    private VkPipelineLayout hdrCompositeLayout;
    private DescriptorSetLayoutEx? hdrSetLayout;
    private DescriptorPoolEx? hdrPool;
    private VkSampler hdrSampler;
    private GpuMesh? hdrStageLabels;
    private sealed record HdrTarget(VkImage Color,VkDeviceMemory ColorMemory,VkImageView ColorView,
        VkImage Depth,VkDeviceMemory DepthMemory,VkImageView DepthView,VkFramebuffer Framebuffer,VkDescriptorSet Descriptor,
        (VkImage Image,VkDeviceMemory Memory,VkImageView View)? Samples);
    private HdrTarget[] hdrTargets=[];
    private VkRenderPass DisplayPass=>hdrEnabled?hdrDisplayPass:renderPass;
    private VkPipeline DisplayHudPipeline=>hdrEnabled?hdrHudPipeline:Wireframe?wirePipeline!.Value:moonDestination is not null?airlessPipeline:pipeline;

    private void ValidateHdrExtent(VkExtent2D size)
    {
        if(!hdrEnabled)return;
        try{HdrComposite.CheckExtent(size.Width,size.Height);}
        catch(InvalidDataException e){throw new HdrCompositeUnsupportedException(e.Message);}
    }
    private static VkRenderPass CreateHdrScenePass(Device device,VkSampleCountFlags samples)
    {
        var attachments=HdrComposite.Attachments(DepthFormat,samples);
        var average=new VkAttachmentReference{Attachment=2,Layout=VkImageLayout.ColorAttachmentOptimal};
        var dependencies=HdrComposite.Dependencies();
        var color=new VkAttachmentReference{Attachment=0,Layout=VkImageLayout.ColorAttachmentOptimal};
        var depth=new VkAttachmentReference{Attachment=1,Layout=VkImageLayout.DepthStencilAttachmentOptimal};
        var subpass=new VkSubpassDescription{PipelineBindPoint=VkPipelineBindPoint.Graphics,ColorAttachmentCount=1,ColorAttachments=&color,
            ResolveAttachments=samples==SceneMultisampling.Off?null:&average,DepthStencilAttachment=&depth};
        fixed(VkAttachmentDescription* a=attachments)
        fixed(VkSubpassDependency* d=dependencies)
            return device.CreateRenderPass(new VkRenderPassCreateInfo{AttachmentCount=attachments.Length,Attachments=a,SubpassCount=1,Subpasses=&subpass,DependencyCount=dependencies.Length,Dependencies=d},null);
    }

    // Persistent objects are independent of window size. Called before
    // swapchain creation so targets can allocate their descriptor sets.
    private void InitializeHdrComposite()
    {
        if(!hdrEnabled)return;
        hdrDisplayPass=CreateRenderPass(device,SceneMultisampling.Off);
        hdrSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo{Bindings=[new VkDescriptorSetLayoutBinding{
            Binding=0,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,StageFlags=VkShaderStageFlags.FragmentBit}]},null);
        hdrClear=HdrComposite.ParseClear(Environment.GetEnvironmentVariable(HdrComposite.ClearVariable));
        hdrCompositeLayout=device.CreatePipelineLayout([hdrSetLayout],hdrClear>0?[new VkPushConstantRange{StageFlags=VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<System.Numerics.Vector4>()}]:[],null);
        // Nearest samples at exact texel offsets; no unverified linear-filter feature.
        hdrSampler=device.CreateSampler(new VkSamplerCreateInfo{MagFilter=VkFilter.Nearest,MinFilter=VkFilter.Nearest,
            AddressModeU=VkSamplerAddressMode.ClampToEdge,AddressModeV=VkSamplerAddressMode.ClampToEdge,AddressModeW=VkSamplerAddressMode.ClampToEdge,
            MaxAnisotropy=1f},null);
        var vs=Shader(device,ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"hdr-composite.vert"),ShaderKind.VertexShader));
        try
        {
            var clear=HdrComposite.ParseClear(Environment.GetEnvironmentVariable(HdrComposite.ClearVariable));
            var fs=Shader(device,ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"hdr-composite.frag"),ShaderKind.FragmentShader,source=>source.Insert(source.IndexOf('\n')+1,HdrComposite.ClearDefine(clear))));
            try{hdrCompositePipeline=Pipeline(device,hdrCompositeLayout,hdrDisplayPass,vs,fs,vertexless:true,oneSample:true);}
            finally{device.DestroyShaderModule(fs,null);}
        }
        finally{device.DestroyShaderModule(vs,null);}
        if(HdrComposite.ParseClear(Environment.GetEnvironmentVariable(HdrComposite.ClearVariable)) is >0 and var times)
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,$"CLEAR LIGHT on: the whole picture {times:0.##} times brighter, as a camera's exposure, highlights bent before white. Chosen by eye; no light of the scene changes."));
        else Console.WriteLine("HDR COMPOSITE on: RGBA16F native 1x scene, ACES-like fit, bounded 12-tap highlight bloom, sRGB display, native post-composite HUD. Illustrative exposure; no HDR-monitor output.");
    }
    private void InitializeHdrHud(TerrainShaders shaders)
    {
        if(!hdrEnabled)return;
        var fs=Shader(device,shaders.Fragment);
        try{hdrHudPipeline=Pipeline(device,layout,hdrDisplayPass,vertexModule,fs,oneSample:true);}
        finally{device.DestroyShaderModule(fs,null);}
    }

    private void CreateHdrTargets()
    {
        if(!hdrEnabled)return;
        HdrComposite.CheckExtent(extent.Width,extent.Height);
        hdrPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo{MaxSets=FramesInFlight,
            PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=FramesInFlight}]},null);
        var targets=new List<HdrTarget>();
        var targetViews=stackalloc VkImageView[3];
        try
        {
            for(int slot=0;slot<FramesInFlight;slot++)
            {
                // Private per-fence-slot scene color and depth, never shared across pending frames.
                var color=CreateHdrImage(HdrComposite.Format,HdrComposite.ColorUsage,VkImageAspectFlags.ColorBit);
                (VkImage Image,VkDeviceMemory Memory,VkImageView View)? depth=null,many=null;
                VkFramebuffer? fb=null;
                try
                {
                    depth=CreateHdrImage(DepthFormat,VkImageUsageFlags.DepthStencilAttachmentBit,VkImageAspectFlags.DepthBit,sceneSamples);
                    if(Multisampled)many=CreateHdrImage(HdrComposite.Format,SceneMultisampling.ColorUsage,VkImageAspectFlags.ColorBit,sceneSamples);
                    targetViews[0]=many?.View??color.View;targetViews[1]=depth.Value.View;targetViews[2]=color.View; // the third is read only when multisampled
                    fb=device.CreateFramebuffer(new VkFramebufferCreateInfo{RenderPass=renderPass,AttachmentCount=Multisampled?3:2,Attachments=targetViews,
                        Width=extent.Width,Height=extent.Height,Layers=1},null);
                    var descriptor=device.AllocateDescriptorSet(hdrPool,hdrSetLayout!);
                    var info=new VkDescriptorImageInfo{Sampler=hdrSampler,ImageView=color.View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
                    device.UpdateDescriptorSets([new VkWriteDescriptorSet{DstSet=descriptor,DstBinding=0,DescriptorCount=1,
                        DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
                    targets.Add(new(color.Image,color.Memory,color.View,depth.Value.Image,depth.Value.Memory,depth.Value.View,fb.Value,descriptor,many));
                }
                catch
                {
                    if(fb is {} framebuffer)device.DestroyFramebuffer(framebuffer,null);
                    if(many is {} m)DestroyHdrImage(m.Image,m.Memory,m.View);
                    if(depth is {} d)DestroyHdrImage(d.Image,d.Memory,d.View);
                    DestroyHdrImage(color.Image,color.Memory,color.View);
                    throw;
                }
            }
            hdrTargets=[..targets];
        }
        catch
        {
            foreach(var t in targets)DestroyHdrTarget(t);
            hdrPool.Dispose();hdrPool=null;throw;
        }
    }
    private (VkImage Image,VkDeviceMemory Memory,VkImageView View) CreateHdrImage(VkFormat format,VkImageUsageFlags usage,VkImageAspectFlags aspect,VkSampleCountFlags samples=SceneMultisampling.Off)
    {
        var image=device.CreateImage(DepthImage(extent.Width,extent.Height) with{Format=format,Usage=usage,Samples=samples},null);
        VkDeviceMemory? memory=null;
        try
        {
            memory=device.AllocateMemory(physical,image,VkMemoryPropertyFlags.DeviceLocalBit,null);
            device.BindImageMemory(image,memory.Value,ByteSize.Zero);
            var view=device.CreateImageView(View(image,format,aspect),null);
            return(image,memory.Value,view);
        }
        catch
        {
            device.DestroyImage(image,null);
            if(memory is {} m)device.FreeMemory(m,null);
            throw;
        }
    }
    private void DestroyHdrImage(VkImage image,VkDeviceMemory memory,VkImageView view)
    {device.DestroyImageView(view,null);device.DestroyImage(image,null);device.FreeMemory(memory,null);}
    private void DestroyHdrTarget(HdrTarget t)
    {device.DestroyFramebuffer(t.Framebuffer,null);DestroyHdrImage(t.Color,t.ColorMemory,t.ColorView);DestroyHdrImage(t.Depth,t.DepthMemory,t.DepthView);
        if(t.Samples is {} m)DestroyHdrImage(m.Image,m.Memory,m.View);}
    private void DestroyHdrTargets()
    {
        if(!hdrEnabled)return;
        hdrPool?.Dispose();hdrPool=null;
        foreach(var t in hdrTargets)DestroyHdrTarget(t);
        hdrTargets=[];
    }
    private void DestroyHdrComposite()
    {
        if(!hdrEnabled)return;
        Destroy(hdrStageLabels);
        device.DestroyPipeline(hdrHudPipeline,null);
        device.DestroyPipeline(hdrCompositePipeline,null);
        device.DestroyPipelineLayout(hdrCompositeLayout,null);
        hdrSetLayout?.Dispose();
        device.DestroySampler(hdrSampler,null);
        device.DestroyRenderPass(hdrDisplayPass,null);
    }

    // End the HDR world pass, sample its stored linear color, then use the
    // ordinary sRGB window pass for all screen overlays at native resolution.
    private void BeginHdrDisplay(CommandBuffer cb,int slot,int imageIndex,TerrainPush push)
    {
        if(!hdrEnabled)return;
        cb.EndRenderPass();
        var clears=stackalloc VkClearValue[2];
        clears[0]=new(){Color=new VkClearColorValue{Float32=default}};
        clears[1]=new(){DepthStencil=new VkClearDepthStencilValue{Depth=1f}};
        cb.BeginRenderPass(new VkRenderPassBeginInfo{RenderPass=hdrDisplayPass,Framebuffer=framebuffers[imageIndex],
            RenderArea=new VkRect2D{Extent=extent},ClearValueCount=2,ClearValues=clears},VkSubpassContents.Inline);
        SetArea(cb,extent);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,hdrCompositePipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,hdrCompositeLayout,0,[hdrTargets[slot].Descriptor],[]);
        if(hdrClear>0){var exposure=HdrComposite.Exposure(hdrClear,placeExposure,EarthWhites);cb.PushConstants(hdrCompositeLayout,VkShaderStageFlags.FragmentBit,0,new ReadOnlySpan<byte>(&exposure,sizeof(System.Numerics.Vector4)));}
        cb.Draw(3,1,0,0);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,hdrHudPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,TerrainShaderBindings.ShadowSet,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,0,new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
    }
}

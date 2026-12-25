using System.Numerics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>
/// Offscreen near-input diagnostic, not a renderer mode or an upscaler.
/// One opaque ground and mover, 1x, four aligned MRTs and a private depth test.
/// The normal application never allocates these resources.
/// </summary>
internal static unsafe class NearInputGpuWitness
{
    private const int W=NearInputWitness.Width, H=NearInputWitness.Height;
    private static readonly VkExtent2D Extent = new() { Width=W, Height=H };
    private static readonly VkFormat[] Formats = [VkFormat.R32G32SFloat, VkFormat.R32SFloat, VkFormat.R32G32B32A32SFloat, VkFormat.R32UInt, VkFormat.D32SFloat];
    private static readonly int[] PixelSizes = [8,4,16,4];
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct VertexData(Vector3 position, Vector4 now, Vector4 before)
    {
        public readonly Vector3 Position=position;
        public readonly Vector4 Now=now;
        public readonly Vector4 Before=before;
    }
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Uniform(Matrix4x4 raster, Matrix4x4 current, Matrix4x4 previous, Vector4 size)
    {
        public readonly Matrix4x4 Raster=raster, Current=current, Previous=previous;
        public readonly Vector4 Size=size;
    }
    private record struct ImageHandle(VkImage Image, VkImageView View);
    private record struct BufferHandle(VkBuffer Buffer, VkDeviceMemory Memory);

    internal static int Run(string folder) => RunCore(folder,null);
    internal static int RunMaterial(string materialFolder)
    {
        try
        {
            var model=NeuralMaterialCoupon.Load(materialFolder);
            Console.WriteLine("NEURAL weights SHA256="+NeuralMaterialCoupon.Hash(materialFolder));
            return RunCore(Path.Combine(materialFolder,"..","temporal-contract"),model);
        }
        catch(Exception ex) { Console.Error.WriteLine($"NEURAL ERROR {ex}"); return 1; }
    }

    private static int RunCore(string folder,NeuralMaterialCoupon? model)
    {
        try
        {
            if(sizeof(VertexData)!=44 || Marshal.OffsetOf<VertexData>(nameof(VertexData.Now)).ToInt32()!=12 || Marshal.OffsetOf<VertexData>(nameof(VertexData.Before)).ToInt32()!=28 || sizeof(Uniform)!=208)
                throw new InvalidOperationException("Temporal vertex or std140 uniform layout does not match GLSL.");
            var vert=ShaderSources.Compile(Path.Combine(folder,"motion.vert"),ShaderKind.VertexShader,s=>s.Replace("#version 450","#version 450\n#define NEAR_WITNESS\n#define MOVING_PART"+(model is null?"":"\n#define NEURAL_COUPON")));
            var frag=ShaderSources.Compile(Path.Combine(folder,"near-input.frag"),ShaderKind.FragmentShader);
            using var instance=Vulkan.CreateInstance(new Instance.CreateInfo { AppInfo=new VkApplicationInfo { ApiVersion=(1<<22)|(3<<12) }, EnabledExtensions=[], EnabledLayers=[] });
            foreach(var physical in instance.PhysicalDevices.OrderBy(p=>p.GetProperties().DeviceType==VkPhysicalDeviceType.DiscreteGpu?0:1))
            {
                var queues=new VkQueueFamilyProperties[physical.GetQueueFamilyProperties_Count()];
                physical.GetQueueFamilyProperties_Write(queues);
                int family=Array.FindIndex(queues,q=>q.QueueFlags.HasFlag(VkQueueFlags.GraphicsBit));
                if(family<0) continue;
                var properties=physical.GetProperties();
                if(properties.Limits.MaxColorAttachments<4) continue;
                Console.WriteLine($"GPU NEAR: {properties.DeviceType}, queue {family}");
                if(model is null) Render(physical,family,vert,frag);
                else
                {
                    Render(physical,family,vert,model.CompileFragment(folder,false),model,false);
                    Render(physical,family,vert,model.CompileFragment(folder,true),model,true);
                    Console.WriteLine("GPU NEURAL COUPON PASS (FP32 shader, synthetic material, no Tensor/DLAA or timing claim)");
                }
                return 0;
            }
            Console.WriteLine("GPU NEAR NOT_MEASURED: no graphics queue with four color attachments");
            return 3;
        }
        catch(Exception ex) { Console.Error.WriteLine($"GPU NEAR ERROR {ex}"); return 1; }
    }

    private static void Render(PhysicalDevice physical,int family,byte[] vert,byte[] frag,NeuralMaterialCoupon? model=null,bool neural=false)
    {
        var cleanup=new Stack<Action>();
        float priority=1;
        var queueInfo=new VkDeviceQueueCreateInfo {QueueFamilyIndex=family, QueueCount=1, QueuePriorities=&priority};
        var device=physical.CreateDevice(new Device.CreateInfo { Extensions=[], QueueCreateInfos=new ReadOnlySpan<VkDeviceQueueCreateInfo>(&queueInfo,1) });
        try
        {
            var queue=device.GetQueue(family,0);
            const VkImageUsageFlags colors=VkImageUsageFlags.ColorAttachmentBit|VkImageUsageFlags.TransferSrcBit;
            var images=Formats.Select((format,index)=>CreateImage(format,index==4 ? VkImageUsageFlags.DepthStencilAttachmentBit : colors)).ToArray();
            var readbacks=PixelSizes.Select(s=>CreateBuffer(W*H*s,VkBufferUsageFlags.TransferDstBit)).ToArray();
            var uniforms=CreateBuffer(sizeof(Uniform),VkBufferUsageFlags.UniformBufferBit);
            var vertices=CreateBuffer(12*sizeof(VertexData),VkBufferUsageFlags.VertexBufferBit);

            var descSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo {
                Bindings=[new VkDescriptorSetLayoutBinding {Binding=0,DescriptorCount=1,DescriptorType=VkDescriptorType.UniformBuffer,StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit}]},null);
            cleanup.Push(()=>device.DestroyDescriptorSetLayout(descSetLayout,null));
            var descPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo { MaxSets=1,PoolSizes=[new VkDescriptorPoolSize {Type=VkDescriptorType.UniformBuffer,DescriptorCount=1}]},null);
            cleanup.Push(()=>device.DestroyDescriptorPool(descPool,null));
            var set=device.AllocateDescriptorSet(descPool,descSetLayout);
            var uInfo=new VkDescriptorBufferInfo { Buffer=uniforms.Buffer, Range=ByteSize.Of<Uniform>() };
            device.UpdateDescriptorSets([new VkWriteDescriptorSet {DstSet=set,DstBinding=0,DescriptorCount=1,DescriptorType=VkDescriptorType.UniformBuffer,BufferInfo=&uInfo}],[]);
            var layout=device.CreatePipelineLayout([descSetLayout],[],null);
            cleanup.Push(()=>device.DestroyPipelineLayout(layout,null));
            var pass=Pass(device);
            cleanup.Push(()=>device.DestroyRenderPass(pass,null));
            var views=images.Select(x=>x.View).ToArray();
            VkFramebuffer fb;
            fixed(VkImageView* pv=views)
                fb=device.CreateFramebuffer(new VkFramebufferCreateInfo {RenderPass=pass,AttachmentCount=views.Length,Attachments=pv,Width=W,Height=H,Layers=1},null);
            cleanup.Push(()=>device.DestroyFramebuffer(fb,null));
            var vs=Shader(device,vert);cleanup.Push(()=>device.DestroyShaderModule(vs,null));
            var fs=Shader(device,frag);cleanup.Push(()=>device.DestroyShaderModule(fs,null));
            var pipeline=Pipeline(device,layout,pass,vs,fs);
            cleanup.Push(()=>device.DestroyPipeline(pipeline,null));
            var pool=device.CreateCommandPool(new VkCommandPoolCreateInfo {QueueFamilyIndex=family},null);
            cleanup.Push(()=>device.DestroyCommandPool(pool,null));
            var cb=device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo {CommandPool=pool,Level=VkCommandBufferLevel.Primary});
            var fence=device.CreateFence(new VkFenceCreateInfo(),null);
            cleanup.Push(()=>device.DestroyFence(fence,null));
            byte[][]? preHud=null;
            var clears=stackalloc VkClearValue[5];
            foreach(var (eye,moved,name) in new[] {(0f,0f,"still"),(1f,0f,"pan"),(0f,1f,"mover"),(0f,1f,"identical scene repeat")})
            {
                var frame=NearInputWitness.Pair(0,eye,moved);
                Upload(uniforms,new Uniform(frame.RasterNear,frame.View.Near,frame.Previous,new Vector4(W,H,0,0)));
                var data=NearInputWitness.Scene(moved).SelectMany(q=> {
                    Vector3[] p=[new(-q.Half.X,-q.Half.Y,q.Z),new(q.Half.X,-q.Half.Y,q.Z),new(q.Half.X,q.Half.Y,q.Z),new(-q.Half.X,q.Half.Y,q.Z)];
                    return new[]{0,1,2,0,2,3}.Select(i=>new VertexData(p[i],new(q.NowX,0,0,0),new(q.BeforeX,0,0,0)));
                }).ToArray();
                UploadArray(vertices,data);
                device.ResetFences([fence]);
                device.ResetCommandPool(pool,VkCommandPoolResetFlags.None);
                cb.Begin(new VkCommandBufferBeginInfo { Flags=VkCommandBufferUsageFlags.OneTimeSubmitBit });

                for(int i=0;i<4;i++) clears[i]=default;
                clears[1]=new VkClearValue {Color=new VkClearColorValue {Float32=new float4(1,0,0,0)}};
                clears[4]=new VkClearValue {DepthStencil=new VkClearDepthStencilValue {Depth=1f}};
                cb.BeginRenderPass(new VkRenderPassBeginInfo {RenderPass=pass,Framebuffer=fb,RenderArea=new VkRect2D {Extent=Extent},ClearValues=clears,ClearValueCount=5},VkSubpassContents.Inline);
                cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
                cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[set],[]);
                cb.SetViewport(0,[new VkViewport {Width=W,Height=H,MinDepth=0,MaxDepth=1}]);
                cb.SetScissor(0,[new VkRect2D {Extent=Extent}]);
                cb.BindVertexBuffer(0,vertices.Buffer);
                cb.Draw(6,1,0,0);
                cb.Draw(6,1,6,1);
                cb.EndRenderPass();
                for(int i=0;i<4;i++)
                    cb.CopyImageToBuffer(images[i].Image,VkImageLayout.TransferSrcOptimal,readbacks[i].Buffer,[new VkBufferImageCopy {
                        ImageSubresource=new VkImageSubresourceLayers {AspectMask=VkImageAspectFlags.ColorBit,LayerCount=1},
                        ImageExtent=new VkExtent3D {Width=W,Height=H,Depth=1}}]);
                cb.PipelineBarrier(VkPipelineStageFlags.TransferBit,VkPipelineStageFlags.HostBit,VkDependencyFlags.None,[new VkMemoryBarrier {SrcAccessMask=VkAccessFlags.TransferWriteBit,DstAccessMask=VkAccessFlags.HostReadBit}],[],[]);
                cb.End();
                var handle=cb.Handle;
                queue.Submit([new VkSubmitInfo {CommandBufferCount=1,CommandBuffers=&handle}],fence);
                device.WaitIdle();
                var bytes=readbacks.Select((b,i)=>Read(b,W*H*PixelSizes[i])).ToArray();
                var motion=MemoryMarshal.Cast<byte,Vector2>(bytes[0]);
                var depth=MemoryMarshal.Cast<byte,float>(bytes[1]);
                var colorsRead=MemoryMarshal.Cast<byte,Vector4>(bytes[2]);
                var ids=MemoryMarshal.Cast<byte,uint>(bytes[3]);
                int count=0,covered=0;
                var material=model is null?null:new NeuralMaterialCoupon.Readback(model,neural);
                for(int y=3;y<H;y+=7) for(int x=3;x<W;x+=7)
                {
                    int index=y*W+x;
                    var actual=new NearInputWitness.Sample(ids[index],colorsRead[index],depth[index],motion[index]);
                    var expected=NearInputWitness.Oracle(new Vector2(x+.5f,y+.5f),frame.Jitter,0,eye,moved);
                    if(material is not null && expected.Id==1)
                    {
                        material.Observe(actual.Color,x,y,frame.Jitter,eye);
                        expected=expected with {Color=actual.Color}; // color independently verified by the ledger
                    }
                    if(!NearInputWitness.Same(actual,expected)) throw new InvalidOperationException($"{name} pixel {x},{y}: {actual} != {expected}");
                    count++;if(actual.Id!=0) covered++;
                }
                Console.WriteLine($"GPU NEAR PASS {name}: {count} pixels, {covered} covered, actual four attachment readbacks");
                material?.Report(name);
                if(name=="mover") preHud=bytes;
                if(name=="identical scene repeat")
                {
                    if(preHud is null || !bytes.Zip(preHud).All(pair=>pair.First.AsSpan().SequenceEqual(pair.Second)))
                        throw new InvalidOperationException("Different pre-composition MRT data for identical scene.");
                    Console.WriteLine("GPU NEAR PASS exact repeated pre-composition attachments (HUD renderer not attached)");
                }
            }
            Console.WriteLine("GPU NEAR WITNESS PASS (near-only offscreen; far/sky/HUD renderer and DLAA NOT_MEASURED)");
            ImageHandle CreateImage(VkFormat format,VkImageUsageFlags usage)
            {
                var image=device.CreateImage(new VkImageCreateInfo {ImageType=VkImageType._2D,Format=format,Extent=new VkExtent3D {Width=W,Height=H,Depth=1},MipLevels=1,ArrayLayers=1,Samples=VkSampleCountFlags._1Bit,Tiling=VkImageTiling.Optimal,Usage=usage,SharingMode=VkSharingMode.Exclusive,InitialLayout=VkImageLayout.Undefined},null);
                VkDeviceMemory memory;
                try { memory=device.AllocateMemory(physical,image,VkMemoryPropertyFlags.DeviceLocalBit,null); }
                catch {device.DestroyImage(image,null);throw;}
                cleanup.Push(()=>{device.DestroyImage(image,null);device.FreeMemory(memory,null);});
                device.BindImageMemory(image,memory,ByteSize.Zero);
                var aspect=usage.HasFlag(VkImageUsageFlags.DepthStencilAttachmentBit)?VkImageAspectFlags.DepthBit:VkImageAspectFlags.ColorBit;
                var view=device.CreateImageView(new VkImageViewCreateInfo {Image=image,ViewType=VkImageViewType._2D,Format=format,SubresourceRange=new VkImageSubresourceRange {AspectMask=aspect,LevelCount=1,LayerCount=1}},null);
                cleanup.Push(()=>device.DestroyImageView(view,null));
                return new(image,view);
            }
            BufferHandle CreateBuffer(int size,VkBufferUsageFlags usage)
            {
                var buffer=device.CreateBuffer(new VkBufferCreateInfo {Size=new ByteSize((nuint)size),Usage=usage,SharingMode=VkSharingMode.Exclusive},null);
                VkDeviceMemory memory;
                try {memory=device.AllocateMemory(physical,buffer,VkMemoryPropertyFlags.HostVisibleBit|VkMemoryPropertyFlags.HostCoherentBit,null);}
                catch {device.DestroyBuffer(buffer,null);throw;}
                cleanup.Push(()=>{device.DestroyBuffer(buffer,null);device.FreeMemory(memory,null);});
                device.BindBufferMemory(buffer,memory,ByteSize.Zero);
                return new(buffer,memory);
            }
            void Upload<T>(BufferHandle b,T item) where T:unmanaged => UploadArray(b,new[]{item});
            void UploadArray<T>(BufferHandle b,T[] items) where T:unmanaged
            {
                var pointer=device.MapMemory<T>(new MapInfo(b.Memory){Region=new MapRegion {Size=new ByteSize((nuint)(items.Length*sizeof(T)))}});
                try {items.AsSpan().CopyTo(new Span<T>((T*)pointer,items.Length));} finally {device.UnmapMemory(b.Memory);}
            }
            byte[] Read(BufferHandle b,int size)
            {
                var pointer=device.MapMemory<byte>(new MapInfo(b.Memory){Region=new MapRegion {Size=new ByteSize((nuint)size)}});
                try{return new ReadOnlySpan<byte>((byte*)pointer,size).ToArray();}finally{device.UnmapMemory(b.Memory);}
            }
        }
        finally
        {
            device.WaitIdle();
            while(cleanup.TryPop(out var undo)) undo();
            device.Dispose();
        }
    }

    private static VkShaderModule Shader(Device device,byte[] spirv)
    {
        fixed(byte* code=spirv) return device.CreateShaderModule(new VkShaderModuleCreateInfo {CodeSize=(ByteSize64)(nuint)spirv.Length,Code=(int*)code},null);
    }
    private static VkRenderPass Pass(Device device)
    {
        var attachments=Formats.Select((format,index)=>new VkAttachmentDescription {Format=format,Samples=VkSampleCountFlags._1Bit,LoadOp=VkAttachmentLoadOp.Clear,StoreOp=index==4?VkAttachmentStoreOp.DontCare:VkAttachmentStoreOp.Store,StencilLoadOp=VkAttachmentLoadOp.DontCare,StencilStoreOp=VkAttachmentStoreOp.DontCare,InitialLayout=VkImageLayout.Undefined,FinalLayout=index==4?VkImageLayout.DepthStencilAttachmentOptimal:VkImageLayout.TransferSrcOptimal}).ToArray();
        var refs=stackalloc VkAttachmentReference[4];for(int i=0;i<4;i++)refs[i]=new VkAttachmentReference {Attachment=i,Layout=VkImageLayout.ColorAttachmentOptimal};
        var depth=new VkAttachmentReference {Attachment=4,Layout=VkImageLayout.DepthStencilAttachmentOptimal};
        var subpass=new VkSubpassDescription {PipelineBindPoint=VkPipelineBindPoint.Graphics,ColorAttachmentCount=4,ColorAttachments=refs,DepthStencilAttachment=&depth};
        var dependency=new VkSubpassDependency {SrcSubpass=0,DstSubpass=VK.SUBPASS_EXTERNAL,SrcStageMask=VkPipelineStageFlags.ColorAttachmentOutputBit,DstStageMask=VkPipelineStageFlags.TransferBit,SrcAccessMask=VkAccessFlags.ColorAttachmentWriteBit,DstAccessMask=VkAccessFlags.TransferReadBit};
        fixed(VkAttachmentDescription* a=attachments)
            return device.CreateRenderPass(new VkRenderPassCreateInfo {AttachmentCount=5,Attachments=a,SubpassCount=1,Subpasses=&subpass,DependencyCount=1,Dependencies=&dependency},null);
    }

    private static VkPipeline Pipeline(Device device,VkPipelineLayout layout,VkRenderPass pass,VkShaderModule vert,VkShaderModule frag)
    {
        fixed(byte* entry="main\0"u8)
        {
            var stages=stackalloc VkPipelineShaderStageCreateInfo[] {new(){Stage=VkShaderStageFlags.VertexBit,Module=vert,Name=entry},new(){Stage=VkShaderStageFlags.FragmentBit,Module=frag,Name=entry}};
            var binding=new VkVertexInputBindingDescription {Binding=0,Stride=ByteSize.Of<VertexData>(),InputRate=VkVertexInputRate.Vertex};
            var attributes=stackalloc VkVertexInputAttributeDescription[] {
                new(){Location=0,Binding=0,Format=VkFormat.R32G32B32SFloat,Offset=ByteSize.Zero},
                new(){Location=3,Binding=0,Format=VkFormat.R32G32B32A32SFloat,Offset=new ByteSize(12)},
                new(){Location=4,Binding=0,Format=VkFormat.R32G32B32A32SFloat,Offset=new ByteSize(28)}};
            var input=new VkPipelineVertexInputStateCreateInfo {VertexBindingDescriptionCount=1,VertexBindingDescriptions=&binding,VertexAttributeDescriptionCount=3,VertexAttributeDescriptions=attributes};
            var assembly=new VkPipelineInputAssemblyStateCreateInfo {Topology=VkPrimitiveTopology.TriangleList};
            var viewport=new VkPipelineViewportStateCreateInfo {ViewportCount=1,ScissorCount=1};
            var raster=new VkPipelineRasterizationStateCreateInfo {PolygonMode=VkPolygonMode.Fill,CullMode=VkCullModeFlags.None,FrontFace=VkFrontFace.CounterClockwise,LineWidth=1};
            var multi=new VkPipelineMultisampleStateCreateInfo {RasterizationSamples=VkSampleCountFlags._1Bit};
            var depth=new VkPipelineDepthStencilStateCreateInfo {DepthTestEnable=true,DepthWriteEnable=true,DepthCompareOp=VkCompareOp.Less};
            var blends=stackalloc VkPipelineColorBlendAttachmentState[4];for(int i=0;i<4;i++)blends[i]=new VkPipelineColorBlendAttachmentState {ColorWriteMask=VkColorComponentFlags.RBit|VkColorComponentFlags.GBit|VkColorComponentFlags.BBit|VkColorComponentFlags.ABit};
            var blend=new VkPipelineColorBlendStateCreateInfo {AttachmentCount=4,Attachments=blends};
            var states=stackalloc VkDynamicState[]{VkDynamicState.Viewport,VkDynamicState.Scissor};
            var dynamic=new VkPipelineDynamicStateCreateInfo {DynamicStateCount=2,DynamicStates=states};
            VkPipeline pipeline;
            device.CreateGraphicsPipelines(default,[new VkGraphicsPipelineCreateInfo {StageCount=2,Stages=stages,VertexInputState=&input,InputAssemblyState=&assembly,ViewportState=&viewport,RasterizationState=&raster,MultisampleState=&multi,DepthStencilState=&depth,ColorBlendState=&blend,DynamicState=&dynamic,Layout=layout,RenderPass=pass,Subpass=0}],default,new ReadOnlySpan<VkPipeline>(&pipeline,1));
            return pipeline;
        }
    }
}

using System.Text.Json;
using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private sealed record MaterialLayout(int Size, int Layers, string[] Names);
    private readonly record struct MaterialTexture(VkImage Image, VkDeviceMemory Memory, VkImageView View);
    private const int EnvironmentSize=128, EnvironmentLayers=6;
    private readonly MaterialTexture[] materialTextures = new MaterialTexture[4];
    private GpuMesh? materialHelicopter;
    private VkPipeline materialPipeline;
    private VkPipeline? flightMaterialPipeline;
    private GpuMesh[]? flightMaterialParts;
    private VkPipelineLayout materialPipelineLayout;
    private DescriptorPoolEx? materialPool;
    private DescriptorSetLayoutEx? materialSetLayout;
    private VkSampler materialSampler;
    private VkDescriptorSet materialSet;

    public void SetIngenuityMaterials(string assets, Vertex[] texturedGeometry, bool probe, bool detailedEnvironment=false, bool sceneEnvironment=false,Vertex[][]? flightGeometry=null)
    {
        var json=File.ReadAllText(Path.Combine(assets,"ingenuity-materials.json"));
        var definition=JsonSerializer.Deserialize<MaterialLayout>(json,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Missing material layout.");
        if (definition.Size is < 2 or > 1024 || !System.Numerics.BitOperations.IsPow2(definition.Size)
            || definition.Layers is < 2 or > 25 || definition.Names.Length != definition.Layers
            || definition.Names[^1]!="test swatch")
            throw new InvalidDataException("Invalid material payload layout.");
        if (texturedGeometry.Length == 0) return;
        materialHelicopter=Upload(texturedGeometry);
        materialTextures[0]=LoadMaterialTexture(Path.Combine(assets,"ingenuity-base.rgba"),definition,VkFormat.R8G8B8A8SRGB);
        materialTextures[1]=LoadMaterialTexture(Path.Combine(assets,"ingenuity-mr.rgba"),definition,VkFormat.R8G8B8A8UNorm);
        materialTextures[2]=LoadMaterialTexture(Path.Combine(assets,"ingenuity-normal.rgba"),definition,VkFormat.R8G8B8A8UNorm);
        materialTextures[3]=LoadMaterialTexture(Path.Combine(assets,"jezero-environment.rgba16"),new MaterialLayout(EnvironmentSize,EnvironmentLayers,[]),VkFormat.R16G16B16A16SFloat,bytesPerPixel:8,allMips:false);
        materialSampler=device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter=VkFilter.Linear, MinFilter=VkFilter.Linear, MipmapMode=VkSamplerMipmapMode.Linear,
            AddressModeU=VkSamplerAddressMode.Repeat, AddressModeV=VkSamplerAddressMode.Repeat,
            AddressModeW=VkSamplerAddressMode.ClampToEdge, MaxLod=System.Numerics.BitOperations.Log2((uint)definition.Size),
            MaxAnisotropy=1f,
        },null);
        materialSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings=Enumerable.Range(0,materialTextures.Length).Select(i=>new VkDescriptorSetLayoutBinding
            {
                Binding=i, DescriptorType=VkDescriptorType.CombinedImageSampler, DescriptorCount=1,
                StageFlags=VkShaderStageFlags.FragmentBit,
            }).ToArray(),
        },null);
        materialPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets=1, PoolSizes=[new VkDescriptorPoolSize {Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=materialTextures.Length}],
        },null);
        materialSet=device.AllocateDescriptorSet(materialPool,materialSetLayout);
        for(int i=0;i<materialTextures.Length;i++)
        {
            var info=new VkDescriptorImageInfo { Sampler=materialSampler,ImageView=materialTextures[i].View,
                ImageLayout=VkImageLayout.ShaderReadOnlyOptimal };
            device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet=materialSet,DstBinding=i,
                DescriptorCount=1,DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info }],[]);
        }

        materialPipelineLayout=device.CreatePipelineLayout([shadowSetLayout,materialSetLayout],
            [new VkPushConstantRange { StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>() }],null);
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("ingenuity.vert"),ShaderKind.VertexShader));
        try
        {
            var fragment=Shader(device,PilotShaderSources.IngenuityFragment(ShaderSources.Folder,probe?definition.Layers-1:null,detailedEnvironment,sceneEnvironment));
            try
            {
                materialPipeline=Pipeline(device,materialPipelineLayout,renderPass,vertex,fragment);
                if(flightGeometry is not null)
                {
                    if(flightGeometry.Length!=3 || flightGeometry.Any(part=>part.Length==0) ||
                        flightGeometry.Sum(part=>part.Length)!=texturedGeometry.Length)
                        throw new InvalidDataException("Invalid local material flight parts.");
                    var uploaded=new List<GpuMesh>();
                    try { foreach(var part in flightGeometry) uploaded.Add(Upload(part)); }
                    catch { foreach(var part in uploaded) Destroy(part); throw; }
                    flightMaterialParts=uploaded.ToArray();
                    if (RotorExposure.Enabled)
                        for (int i=0;i<2;i++)
                        {
                            var hub=RotorExposure.HubOnly(flightGeometry[i+1]);
                            if(hub.Length>0) materialExposureHubs[i]=Upload(hub);
                        }
                    var moving=Shader(device,PilotShaderSources.FlightVertex(ShaderSources.Folder,"flight-material.vert",FlightPresentation.LeanEnabled));
                    try { flightMaterialPipeline=Pipeline(device,materialPipelineLayout,renderPass,moving,fragment,instancePose:true); }
                    finally {device.DestroyShaderModule(moving,null);}
                    Console.WriteLine("INGENUITY FLIGHT PBR: source textures and 3 local parts; same flight pose as shadows.");
                }
            }
            finally {device.DestroyShaderModule(fragment,null);}
        }
        finally {device.DestroyShaderModule(vertex,null);}
        Console.WriteLine($"INGENUITY MATERIALS {definition.Layers-1} NASA layers, {definition.Size}px mipmapped; probe={(probe?"on":"off")}");
    }

    private MaterialTexture LoadMaterialTexture(string path, MaterialLayout definition, VkFormat format, int bytesPerPixel=4, bool allMips=true)
        => LoadMaterialTexture(File.ReadAllBytes(path),definition.Size,definition.Size,definition.Layers,format,bytesPerPixel,allMips,Path.GetFileName(path));

    // A single rectangular texture uploader also serves the equirectangular sky maps.
    private MaterialTexture LoadMaterialTexture(byte[] data, int width, int height, int layers, VkFormat format, int bytesPerPixel=4, bool allMips=true, string name="sky")
    {
        int levelCount=allMips ? System.Numerics.BitOperations.Log2((uint)Math.Max(width,height))+1 : 1;
        var regions=new VkBufferImageCopy[levelCount];
        int offset=0;
        for(int i=0;i<levelCount;i++)
        {
            int w=Math.Max(1,width>>i), h=Math.Max(1,height>>i);
            regions[i]=new VkBufferImageCopy { BufferOffset=new ByteSize((nuint)offset),
                ImageSubresource=new VkImageSubresourceLayers {AspectMask=VkImageAspectFlags.ColorBit,MipLevel=i,LayerCount=layers},
                ImageExtent=new VkExtent3D {Width=w,Height=h,Depth=1} };
            offset=checked(offset+w*h*bytesPerPixel*layers);
        }
        if(data.Length!=offset) throw new InvalidDataException($"Wrong texture payload length: {name}");
        var size=new ByteSize((nuint)data.Length);
        // What exists so far, so that a card that refuses a later step gets the earlier ones back.
        VkBuffer? staging=null; VkDeviceMemory? memory=null, imageMemory=null; VkImage? image=null; VkImageView? view=null; CommandBuffer? upload=null;
        var whole=false;
        try
        {
            CardStep?.Invoke($"{name}, staging buffer");
            var from=device.CreateBuffer(new VkBufferCreateInfo {Size=size,Usage=VkBufferUsageFlags.TransferSrcBit,
                SharingMode=VkSharingMode.Exclusive},null);
            staging=from;
            CardStep?.Invoke($"{name}, staging memory");
            var held=device.AllocateMemory(physical,from,VkMemoryPropertyFlags.HostVisibleBit|VkMemoryPropertyFlags.HostCoherentBit,null);
            memory=held;
            device.BindBufferMemory(from,held,ByteSize.Zero);
            var mapped=(byte*)device.MapMemory<byte>(new MapInfo(held) {Region=new MapRegion {Size=size}});
            try { data.CopyTo(new Span<byte>(mapped,data.Length)); }
            finally { device.UnmapMemory(held); }

            CardStep?.Invoke($"{name}, image");
            var made=device.CreateImage(new VkImageCreateInfo {ImageType=VkImageType._2D,Format=format,
                Extent=new VkExtent3D {Width=width,Height=height,Depth=1},MipLevels=levelCount,ArrayLayers=layers,
                Samples=VkSampleCountFlags._1Bit,Tiling=VkImageTiling.Optimal,Usage=VkImageUsageFlags.TransferDstBit|VkImageUsageFlags.SampledBit,
                SharingMode=VkSharingMode.Exclusive,InitialLayout=VkImageLayout.Undefined},null);
            image=made;
            CardStep?.Invoke($"{name}, image memory");
            var own=device.AllocateMemory(physical,made,VkMemoryPropertyFlags.DeviceLocalBit,null);
            imageMemory=own;
            device.BindImageMemory(made,own,ByteSize.Zero);
            var subresources=new VkImageSubresourceRange {AspectMask=VkImageAspectFlags.ColorBit, LevelCount=levelCount, LayerCount=layers};
            CardStep?.Invoke($"{name}, view");
            var seen=device.CreateImageView(new VkImageViewCreateInfo {Image=made,ViewType=VkImageViewType._2DArray,Format=format,
                SubresourceRange=subresources},null);
            view=seen;
            CardStep?.Invoke($"{name}, commands");
            var orders=device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool=pools[0],Level=VkCommandBufferLevel.Primary });
            upload=orders;
            orders.Begin(new VkCommandBufferBeginInfo {Flags=VkCommandBufferUsageFlags.OneTimeSubmitBit});
            var toCopy=Barrier(made,VkImageLayout.Undefined,VkImageLayout.TransferDstOptimal,default,VkAccessFlags.TransferWriteBit);
            toCopy.SubresourceRange=subresources;
            orders.PipelineBarrier(VkPipelineStageFlags.TopOfPipeBit,VkPipelineStageFlags.TransferBit,VkDependencyFlags.None,[],[],[toCopy]);
            orders.CopyBufferToImage(from,made,VkImageLayout.TransferDstOptimal,regions);
            var toRead=Barrier(made,VkImageLayout.TransferDstOptimal,VkImageLayout.ShaderReadOnlyOptimal,
                VkAccessFlags.TransferWriteBit,VkAccessFlags.ShaderReadBit);
            toRead.SubresourceRange=subresources;
            orders.PipelineBarrier(VkPipelineStageFlags.TransferBit,VkPipelineStageFlags.FragmentShaderBit,VkDependencyFlags.None,[],[],[toRead]);
            orders.End();
            CardStep?.Invoke($"{name}, submission");
            var handle=orders.Handle;
            queue.Submit([new VkSubmitInfo {CommandBufferCount=1,CommandBuffers=&handle}],default);
            device.WaitIdle();
            whole=true;
            return new MaterialTexture(made,own,seen);
        }
        finally
        {
            if(upload is { } used) device.FreeCommandBuffers(pools[0],[used]);
            if(staging is { } old) device.DestroyBuffer(old,null);
            if(memory is { } room) device.FreeMemory(room,null);
            if(!whole)
            {
                if(view is { } half) device.DestroyImageView(half,null);
                if(image is { } empty) device.DestroyImage(empty,null);
                if(imageMemory is { } unused) device.FreeMemory(unused,null);
            }
        }
    }

    private void DrawMaterialHelicopter(CommandBuffer cb, TerrainPush push)
    {
        if (materialHelicopter is not { } actor) return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,materialPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,materialPipelineLayout,0,[shadowSet,materialSet],[]);
        cb.PushConstants(materialPipelineLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        cb.BindVertexBuffer(0,actor.Buffer);
        cb.Draw(actor.Count,1,0,0);
    }

    private void DestroyMaterialPilot()
    {
        if (materialHelicopter is null) return;
        Destroy(materialHelicopter);
        if(flightMaterialParts is { } parts) foreach(var part in parts) Destroy(part);
        if(flightMaterialPipeline is { } flying) device.DestroyPipeline(flying,null);
        device.DestroyPipeline(materialPipeline,null);
        device.DestroyPipelineLayout(materialPipelineLayout,null);
        materialPool?.Dispose();
        materialSetLayout?.Dispose();
        device.DestroySampler(materialSampler,null);
        foreach(var texture in materialTextures)
        {
            device.DestroyImageView(texture.View,null);
            device.DestroyImage(texture.Image,null);
            device.FreeMemory(texture.Memory,null);
        }
    }
}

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
    private VkPipelineLayout materialPipelineLayout;
    private DescriptorPoolEx? materialPool;
    private DescriptorSetLayoutEx? materialSetLayout;
    private VkSampler materialSampler;
    private VkDescriptorSet materialSet;

    public void SetIngenuityMaterials(string assets, Vertex[] texturedGeometry, bool probe, bool detailedEnvironment=false, bool sceneEnvironment=false)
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
            try { materialPipeline=Pipeline(device,materialPipelineLayout,renderPass,vertex,fragment); }
            finally {device.DestroyShaderModule(fragment,null);}
        }
        finally {device.DestroyShaderModule(vertex,null);}
        Console.WriteLine($"INGENUITY MATERIALS {definition.Layers-1} NASA layers, {definition.Size}px mipmapped; probe={(probe?"on":"off")}");
    }

    private MaterialTexture LoadMaterialTexture(string path, MaterialLayout definition, VkFormat format, int bytesPerPixel=4, bool allMips=true)
    {
        var data=File.ReadAllBytes(path);
        int levelCount=allMips ? System.Numerics.BitOperations.Log2((uint)definition.Size)+1 : 1;
        var regions=new VkBufferImageCopy[levelCount];
        int offset=0;
        for(int i=0;i<levelCount;i++)
        {
            int edge=definition.Size>>i;
            regions[i]=new VkBufferImageCopy { BufferOffset=new ByteSize((nuint)offset),
                ImageSubresource=new VkImageSubresourceLayers {AspectMask=VkImageAspectFlags.ColorBit,MipLevel=i,LayerCount=definition.Layers},
                ImageExtent=new VkExtent3D {Width=edge,Height=edge,Depth=1} };
            offset=checked(offset+edge*edge*bytesPerPixel*definition.Layers);
        }
        if(data.Length!=offset) throw new InvalidDataException($"Wrong texture payload length: {Path.GetFileName(path)}");
        var size=new ByteSize((nuint)data.Length);
        var staging=device.CreateBuffer(new VkBufferCreateInfo {Size=size,Usage=VkBufferUsageFlags.TransferSrcBit,
            SharingMode=VkSharingMode.Exclusive},null);
        var memory=device.AllocateMemory(physical,staging,VkMemoryPropertyFlags.HostVisibleBit|VkMemoryPropertyFlags.HostCoherentBit,null);
        device.BindBufferMemory(staging,memory,ByteSize.Zero);
        try
        {
            var mapped=(byte*)device.MapMemory<byte>(new MapInfo(memory) {Region=new MapRegion {Size=size}});
            try { data.CopyTo(new Span<byte>(mapped,data.Length)); }
            finally { device.UnmapMemory(memory); }

            var image=device.CreateImage(new VkImageCreateInfo {ImageType=VkImageType._2D,Format=format,
                Extent=new VkExtent3D {Width=definition.Size,Height=definition.Size,Depth=1},MipLevels=levelCount,ArrayLayers=definition.Layers,
                Samples=VkSampleCountFlags._1Bit,Tiling=VkImageTiling.Optimal,Usage=VkImageUsageFlags.TransferDstBit|VkImageUsageFlags.SampledBit,
                SharingMode=VkSharingMode.Exclusive,InitialLayout=VkImageLayout.Undefined},null);
            var imageMemory=device.AllocateMemory(physical,image,VkMemoryPropertyFlags.DeviceLocalBit,null);
            device.BindImageMemory(image,imageMemory,ByteSize.Zero);
            var subresources=new VkImageSubresourceRange {AspectMask=VkImageAspectFlags.ColorBit, LevelCount=levelCount, LayerCount=definition.Layers};
            var view=device.CreateImageView(new VkImageViewCreateInfo {Image=image,ViewType=VkImageViewType._2DArray,Format=format,
                SubresourceRange=subresources},null);
            var upload=device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool=pools[0],Level=VkCommandBufferLevel.Primary });
            upload.Begin(new VkCommandBufferBeginInfo {Flags=VkCommandBufferUsageFlags.OneTimeSubmitBit});
            var toCopy=Barrier(image,VkImageLayout.Undefined,VkImageLayout.TransferDstOptimal,default,VkAccessFlags.TransferWriteBit);
            toCopy.SubresourceRange=subresources;
            upload.PipelineBarrier(VkPipelineStageFlags.TopOfPipeBit,VkPipelineStageFlags.TransferBit,VkDependencyFlags.None,[],[],[toCopy]);
            upload.CopyBufferToImage(staging,image,VkImageLayout.TransferDstOptimal,regions);
            var toRead=Barrier(image,VkImageLayout.TransferDstOptimal,VkImageLayout.ShaderReadOnlyOptimal,
                VkAccessFlags.TransferWriteBit,VkAccessFlags.ShaderReadBit);
            toRead.SubresourceRange=subresources;
            upload.PipelineBarrier(VkPipelineStageFlags.TransferBit,VkPipelineStageFlags.FragmentShaderBit,VkDependencyFlags.None,[],[],[toRead]);
            upload.End();
            var handle=upload.Handle;
            queue.Submit([new VkSubmitInfo {CommandBufferCount=1,CommandBuffers=&handle}],default);
            device.WaitIdle();
            return new MaterialTexture(image,imageMemory,view);
        }
        finally
        {
            device.DestroyBuffer(staging,null);
            device.FreeMemory(memory,null);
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

using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly MaterialTexture[] terrainTextures = new MaterialTexture[2];
    private VkSampler terrainSampler;
    private DescriptorSetLayoutEx? terrainSetLayout;
    private DescriptorPoolEx? terrainPool;
    private VkDescriptorSet terrainSet;
    private VkPipelineLayout terrainLayout;
    private VkPipeline terrainPipeline;
    private bool texturedTerrainReady;

    public void SetLocalTerrainMaterial(string assets)
    {
        if (texturedTerrainReady) throw new InvalidOperationException("The local terrain material is already set.");
        const int TileSize=512, Layers=2;
        var layoutInfo=new MaterialLayout(TileSize,Layers,["dust","basalt"]);
        terrainTextures[0]=LoadMaterialTexture(Path.Combine(assets,"jezero-soil-albedo.rgba"),layoutInfo,VkFormat.R8G8B8A8SRGB);
        terrainTextures[1]=LoadMaterialTexture(Path.Combine(assets,"jezero-soil-data.rgba"),layoutInfo,VkFormat.R8G8B8A8UNorm);
        terrainSampler=device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter=VkFilter.Linear,MinFilter=VkFilter.Linear,MipmapMode=VkSamplerMipmapMode.Linear,
            AddressModeU=VkSamplerAddressMode.Repeat,AddressModeV=VkSamplerAddressMode.Repeat,
            AddressModeW=VkSamplerAddressMode.ClampToEdge,MaxLod=System.Numerics.BitOperations.Log2((uint)TileSize),MaxAnisotropy=1f
        },null);
        terrainSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings=Enumerable.Range(0,terrainTextures.Length).Select(i=>new VkDescriptorSetLayoutBinding
                {Binding=i,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,StageFlags=VkShaderStageFlags.FragmentBit}).ToArray(),
        },null);
        terrainPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets=1,PoolSizes=[new VkDescriptorPoolSize {Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=terrainTextures.Length}]
        },null);
        terrainSet=device.AllocateDescriptorSet(terrainPool,terrainSetLayout);
        for(int i=0;i<terrainTextures.Length;i++)
        {
            var info=new VkDescriptorImageInfo {Sampler=terrainSampler,ImageView=terrainTextures[i].View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
            device.UpdateDescriptorSets([new VkWriteDescriptorSet {DstSet=terrainSet,DstBinding=i,DescriptorCount=1,
                DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
        }
        terrainLayout=device.CreatePipelineLayout([shadowSetLayout,terrainSetLayout],
            [new VkPushConstantRange {StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>()}],null);
        var fragment=Shader(device,CompilePilotLook(localSoil:true,atmosphere:AtmosphereEnabled));
        try {terrainPipeline=Pipeline(device,terrainLayout,renderPass,vertexModule,fragment);}
        finally {device.DestroyShaderModule(fragment,null);}
        texturedTerrainReady=true;
        Console.WriteLine("LOCAL SOIL: two 512px mipmapped Blender tiles; HiRISE geometry unchanged.");
    }

    // Only the primary ground mesh uses the patch material. Far terrain, robot materials and masks stay on their own passes.
    private bool DrawTexturedTerrain(CommandBuffer cb, TerrainPush push)
    {
        if (!texturedTerrainReady || Wireframe || mesh is not { } terrain) return false;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,terrainPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,terrainLayout,0,[shadowSet,terrainSet],[]);
        cb.PushConstants(terrainLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        if(terrain.Painted is { } painted)
        {
            cb.BindVertexBuffer(0,terrain.Buffer);
            cb.Draw(painted,1,0,0);
        }
        else if(!TryDrawRockIndirect(cb,terrain))Draw(cb,terrain);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        if(terrain.Painted is { } first) cb.Draw(terrain.Count-first,1,first,0); // protected: no made-up gravel on it
        return true;
    }

    private void DestroyLocalTerrainMaterial()
    {
        if(!texturedTerrainReady)return;
        device.DestroyPipeline(terrainPipeline,null);
        device.DestroyPipelineLayout(terrainLayout,null);
        terrainPool?.Dispose();terrainSetLayout?.Dispose();
        device.DestroySampler(terrainSampler,null);
        foreach(var texture in terrainTextures)
        {
            device.DestroyImageView(texture.View,null);
            device.DestroyImage(texture.Image,null);
            device.FreeMemory(texture.Memory,null);
        }
    }
}

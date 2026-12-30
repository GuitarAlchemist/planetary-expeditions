using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly MaterialTexture[] metalTextures=new MaterialTexture[4];
    private GpuMesh? materialMetal;
    private RoverMetalMaterials.Draw[] metalFullPlan=[],metalBodyPrefixPlan=[],metalBodySuffixPlan=[];
    private VkPipeline metalPipeline;
    private VkPipelineLayout metalLayout;
    private DescriptorPoolEx? metalPool;
    private DescriptorSetLayoutEx? metalSetLayout;
    private VkSampler metalSampler;
    private VkDescriptorSet metalSet;

    public void SetRoverMetalMaterials(RoverMetalMaterials payload,string originalAssets,Vertex[] geometry,int bodyVertices,string? probe)
    {
        if(geometry.Length==0)return;
        var liveSky=probe is null && AtmosphereEnabled && Environment.GetEnvironmentVariable(PilotShaderSources.RoverMetalLiveSkyVariable)=="1";
        if(materialMetal is not null||pilotRover is null||geometry.Length!=payload.Geometry.Length||
            bodyVertices!=RoverMetalMaterials.LegacyVertices||payload.MaterialSpans[^1].FirstVertex+payload.MaterialSpans[^1].Vertices>bodyVertices)
            throw new InvalidDataException("Metal pass must replace exactly the pinned source spans.");
        var ordinaryEnd=materialWheels is null?pilotRover.Count:wheelBodyVertices;
        metalFullPlan=RoverMetalMaterials.BuildDrawPlan(payload.MaterialSpans,0,ordinaryEnd);
        metalBodyPrefixPlan=RoverMetalMaterials.BuildDrawPlan(payload.MaterialSpans,0,RoverBodyMaterials.FirstVertex);
        metalBodySuffixPlan=RoverMetalMaterials.BuildDrawPlan(payload.MaterialSpans,RoverBodyMaterials.FirstVertex+RoverBodyMaterials.BodyVertices,ordinaryEnd);
        materialMetal=Upload(geometry);
        var albedo=new MaterialLayout(RoverMetalMaterials.Size,payload.MaterialNames.Length,payload.MaterialNames);
        var data=new MaterialLayout(RoverMetalMaterials.Size,payload.MaterialNames.Length,payload.MaterialNames);
        metalTextures[0]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-metal-base.rgba"),albedo,VkFormat.R8G8B8A8SRGB);
        metalTextures[1]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-metal-mr.rgba"),data,VkFormat.R8G8B8A8UNorm);
        var normals=payload.HasFoil?new MaterialLayout(RoverMetalMaterials.FoilNormalSize,1,[]):data;
        metalTextures[2]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-metal-normal.rgba"),normals,VkFormat.R8G8B8A8UNorm);
        metalTextures[3]=LoadMaterialTexture(Path.Combine(originalAssets,"jezero-environment.rgba16"),new MaterialLayout(EnvironmentSize,EnvironmentLayers,[]),VkFormat.R16G16B16A16SFloat,bytesPerPixel:8,allMips:false);
        metalSampler=device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter=VkFilter.Linear,MinFilter=VkFilter.Linear,MipmapMode=VkSamplerMipmapMode.Linear,
            AddressModeU=VkSamplerAddressMode.Repeat,AddressModeV=VkSamplerAddressMode.Repeat,
            AddressModeW=VkSamplerAddressMode.ClampToEdge,MaxLod=payload.HasFoil?9:1,MaxAnisotropy=1f,
        },null);
        metalSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings=Enumerable.Range(0,metalTextures.Length).Select(i=>new VkDescriptorSetLayoutBinding
            {Binding=i,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,StageFlags=VkShaderStageFlags.FragmentBit}).ToArray(),
        },null);
        metalPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets=1,PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=metalTextures.Length}],
        },null);
        metalSet=device.AllocateDescriptorSet(metalPool,metalSetLayout);
        for(int i=0;i<metalTextures.Length;i++)
        {
            var info=new VkDescriptorImageInfo{Sampler=metalSampler,ImageView=metalTextures[i].View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
            device.UpdateDescriptorSets([new VkWriteDescriptorSet{DstSet=metalSet,DstBinding=i,DescriptorCount=1,
                DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
        }
        metalLayout=device.CreatePipelineLayout([shadowSetLayout,metalSetLayout],
            [new VkPushConstantRange{StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>()}],null);
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("ingenuity.vert"),ShaderKind.VertexShader));
        try
        {
            var fragment=Shader(device,PilotShaderSources.RoverMetalFragment(ShaderSources.Folder,probe,payload.HasFoil,liveSky));
            try{metalPipeline=Pipeline(device,metalLayout,renderPass,vertex,fragment);}
            finally{device.DestroyShaderModule(fragment,null);}
        }
        finally{device.DestroyShaderModule(vertex,null);}
        Console.WriteLine($"ROVER CONSTANT METALS: {payload.MaterialNames.Length} pinned NASA source layers, {geometry.Length/3} triangles; source geometry/normals unchanged, foil map={payload.HasFoil}, liveSkyReflection={liveSky}, probe={probe??"off"}.");
    }

    // Caller emits the ordinary gaps and restores the source order.
    private void DrawSourceMetal(CommandBuffer cb,TerrainPush push,int first,int count,int source)
    {
        if(materialMetal is not { } metal)return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,metalPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,metalLayout,0,[shadowSet,metalSet],[]);
        cb.PushConstants(metalLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        cb.BindVertexBuffer(0,metal.Buffer);
        DrawRoverSpan(cb,metalLayout,first,count,source);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
    }

    private void DrawMetalsAndLegacy(CommandBuffer cb,GpuMesh rover,TerrainPush push,IReadOnlyList<RoverMetalMaterials.Draw> plan)
    {
        // Plans are validated once on upload; no per-frame interval allocation.
        for(var i=0;i<plan.Count;i++)
        {
            var draw=plan[i];
            if(draw.MaterialOffset is { } offset)
            {
                DrawSourceMetal(cb,push,offset,draw.Vertices,draw.FirstVertex);
                cb.BindVertexBuffer(0,rover.Buffer);
            }
            else DrawRoverSpan(cb,layout,draw.FirstVertex,draw.Vertices,draw.FirstVertex);
        }
    }
    private void DestroyRoverMetalMaterials()
    {
        if(materialMetal is null)return;
        Destroy(materialMetal);
        device.DestroyPipeline(metalPipeline,null);
        device.DestroyPipelineLayout(metalLayout,null);
        metalPool?.Dispose();metalSetLayout?.Dispose();
        device.DestroySampler(metalSampler,null);
        foreach(var texture in metalTextures)
        {
            device.DestroyImageView(texture.View,null);
            device.DestroyImage(texture.Image,null);
            device.FreeMemory(texture.Memory,null);
        }
    }
}

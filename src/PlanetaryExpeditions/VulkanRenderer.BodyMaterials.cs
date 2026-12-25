using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly MaterialTexture[] bodyTextures=new MaterialTexture[4];
    private GpuMesh? materialBody;
    private VkPipeline bodyPipeline;
    private VkPipelineLayout bodyLayout;
    private DescriptorPoolEx? bodyPool;
    private DescriptorSetLayoutEx? bodySetLayout;
    private VkSampler bodySampler;
    private VkDescriptorSet bodySet;

    public void SetRoverBodyMaterials(RoverBodyMaterials payload,string originalAssets,Vertex[] geometry,int bodyVertices,string? probe)
    {
        if(geometry.Length==0)return;
        if(materialBody is not null||pilotRover is null||geometry.Length!=RoverBodyMaterials.BodyVertices||
            bodyVertices!=131505*3||RoverBodyMaterials.FirstVertex+geometry.Length>bodyVertices)
            throw new InvalidDataException("The material draw must replace exactly the named source Body span.");
        materialBody=Upload(geometry);
        var albedo=new MaterialLayout(RoverBodyMaterials.Size,RoverBodyMaterials.Layers,RoverBodyMaterials.Names);
        var data=new MaterialLayout(RoverBodyMaterials.DataSize,RoverBodyMaterials.Layers,RoverBodyMaterials.Names);
        bodyTextures[0]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-body-base.rgba"),albedo,VkFormat.R8G8B8A8SRGB);
        bodyTextures[1]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-body-mr.rgba"),data,VkFormat.R8G8B8A8UNorm);
        bodyTextures[2]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-body-normal.rgba"),data,VkFormat.R8G8B8A8UNorm);
        bodyTextures[3]=LoadMaterialTexture(Path.Combine(originalAssets,"jezero-environment.rgba16"),new MaterialLayout(EnvironmentSize,EnvironmentLayers,[]),VkFormat.R16G16B16A16SFloat,bytesPerPixel:8,allMips:false);
        bodySampler=device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter=VkFilter.Linear,MinFilter=VkFilter.Linear,MipmapMode=VkSamplerMipmapMode.Linear,
            AddressModeU=VkSamplerAddressMode.Repeat,AddressModeV=VkSamplerAddressMode.Repeat,
            AddressModeW=VkSamplerAddressMode.ClampToEdge,MaxLod=10,MaxAnisotropy=1f,
        },null);
        bodySetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings=Enumerable.Range(0,bodyTextures.Length).Select(i=>new VkDescriptorSetLayoutBinding
            {Binding=i,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,StageFlags=VkShaderStageFlags.FragmentBit}).ToArray(),
        },null);
        bodyPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets=1,PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=bodyTextures.Length}],
        },null);
        bodySet=device.AllocateDescriptorSet(bodyPool,bodySetLayout);
        for(int i=0;i<bodyTextures.Length;i++)
        {
            var info=new VkDescriptorImageInfo{Sampler=bodySampler,ImageView=bodyTextures[i].View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
            device.UpdateDescriptorSets([new VkWriteDescriptorSet{DstSet=bodySet,DstBinding=i,DescriptorCount=1,
                DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
        }
        bodyLayout=device.CreatePipelineLayout([shadowSetLayout,bodySetLayout],
            [new VkPushConstantRange{StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>()}],null);
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("ingenuity.vert"),ShaderKind.VertexShader));
        try
        {
            var fragment=Shader(device,PilotShaderSources.IngenuityFragment(ShaderSources.Folder,null,false,true,
                materialProbe:probe=="values",bodyMaterials:true,bodyIds:probe=="ids"));
            try{bodyPipeline=Pipeline(device,bodyLayout,renderPass,vertex,fragment);}
            finally{device.DestroyShaderModule(fragment,null);}
        }
        finally{device.DestroyShaderModule(vertex,null);}
        Console.WriteLine($"ROVER BODY MATERIALS: 6 pinned dielectric NASA asset layers, 1024px albedo; 2785 triangles; source normals unchanged, probe={probe??"off"}.");
    }

    // Caller draws the existing prefix/suffix around this exact source span.
    private void DrawSourceBody(CommandBuffer cb,TerrainPush push)
    {
        if(materialBody is not { } body)return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,bodyPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,bodyLayout,0,[shadowSet,bodySet],[]);
        cb.PushConstants(bodyLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        cb.BindVertexBuffer(0,body.Buffer);
        cb.Draw(body.Count,1,0,0);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
    }

    private void DestroyRoverBodyMaterials()
    {
        if(materialBody is null)return;
        Destroy(materialBody);
        device.DestroyPipeline(bodyPipeline,null);
        device.DestroyPipelineLayout(bodyLayout,null);
        bodyPool?.Dispose();bodySetLayout?.Dispose();
        device.DestroySampler(bodySampler,null);
        foreach(var texture in bodyTextures)
        {
            device.DestroyImageView(texture.View,null);
            device.DestroyImage(texture.Image,null);
            device.FreeMemory(texture.Memory,null);
        }
    }
}

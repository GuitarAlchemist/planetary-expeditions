using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly MaterialTexture[] wheelTextures=new MaterialTexture[4];
    private GpuMesh? materialWheels;
    private int wheelBodyVertices;
    private VkPipeline wheelPipeline;
    private VkPipelineLayout wheelLayout;
    private DescriptorPoolEx? wheelPool;
    private DescriptorSetLayoutEx? wheelSetLayout;
    private VkSampler wheelSampler;
    private VkDescriptorSet wheelSet;

    public void SetRoverWheelMaterials(RoverWheelMaterials payload,string originalAssets,Vertex[] geometry,int bodyVertices,string? probe)
    {
        if(geometry.Length==0)return;
        if(materialWheels is not null||pilotRover is null||geometry.Length!=RoverWheelMaterials.WheelVertices||
            bodyVertices<=0||bodyVertices%3!=0||bodyVertices+geometry.Length!=pilotRover.Count)
            throw new InvalidDataException("The wheel material draw must replace exactly the original wheel suffix.");
        wheelBodyVertices=bodyVertices;
        materialWheels=Upload(geometry);
        var definition=new MaterialLayout(RoverWheelMaterials.Size,RoverWheelMaterials.Layers,RoverWheelMaterials.Names);
        wheelTextures[0]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-wheel-base.rgba"),definition,VkFormat.R8G8B8A8SRGB);
        wheelTextures[1]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-wheel-mr.rgba"),definition,VkFormat.R8G8B8A8UNorm);
        wheelTextures[2]=LoadMaterialTexture(Path.Combine(payload.Folder,"perseverance-wheel-normal.rgba"),definition,VkFormat.R8G8B8A8UNorm);
        wheelTextures[3]=LoadMaterialTexture(Path.Combine(originalAssets,"jezero-environment.rgba16"),new MaterialLayout(EnvironmentSize,EnvironmentLayers,[]),VkFormat.R16G16B16A16SFloat,bytesPerPixel:8,allMips:false);
        wheelSampler=device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter=VkFilter.Linear,MinFilter=VkFilter.Linear,MipmapMode=VkSamplerMipmapMode.Linear,
            AddressModeU=VkSamplerAddressMode.Repeat,AddressModeV=VkSamplerAddressMode.Repeat,
            AddressModeW=VkSamplerAddressMode.ClampToEdge,MaxLod=8,MaxAnisotropy=1f,
        },null);
        wheelSetLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
        {
            Bindings=Enumerable.Range(0,wheelTextures.Length).Select(i=>new VkDescriptorSetLayoutBinding
            {
                Binding=i,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,
                StageFlags=VkShaderStageFlags.FragmentBit,
            }).ToArray(),
        },null);
        wheelPool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
        {
            MaxSets=1,PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=wheelTextures.Length}],
        },null);
        wheelSet=device.AllocateDescriptorSet(wheelPool,wheelSetLayout);
        for(int i=0;i<wheelTextures.Length;i++)
        {
            var info=new VkDescriptorImageInfo{Sampler=wheelSampler,ImageView=wheelTextures[i].View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
            device.UpdateDescriptorSets([new VkWriteDescriptorSet{DstSet=wheelSet,DstBinding=i,DescriptorCount=1,
                DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
        }
        wheelLayout=device.CreatePipelineLayout([shadowSetLayout,wheelSetLayout],
            [new VkPushConstantRange{StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>()}],null);
        var prefilteredReflection=WheelReflection;
        wheelProbe=probe;
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("ingenuity.vert"),ShaderKind.VertexShader));
        try
        {
            // Use the same existing opaque BRDF, explicit live-Sun scene fill,
            // and original tangent-space normals. No new light or shadow model.
            var fragment=Shader(device,WheelMaterialFragment());
            try{wheelPipeline=Pipeline(device,wheelLayout,renderPass,vertex,fragment);}
            finally{device.DestroyShaderModule(fragment,null);}
        }
        finally{device.DestroyShaderModule(vertex,null);}
        Console.WriteLine($"ROVER WHEEL MATERIALS: 3 pinned NASA asset layers, 256px mipmapped; 68016 triangles, probe={probe??"off"}; prefilteredReflection={prefilteredReflection && probe is null}.");
    }

    private string? wheelProbe;
    private static bool WheelReflection=>Environment.GetEnvironmentVariable("PLANETARY_ROVER_WHEEL_REFLECTION")=="1";
    private byte[] WheelMaterialFragment()=>PilotShaderSources.WheelFragment(ShaderSources.Folder,wheelProbe,WheelReflection);

    // Only the two independently opt-in source spans change in the color draw.
    // The complete original stream still supplies shadows, wireframe and OFF.
    private bool DrawRoverMaterialColor(CommandBuffer cb,GpuMesh rover,TerrainPush push)
    {
        if((materialWheels is null&&materialBody is null&&materialMetal is null)||Wireframe)return false;
        var ordinaryEnd=materialWheels is null?rover.Count:wheelBodyVertices;
        cb.BindVertexBuffer(0,rover.Buffer);
        if(materialBody is not null)
        {
            if(materialMetal is null)DrawRoverSpan(cb,layout,0,RoverBodyMaterials.FirstVertex,0);
            else DrawMetalsAndLegacy(cb,rover,push,metalBodyPrefixPlan);
            DrawSourceBody(cb,push);
            cb.BindVertexBuffer(0,rover.Buffer);
            var suffix=RoverBodyMaterials.FirstVertex+RoverBodyMaterials.BodyVertices;
            if(materialMetal is null)DrawRoverSpan(cb,layout,suffix,ordinaryEnd-suffix,suffix);
            else DrawMetalsAndLegacy(cb,rover,push,metalBodySuffixPlan);
        }
        else if(materialMetal is not null)DrawMetalsAndLegacy(cb,rover,push,metalFullPlan);
        else DrawRoverSpan(cb,layout,0,ordinaryEnd,0); // original wheel-only draw path
        if(materialWheels is not { } wheel)return true;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,wheelPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,wheelLayout,0,[shadowSet,wheelSet],[]);
        cb.PushConstants(wheelLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        cb.BindVertexBuffer(0,wheel.Buffer);
        DrawRoverSpan(cb,wheelLayout,0,wheel.Count,wheelBodyVertices);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,
            new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        return true;
    }

    private void DestroyRoverWheelMaterials()
    {
        if(materialWheels is null)return;
        Destroy(materialWheels);
        device.DestroyPipeline(wheelPipeline,null);
        device.DestroyPipelineLayout(wheelLayout,null);
        wheelPool?.Dispose();wheelSetLayout?.Dispose();
        device.DestroySampler(wheelSampler,null);
        foreach(var texture in wheelTextures)
        {
            device.DestroyImageView(texture.View,null);
            device.DestroyImage(texture.Image,null);
            device.FreeMemory(texture.Memory,null);
        }
    }
}

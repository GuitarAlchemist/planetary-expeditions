using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private sealed record SpacePass(MaterialTexture Texture,VkSampler Sampler,DescriptorSetLayoutEx SetLayout,
        DescriptorPoolEx Pool,VkDescriptorSet Set,VkPipelineLayout Layout,VkPipeline Pipeline);
    private GpuMesh? spaceQuad;
    private SpacePass? spaceMars,spaceStars;

    private void EnsureSpaceSky()
    {
        if(spaceQuad is not null||(!SpaceSky.MarsEnabled&&string.IsNullOrWhiteSpace(SpaceSky.StarsPath)))return;
        try
        {
            if(SpaceSky.MarsEnabled)
            {
                var image=MarsGlobeTexture.FromEnvironment()??throw new InvalidDataException("Mars disk needs pinned texture");
                spaceMars=MakeSpacePass(image.DisplayMips(),MarsGlobeTexture.Width,MarsGlobeTexture.Height,"mars-disk.frag",true);
                Console.WriteLine("SPACE MARS: source Viking/USGS mosaic, NASA/JPL-Caltech, angular disk and scene Sun; illustrative orientation.");
            }
            if(SpaceSky.StarsPath is { } path&&!string.IsNullOrWhiteSpace(path))
            {
                spaceStars=MakeSpacePass(SpaceTexture.StarMips(path),SpaceTexture.StarWidth,SpaceTexture.StarHeight,"space-stars.frag",false);
                Console.WriteLine("SPACE STARS: Deep Star Maps 2020, NASA/GSFC SVS; visualization Ernie Wright (USRA); Gaia DR2 ESA/Gaia/DPAC. Illustrative exposure and orientation.");
            }
            spaceQuad=Upload(SpaceSky.Vertices());
        }
        catch { DestroySpaceSky();throw; }
    }

    private SpacePass MakeSpacePass(byte[] data,int width,int height,string fragmentName,bool veil)
    {
        var texture=LoadMaterialTexture(data,width,height,1,VkFormat.R8G8B8A8SRGB,name:fragmentName);
        VkSampler? sampler=null;DescriptorSetLayoutEx? setLayout=null;DescriptorPoolEx? pool=null;
        VkPipelineLayout? passLayout=null;VkPipeline? passPipeline=null;
        try
        {
            sampler=device.CreateSampler(new VkSamplerCreateInfo
            {
                MagFilter=VkFilter.Linear,MinFilter=VkFilter.Linear,MipmapMode=VkSamplerMipmapMode.Linear,
                AddressModeU=VkSamplerAddressMode.Repeat,AddressModeV=VkSamplerAddressMode.ClampToEdge,
                AddressModeW=VkSamplerAddressMode.ClampToEdge,MaxLod=System.Numerics.BitOperations.Log2((uint)Math.Max(width,height)),MaxAnisotropy=1f,
            },null);
            setLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
            {
                Bindings=[new VkDescriptorSetLayoutBinding{Binding=0,DescriptorType=VkDescriptorType.CombinedImageSampler,DescriptorCount=1,StageFlags=VkShaderStageFlags.FragmentBit}],
            },null);
            pool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
            {
                MaxSets=1,PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.CombinedImageSampler,DescriptorCount=1}],
            },null);
            var set=device.AllocateDescriptorSet(pool,setLayout);
            var info=new VkDescriptorImageInfo{Sampler=sampler.Value,ImageView=texture.View,ImageLayout=VkImageLayout.ShaderReadOnlyOptimal};
            device.UpdateDescriptorSets([new VkWriteDescriptorSet{DstSet=set,DstBinding=0,DescriptorCount=1,DescriptorType=VkDescriptorType.CombinedImageSampler,ImageInfo=&info}],[]);
            passLayout=device.CreatePipelineLayout([shadowSetLayout,setLayout],[new VkPushConstantRange{StageFlags=VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,Size=ByteSize.Of<TerrainPush>()}],null);
            var vert=Shader(device,ShaderSources.Compile(PilotShader("space-sky.vert"),ShaderKind.VertexShader));
            try
            {
                var frag=Shader(device,ShaderSources.Compile(PilotShader(fragmentName),ShaderKind.FragmentShader));
                try { passPipeline=Pipeline(device,passLayout.Value,renderPass,vert,frag,veil:veil); }
                finally { device.DestroyShaderModule(frag,null); }
            }
            finally { device.DestroyShaderModule(vert,null); }
            return new(texture,sampler.Value,setLayout,pool,set,passLayout.Value,passPipeline.Value);
        }
        catch
        {
            if(passPipeline is { } pipe)device.DestroyPipeline(pipe,null);
            if(passLayout is { } pl)device.DestroyPipelineLayout(pl,null);
            pool?.Dispose();setLayout?.Dispose();
            if(sampler is { } s)device.DestroySampler(s,null);
            device.DestroyImageView(texture.View,null);device.DestroyImage(texture.Image,null);device.FreeMemory(texture.Memory,null);
            throw;
        }
    }

    // Stars are drawn before the solar disk. Mars's opaque dark hemisphere then occludes stars and Sun.
    // Ground covers both background passes. The star pass writes far depth and clears it before other draws.
    private void DrawSpaceSky(CommandBuffer cb,TerrainPush push,bool mars)
    {
        if(activeMoonDestination is not { } active||spaceQuad is not { } quad||Wireframe||(mars?spaceMars:spaceStars)is not { } pass)return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pass.Pipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,pass.Layout,0,[shadowSet,pass.Set],[]);
        cb.PushConstants(pass.Layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        cb.BindVertexBuffer(0,quad.Buffer);
        cb.Draw(6,1,active==MoonDestinationPilot.Destination.Phobos?0:6,0);
        if(!mars)cb.ClearAttachments([new VkClearAttachment{AspectMask=VkImageAspectFlags.DepthBit,ClearValue=new VkClearValue{DepthStencil=new VkClearDepthStencilValue{Depth=1f}}}],
            [new VkClearRect{Rect=new VkRect2D{Extent=extent},LayerCount=1}]);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,airlessPipeline);
        cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,offset:0,new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
    }

    private void DestroySpaceSky()
    {
        Destroy(spaceQuad);spaceQuad=null;
        foreach(var pass in new[]{spaceMars,spaceStars})
        {
            if(pass is null)continue;
            device.DestroyPipeline(pass.Pipeline,null);device.DestroyPipelineLayout(pass.Layout,null);
            pass.Pool.Dispose();pass.SetLayout.Dispose();device.DestroySampler(pass.Sampler,null);
            device.DestroyImageView(pass.Texture.View,null);device.DestroyImage(pass.Texture.Image,null);device.FreeMemory(pass.Texture.Memory,null);
        }
        spaceMars=null;spaceStars=null;
    }
}

using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? moonMesh;
    private DustMoonExclusion? moonDustExclusion;
    private VkPipeline moonPipeline;

    public void SetMoonSky(MoonSky sky)
    {
        var shapeRoot=Environment.GetEnvironmentVariable("PLANETARY_MOON_SHAPES");
        var measured=shapeRoot is not null;
        var geometry=measured?MeasuredMoonShapes.Build(shapeRoot!,sky):sky.Geometry();
        if(geometry.Length==0) return;
        moonDustExclusion=DustMoonExclusion.FromGeometry(geometry);
        moonMesh=Upload(geometry);
        var vertex=Shader(device,ShaderSources.Compile(PilotShader(measured?"moon-shape.vert":"moon.vert"),ShaderKind.VertexShader));
        try
        {
            var frag=Shader(device,ShaderSources.Compile(PilotShader(measured?"moon-shape.frag":"moon.frag"),ShaderKind.FragmentShader));
            try {moonPipeline=Pipeline(device,layout,renderPass,vertex,frag,addLight:!measured);}
            finally {device.DestroyShaderModule(frag,null);}
        }
        finally {device.DestroyShaderModule(vertex,null);}
    }

    private void DrawMoonSky(CommandBuffer cb, TerrainPush push)
    {
        if(moonMesh is not { } moon || Wireframe)return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,moonPipeline);
        cb.BindVertexBuffer(0,moon.Buffer);
        cb.Draw(moon.Count,1,0,0);
        cb.ClearAttachments([new VkClearAttachment { AspectMask=VkImageAspectFlags.DepthBit, ClearValue=new VkClearValue { DepthStencil=new VkClearDepthStencilValue { Depth=1f } } }], [new VkClearRect { Rect=new VkRect2D { Extent=extent },LayerCount=1 }]);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
    }

    private void DestroyMoonSky()
    {
        if(moonMesh is null)return;
        Destroy(moonMesh);
        device.DestroyPipeline(moonPipeline,null);
    }
}

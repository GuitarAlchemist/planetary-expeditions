using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? solarDisc;
    private VkPipeline? solarDiscPipeline;

    /// <summary>Shows the sun's disc from the next frame on. Without this call nothing is made and nothing is drawn.</summary>
    public void SetSolarDisc()
    {
        if(solarDisc is not null || solarDiscPipeline is not null) throw new InvalidOperationException("The solar disc is already set");
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("solar-disc.vert"),ShaderKind.VertexShader));
        try
        {
            var fragment=Shader(device,ShaderSources.Compile(PilotShader("solar-disc.frag"),ShaderKind.FragmentShader));
            try {solarDiscPipeline=Pipeline(device,layout,renderPass,vertex,fragment,addLight:true);}
            finally {device.DestroyShaderModule(fragment,null);}
        }
        finally {device.DestroyShaderModule(vertex,null);}
        solarDisc=Upload(SolarDisc.Vertices(AtmosphereEnabled));
        Console.WriteLine("SOLAR DISC on: 0.350 degrees wide, at Mars's mean distance; in the direction of the scene's light, not of a date.");
    }

    // Right after the sky and before anything solid. It writes no depth, so moons, ground, robots and the Mars globe
    // drawn later cover it. It reads the frame's own push constants, light included.
    private void DrawSolarDisc(CommandBuffer cb)
    {
        if(solarDisc is not { } disc || solarDiscPipeline is not { } pipelineForDisc || Wireframe)return;
        cb.BindPipeline(VkPipelineBindPoint.Graphics,pipelineForDisc);
        cb.BindVertexBuffer(0,disc.Buffer);
        cb.Draw(SolarDisc.VerticesPerPlace,1,moonDestination is null?SolarDisc.VerticesPerPlace:0,0);
        cb.BindPipeline(VkPipelineBindPoint.Graphics,moonDestination is null?pipeline:airlessPipeline);
    }

    private void DestroySolarDisc()
    {
        if (solarDisc is { } disc) Destroy(disc);
        if (solarDiscPipeline is { } pipe) device.DestroyPipeline(pipe,null);
        solarDisc = null; solarDiscPipeline = null;
    }
}

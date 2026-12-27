using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly GpuMesh?[] materialExposureHubs = new GpuMesh?[2];
    private readonly GpuMesh?[] exposureHubs = new GpuMesh?[2];
    private readonly GpuMesh?[] exposureVeils = new GpuMesh?[2];
    private VkPipeline? rotorExposurePipeline;
    private bool rotorExposureStable;
    private bool ActiveRotorExposure => rotorExposurePipeline.HasValue && sampledFlightActive;

    private void InitializeRotorExposure(Vertex[][] parts)
    {
        if (!RotorExposure.Enabled) return;
        rotorExposureStable=RotorExposure.StableEnabled; // immutable for the allocated veil
        for(int i=0;i<2;i++)
        {
            var bake=RotorExposure.Bake(parts[i+1],FlightPresentation.VisualRpm,rotorExposureStable);
            if(bake.Hub.Length>0) exposureHubs[i]=Upload(bake.Hub);
            exposureVeils[i]=Upload(bake.Exposure);
        }
        var vertex=Shader(device,PilotShaderSources.FlightVertex(ShaderSources.Folder,"rotor-exposure.vert",FlightPresentation.LeanEnabled));
        VkShaderModule? fragment=null;
        try
        {
            fragment=Shader(device,ShaderSources.Compile(PilotShader("rotor-exposure.frag"),ShaderKind.FragmentShader));
            rotorExposurePipeline=Pipeline(device,layout,renderPass,vertex,fragment,veil:true,instancePose:true);
            Console.WriteLine(rotorExposureStable?"INGENUITY ROTOR visual full-turn mean veil allocated; active-only, sharp shadow unchanged, pixels NOT_MEASURED":"INGENUITY ROTOR finite shutter veil allocated; active-only, sharp shadow unchanged");
        }
        finally
        {
            device.DestroyShaderModule(vertex,null);
            if(fragment is {} f) device.DestroyShaderModule(f,null);
        }
    }

    // Only the blade veil is fractional. The opaque body and hub still write depth normally.
    // The shadow pass is deliberately left sharp; a separate test must validate shadow stability.
    private void DrawRotorExposure(CommandBuffer cb)
    {
        cb.BindPipeline(VkPipelineBindPoint.Graphics,rotorExposurePipeline!.Value);
        var slot=frame%FramesInFlight;
        for(int i=0;i<2;i++)
        {
            // Full-turn mean has no blade phase: use body pose/tilt to avoid
            // rotating an otherwise invariant circular tessellation.
            cb.BindVertexBuffer(1,flightPoses[slot,rotorExposureStable?0:i+1]!.Buffer);
            if(exposureVeils[i] is {} veil) Draw(cb,veil);
        }
    }

    private void DestroyRotorExposure()
    {
        foreach(var p in exposureHubs.Concat(exposureVeils).Concat(materialExposureHubs)) if(p is {} mesh) Destroy(mesh);
        if(rotorExposurePipeline is {} pipeline) device.DestroyPipeline(pipeline,null);
    }
}

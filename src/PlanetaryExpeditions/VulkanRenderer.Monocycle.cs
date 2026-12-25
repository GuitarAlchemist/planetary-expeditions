using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? monocycleWheel,monocycleCabin,monocycleDust;
    private VkPipeline monocyclePipeline;
    private bool monocycleCharacter;
    private MonocycleRoute? monocycleRoute;
    private MonocycleRoute.Pose monocyclePose;
    private bool monocycleCockpit;
    internal void SetMonocyclePilotPose(MonocycleRoute.Pose pose,bool cockpit){monocyclePose=pose;monocycleCockpit=cockpit;}
    internal void SetMonocycle(MonocycleRoute route)
    {
        if(monocycleRoute is not null)throw new InvalidOperationException("Monocycle already uploaded.");
        var source=MonocyclePrototype.Build();
        var details=Environment.GetEnvironmentVariable(MonocyclePrototype.BlenderDetailsVariable);
        var detailed=!string.IsNullOrWhiteSpace(details);
        if(detailed)source=MonocyclePrototype.AddBlenderDetails(source,details!);
        monocycleCharacter=source.DetailVersion==3;
        // Compile before allocation; old scenes never compile or upload these resources.
        var vertex=Shader(device,ShaderSources.Compile(PilotShader("ingenuity.vert"),ShaderKind.VertexShader));
        try
        {
            var fragment=Shader(device,PilotShaderSources.MonocycleFragment(ShaderSources.Folder,detailed,monocycleCharacter));
            try{monocyclePipeline=Pipeline(device,layout,renderPass,vertex,fragment);}
            finally{device.DestroyShaderModule(fragment,null);}
        }
        finally{device.DestroyShaderModule(vertex,null);}
        monocycleRoute=route;monocyclePose=route.AtTick(0);
        monocycleWheel=Upload(source.Wheel);monocycleCabin=Upload(source.Cabin);monocycleDust=Upload(source.Dust);
        Console.WriteLine(FormattableString.Invariant($"MONOCYCLE fictional civilian concept: one procedural wheel, stabilized cabin, Blender details={detailed}, {source.Wheel.Length/3} wheel + {source.Cabin.Length/3} cabin triangles; {route.LoopDistance:F2}m / {MonocycleRoute.LoopTicks/(float)MonocycleRoute.TicksPerSecond:F0}s kinematic loop, contact checked, no gravity dynamics; opaque glazing proxy and illustrative dust grains."));
    }
    private void DrawMonocycle(CommandBuffer cb,TerrainPush frame,bool sceneColor)
    {
        if(monocycleRoute is null||Wireframe||moonDestination is not null||(sceneColor&&monocycleCockpit))return;
        if(sceneColor)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,monocyclePipeline);
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        }
        void Part(GpuMesh? mesh,System.Numerics.Matrix4x4 motion)
        {
            if(mesh is null)return;
            var up=sceneColor&&monocycleCharacter?MonocyclePrototype.LocalWorldUp(motion):(System.Numerics.Vector3?)null;
            var push=new TerrainPush(MeshMotion.View(motion,frame.ViewProjection),MeshMotion.Sun(motion,frame.LightX),
                MeshMotion.Sun(motion,frame.LightY),MeshMotion.Sun(motion,frame.LightDepth),up is {} u?new(u.X,u.Y):frame.Viewport,up?.Z??frame.RockToneGain);
            PushRover(cb,push);Draw(cb,mesh);
        }
        Part(monocycleWheel,monocyclePose.Wheel);
        Part(monocycleCabin,monocyclePose.Cabin);
        if(sceneColor&&monocyclePose.Dust is {} dust)Part(monocycleDust,dust);
        if(sceneColor)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
        }
        PushRover(cb,frame);
    }
    internal void UpdateMonocycle(double sceneSecond)
    {
        if(monocycleRoute is {} route)monocyclePose=route.AtSeconds(sceneSecond);
    }
    private void DestroyMonocycle()
    {
        if(monocycleRoute is null)return;
        Destroy(monocycleWheel);Destroy(monocycleCabin);Destroy(monocycleDust);
        device.DestroyPipeline(monocyclePipeline,null);
    }
}

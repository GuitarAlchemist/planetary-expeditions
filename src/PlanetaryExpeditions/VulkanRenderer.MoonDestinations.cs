using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly Dictionary<MoonDestinationPilot.Destination,GpuMesh> moonDestinations=[];
    private GpuMesh? moonDestination;
    private MoonDestinationPilot.Destination? activeMoonDestination;
    private VkPipeline? moonSurfacePipeline;

    public void SelectMoonDestination(MoonDestinationPilot.Destination? destination, StageMesh? geometry=null)
    {
        if(destination is not { } key) { moonDestination=null;activeMoonDestination=null;return; }
        EnsureSpaceSky();
        if(!moonDestinations.TryGetValue(key,out var mesh))
        {
            if(geometry is null) throw new ArgumentNullException(nameof(geometry));
            mesh=Upload(geometry);
            moonDestinations.Add(key,mesh);
        }
        moonDestination=mesh;
        activeMoonDestination=key;
        if(MoonSurfaceStyle.Enabled && moonSurfacePipeline is null)
        {
            var fragment=Shader(device,PilotShaderSources.MoonSurfaceFragment(ShaderSources.Folder));
            try{moonSurfacePipeline=Pipeline(device,layout,renderPass,vertexModule,fragment);}
            finally{device.DestroyShaderModule(fragment,null);}
        }
    }

    private bool DrawMoonDestination(CommandBuffer cb,bool sceneColor)
    {
        if(moonDestination is not { } mesh)return false;
        if(sceneColor&&!Wireframe&&moonSurfacePipeline is {} surface)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,surface);
            var surfaceCount=mesh.Painted ?? throw new InvalidOperationException("Moon mesh lacks its surface range");
            cb.BindVertexBuffer(0,mesh.Buffer);
            cb.Draw(surfaceCount,1,0,0);
            cb.BindPipeline(VkPipelineBindPoint.Graphics,airlessPipeline);
            if(surfaceCount<mesh.Count)cb.Draw(mesh.Count-surfaceCount,1,surfaceCount,0);
        } else Draw(cb,mesh);
        return true;
    }

    private void DestroyMoonDestinations()
    {
        foreach(var mesh in moonDestinations.Values) Destroy(mesh);
        moonDestinations.Clear();
        if(moonSurfacePipeline is {} surface)device.DestroyPipeline(surface,null);
        moonSurfacePipeline=null;
        moonDestination=null;
        activeMoonDestination=null;
    }
}

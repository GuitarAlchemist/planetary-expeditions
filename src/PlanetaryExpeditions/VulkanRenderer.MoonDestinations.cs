using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly Dictionary<MoonDestinationPilot.Destination,GpuMesh> moonDestinations=[];
    private GpuMesh? moonDestination;

    public void SelectMoonDestination(MoonDestinationPilot.Destination? destination, Vertex[]? geometry=null)
    {
        if(destination is not { } key) { moonDestination=null; return; }
        if(!moonDestinations.TryGetValue(key,out var mesh))
        {
            if(geometry is null) throw new ArgumentNullException(nameof(geometry));
            mesh=Upload(geometry);
            moonDestinations.Add(key,mesh);
        }
        moonDestination=mesh;
    }

    private bool DrawMoonDestination(CommandBuffer cb)
    {
        if(moonDestination is not { } mesh)return false;
        cb.BindVertexBuffer(0,mesh.Buffer);
        cb.Draw(mesh.Count,1,0,0);
        return true;
    }

    private void DestroyMoonDestinations()
    {
        foreach(var mesh in moonDestinations.Values) Destroy(mesh);
        moonDestinations.Clear();
        moonDestination=null;
    }
}

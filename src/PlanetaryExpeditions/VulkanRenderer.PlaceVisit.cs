using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    internal int PlaceShadowTexels => shadowSize;

    internal int PlaceTextRoom => MarsHudCapacity - marsHudVertices.Length + regionalMissionVertices.Length;

    /// <summary>Draws other distant scenery from the next frame on, or none, and hands back what was there. Nothing is freed.</summary>
    internal GpuMesh? SwapPlaceAround(GpuMesh? next)
    {
        var before = distant;
        distant = next;
        return before;
    }

    /// <summary>Frees scenery that is no longer drawn, once the frames that may still use it are done.</summary>
    internal void ReleasePlaceAround(GpuMesh? unused)
    {
        if (unused is null) return;
        device.WaitIdle();
        Destroy(unused);
    }

    /// <summary>Text over the picture from the next frame on, in window pixels. Empty removes it.</summary>
    internal void SetPlaceText(Vertex[] vertices)
    {
        if (vertices.Length == 0 && regionalMissionVertices.Length == 0) return;
        regionalMissionVertices = vertices;
        RebuildMarsHud();
    }
}

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    /// <summary>Draws other distant scenery from the next frame on, or none, and hands back what was there. Nothing is freed.</summary>
    internal GpuMesh? SwapDistant(GpuMesh? next)
    {
        var before = distant;
        distant = next;
        return before;
    }

    internal int CameraPlaceTextRoom => MarsHudCapacity - marsHudVertices.Length + regionalMissionVertices.Length;

    /// <summary>Text over the picture from the next frame on, in window pixels. Empty removes it.</summary>
    internal void SetCameraPlaceText(Vertex[] vertices)
    {
        if (vertices.Length == 0 && regionalMissionVertices.Length == 0) return;
        regionalMissionVertices = vertices;
        RebuildMarsHud();
    }
}

using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? _telescopeOverlay;
    private bool _telescopeOverlayEnabled;
    private (int Width,int Height) _telescopeOverlaySize;

    public void ShowTelescopeEyepiece(bool enabled)
    {
        _telescopeOverlayEnabled=enabled;
        if(!enabled || Size is not { Width: >0,Height: >0 } || (_telescopeOverlay is not null && Size==_telescopeOverlaySize))
            return;
        SetTelescopeOverlay(TelescopeEyepiece.Make(Size.Width,Size.Height));
        _telescopeOverlaySize=Size;
    }

    public void SetTelescopeOverlay(Vertex[]? pixels)
    {
        if (_telescopeOverlay is not null)
        {
            device.WaitIdle(); // Only on resize; never on aim or zoom.
            DestroyTelescopeOverlay();
        }
        _telescopeOverlay=pixels is { Length:>0 } ? Upload(pixels) : null;
    }

    private void DrawTelescopeOverlay(CommandBuffer cb)
    {
        if (_telescopeOverlayEnabled && _telescopeOverlay is { } part && !Wireframe)
        {
            cb.BindVertexBuffer(0,part.Buffer);
            cb.Draw(part.Count,1,0,0);
        }
    }

    private void DestroyTelescopeOverlay()
    {
        Destroy(_telescopeOverlay);
        _telescopeOverlay=null;
    }
}

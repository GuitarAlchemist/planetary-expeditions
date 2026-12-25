using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh? exploreHud;
    private readonly Dictionary<int,GpuMesh> exploreChoices = [];
    private (int, int, string) exploreLayout;
    private IReadOnlyDictionary<ExploreAction,ExploreThumbnail>? explorePortraits;
    internal void SetExplorePortraits(IReadOnlyDictionary<ExploreAction,ExploreThumbnail> portraits)=>explorePortraits=portraits;

    internal void SetExploreWheel(ExploreWheel wheel)
    {
        if (!wheel.Open) { exploreHud = null; return; }
        var layout = (Size.Width, Size.Height, string.Join(",", wheel.Actions));
        if (layout != exploreLayout)
        {
            if (exploreChoices.Count > 0) device.WaitIdle();
            DestroyExploreWheel();
            exploreLayout = layout;
        }
        if (!exploreChoices.TryGetValue(wheel.Selected, out exploreHud))
        {
            exploreHud = Upload(ExploreOverlay.Build(layout.Width, layout.Height, wheel.Actions, wheel.Selected, explorePortraits));
            exploreChoices.Add(wheel.Selected, exploreHud);
        }
    }

    private void DestroyExploreWheel()
    {
        foreach (var mesh in exploreChoices.Values) Destroy(mesh);
        exploreChoices.Clear();
        exploreHud = null;
    }
}

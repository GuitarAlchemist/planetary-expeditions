namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    // Defaults remain exactly the pre-quality-control draw flags. No pass is allocated or rebuilt here.
    private bool cloudsVisible = true, dustVisible = true;

    private VisualTimingTrace? visualTiming;
    private RasterMode visualMode = RasterMode.Configured;

    internal RasterVisualQuality CreateVisualQuality()
    {
        visualTiming = VisualTimingTrace.Open();
        return new(cloudSkyPipeline is not null, dustDevilPipeline is not null, Shadows, Multisampled);
    }

    internal void ApplyVisualQuality(RasterVisualState state, VisualTraceKind key)
    {
        visualTiming?.Record(frame, key, state.Mode);
        visualMode = state.Mode;
        cloudsVisible = state.Effects.Clouds;
        dustVisible = state.Effects.Dust;
        Shadows = state.Effects.Shadows;
    }

    private void RecordVisualSubmit(bool capture) =>
        visualTiming?.Record(frame, VisualTraceKind.Submit, visualMode, capture);
}
namespace PlanetaryExpeditions;

internal enum RasterMode { Configured, Lean, Fast, Custom }
internal readonly record struct RasterEffects(bool Clouds, bool Dust, bool Shadows)
{
    // The moons have no sky/cloud/dust pass, so skip modes that change only these two flags on a moon.
    public RasterEffects ForPlace(bool airless) => airless ? this with { Clouds = false, Dust = false } : this;
}
internal readonly record struct RasterVisualState(RasterMode Mode, RasterEffects Effects);

/// <summary>
/// A fixed, user-selected ladder of actually loaded raster features, not a benchmark or an RTX switch.
/// As in Observatory, shadows are the last sacrifice; changes that require new pipelines stay launch-only.
/// </summary>
internal sealed class RasterVisualQuality
{
    private readonly List<RasterVisualState> modes;
    private int selected;
    public bool Multisampled { get; }
    public RasterVisualState Current { get; private set; }

    public RasterVisualQuality(bool cloudsLoaded, bool dustLoaded, bool startingShadows, bool multisampled)
    {
        Multisampled = multisampled;
        var configured = new RasterEffects(cloudsLoaded,dustLoaded,startingShadows);
        var lean = configured with { Clouds=false,Dust=false };
        var fast = lean with { Shadows=false };
        modes = [new(RasterMode.Configured,configured)];
        if (lean != configured) modes.Add(new(RasterMode.Lean,lean));
        if (fast != modes[^1].Effects) modes.Add(new(RasterMode.Fast,fast));
        Current = modes[0];
    }

    public RasterVisualState Next(bool airless)
    {
        for (var i=1;i<=modes.Count;i++)
        {
            var index=(selected+i)%modes.Count;
            var candidate=modes[index];
            if (candidate.Effects.ForPlace(airless)==Current.Effects.ForPlace(airless)) continue;
            selected=index;
            return Current=candidate;
        }
        // A manual F4 override may have changed a setting even when only one preset exists.
        if (Current.Mode==RasterMode.Custom) return Current=modes[selected];
        return Current;
    }

    public RasterVisualState SetShadows(bool enabled)
    {
        var effects=Current.Effects with { Shadows=enabled };
        return Current=effects==modes[selected].Effects ? modes[selected] : new(RasterMode.Custom,effects);
    }

    public string Describe(bool weatherSuppressed)
    {
        var e=Current.Effects.ForPlace(weatherSuppressed);
        static string Flag(bool enabled) => enabled?"on":"off";
        return $"Raster {Current.Mode} | clouds {Flag(e.Clouds)} | dust {Flag(e.Dust)} | shadows {Flag(e.Shadows)} | MSAA {(Multisampled?"2x":"off")} (launch setting)";
    }
}
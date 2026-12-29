namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE, off unless PLANETARY_SITE_BRICKS_LIVE is 1. Watches the settings of the site bricks while the scene runs: a saved
/// change shows without starting again. A file that is cut short, unknown or out of range changes nothing on screen, and is
/// reported once. Reading and compiling happen beside the frames; only the exchange happens between two of them.
/// </summary>
internal sealed class SiteBricksTuner(string folder, SiteBricks site, VulkanRenderer renderer)
{
    public const string Variable = "PLANETARY_SITE_BRICKS_LIVE";
    private const double Interval = 0.25;
    private readonly string path = Path.Combine(folder, "site.json");
    private string settings = site.Glsl;
    private string seen = File.ReadAllText(Path.Combine(folder, "site.json"));
    private Task<Outcome?>? reading;
    private double next;

    private sealed record Outcome(string? Glsl, (byte[] Ground, byte[] Stones) Code, string? Refusal);

    /// <summary>Call once a frame. A line to print when something changed or was refused; null otherwise.</summary>
    public string? Update(double seconds)
    {
        if (reading is null)
        {
            if (seconds < next) return null;
            next = seconds + Interval;
            reading = Task.Run(Read);
            return null;
        }
        if (!reading.IsCompleted) return null;
        var outcome = reading.GetAwaiter().GetResult();
        reading = null;
        if (outcome is null) return null;
        if (outcome.Refusal is { } reason) return $"SITE BRICKS kept the last good settings: {reason}";
        try { renderer.RetuneSite(outcome.Code); }
        catch (Brutal.VulkanApi.VkResultError e) { return $"SITE BRICKS kept the last good settings: {e.Message}"; }
        settings = outcome.Glsl!;
        return $"SITE BRICKS settings changed: {site.Id}";
    }

    private Outcome? Read()
    {
        string text;
        // An editor may hold the file or replace it: look again next time.
        try { text = File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        if (text == seen) return null;
        seen = text;
        try
        {
            var glsl = site.Retune(text);
            return glsl == settings ? null : new Outcome(glsl, renderer.CompileSite(glsl), null);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return new Outcome(null, default, e.Message.ReplaceLineEndings(" ")); }
    }
}

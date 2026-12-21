using System.Text.Json;

namespace PlanetaryExpeditions.SceneReload;

/// <summary>
/// Loads one scene snapshot at a time and keeps the last valid snapshot on failed reads.
/// Camera state belongs to the caller, not to the reloadable scene.
/// </summary>
internal sealed class SceneReloader(string configPath)
{
    private const int SupportedSchema = 1;
    private string? _lastExaminedText;

    public SceneSettings? ActiveScene { get; private set; }
    public int Revision { get; private set; }

    /// <summary>
    /// Checks the file once. Only a new, valid configuration replaces the active scene.
    /// Call this serially; the renderer decides when to check and when to use the result.
    /// </summary>
    /// <param name="cancellationToken">Cancels the file read without changing the active scene.</param>
    /// <returns>Whether this check applied, rejected, or skipped the configuration.</returns>
    public async Task<ReloadOutcome> CheckForChangesAsync(CancellationToken cancellationToken = default)
    {
        string text;
        try
        {
            text = await File.ReadAllTextAsync(configPath, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The editor may be replacing the file; Windows reports a pending delete as access denied. Leave the active snapshot alone.
            return new Rejected("file unreadable");
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (text == _lastExaminedText)
        {
            return new Unchanged();
        }

        // Remember rejected content too, so a poller doesn't parse the same bad save on every check.
        _lastExaminedText = text;
        var candidate = ParseValidScene(text, out var rejectionReason);
        if (candidate is null)
        {
            return new Rejected(rejectionReason);
        }

        ActiveScene = candidate;
        Revision++;
        return new Applied(Revision);
    }

    /// <summary>Parses the supported schema and rejects incomplete or out-of-range scene data.</summary>
    private static SceneSettings? ParseValidScene(string text, out string rejectionReason)
    {
        rejectionReason = "";
        SceneSettings? candidate;
        try
        {
            candidate = JsonSerializer.Deserialize<SceneSettings>(text);
        }
        catch (JsonException)
        {
            rejectionReason = "malformed JSON";
            return null;
        }

        if (candidate is not { Schema: SupportedSchema, Sun: { } sun, Marker: { } marker })
        {
            rejectionReason = "incomplete scene or unsupported schema";
            return null;
        }

        var validSun = double.IsFinite(sun.Azimuth) && sun.Azimuth is >= 0 and < 360
            && double.IsFinite(sun.Elevation) && sun.Elevation is >= -90 and <= 90;
        var validMarker = double.IsFinite(marker.East) && double.IsFinite(marker.North);

        if (!validSun || !validMarker)
        {
            rejectionReason = "sun or marker out of range";
            return null;
        }

        return candidate;
    }
}

internal sealed record SceneSettings(int Schema, LightingSettings? Sun, LandingMarker? Marker);
internal sealed record LightingSettings(double Azimuth, double Elevation);
internal sealed record LandingMarker(double East, double North);

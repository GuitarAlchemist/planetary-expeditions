using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlanetaryExpeditions.SceneReload;

/// <summary>
/// Loads one scene snapshot at a time and keeps the last valid snapshot on failed reads.
/// Camera state belongs to the caller, not to the reloadable scene.
/// </summary>
internal sealed class SceneReloader(string configPath)
{
    private const int FirstSchema = 1;
    private const int RockToneSchema = 2;

    // Schema 2 is a recipe edited by hand while the app runs: a misspelled, repeated or missing name is refused.
    private static readonly JsonSerializerOptions Strict = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
    };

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

    /// <summary>Parses the supported schemas and rejects incomplete or out-of-range scene data.</summary>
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

        if (candidate is { Schema: RockToneSchema })
        {
            try
            {
                var recipe = JsonSerializer.Deserialize<RockToneScene>(text, Strict)!;
                candidate = new SceneSettings(recipe.Schema, recipe.Sun, recipe.Marker) { RockToneGain = recipe.RockToneGain };
            }
            catch (JsonException)
            {
                rejectionReason = "schema 2 has an unknown, repeated, missing or mistyped field";
                return null;
            }
        }

        if (candidate is not { Schema: FirstSchema or RockToneSchema, Sun: { } sun, Marker: { } marker })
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

        if (!double.IsFinite(candidate.RockToneGain) || candidate.RockToneGain is < SceneSettings.LowestRockTone or > SceneSettings.HighestRockTone)
        {
            rejectionReason = "rock tone gain out of range";
            return null;
        }

        return candidate;
    }
}

internal sealed record SceneSettings(int Schema, LightingSettings? Sun, LandingMarker? Marker)
{
    // At the highest gain the palest colour in RockLook.cs stays below a reflectance of 1 (0.59 * 1.5 = 0.88), before its grain.
    public const double LowestRockTone = 0.5;
    public const double HighestRockTone = 1.5;

    /// <summary>
    /// Multiplies the linear colour of the rock material; 1 changes nothing. Only schema 2 sets it: in schema 1 the
    /// name means nothing and is skipped, like any other unknown name.
    /// </summary>
    [JsonIgnore]
    public double RockToneGain { get; init; } = 1;
}

/// <summary>Schema 2 as it is written in the file. Everything but the gain is required.</summary>
internal sealed record RockToneScene(int Schema, LightingSettings Sun, LandingMarker Marker, double RockToneGain = 1);
internal sealed record LightingSettings(double Azimuth, double Elevation);
internal sealed record LandingMarker(double East, double North);

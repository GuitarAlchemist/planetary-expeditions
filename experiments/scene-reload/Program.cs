using System.Numerics;
using System.Text.Json;

namespace PlanetaryExpeditions.SceneReload;

/// <summary>Runs the console checks without requiring Colossus, Vulkan, or test packages.</summary>
internal static class Program
{
    private static async Task Main()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"jezero-scene-{Guid.NewGuid():N}.json");
        var reloader = new SceneReloader(configPath);
        var startingEye = new Vector3(4, 2, 7);
        var movedEye = new Vector3(11, 2, 17);
        var camera = new CameraState(startingEye);

        // Cases run in order against the same reloader. Null text means the file is not saved again.
        ReloadCase[] cases =
        [
            // name               saved text     expected outcome                             revision  azimuth  camera
            new("initial",        SceneJson(85),  new Applied(1),                              1,        85,      startingEye),
            new("valid edit",     SceneJson(150), new Applied(2),                              2,        150,     movedEye),
            new("partial save",   "{",            new Rejected("malformed JSON"),              2,        150,     movedEye),
            new("invalid edit",   SceneJson(999), new Rejected("sun or marker out of range"),  2,        150,     movedEye),
            new("recovery",       SceneJson(40),  new Applied(3),                              3,        40,      movedEye),
            new("unchanged file", null,           new Unchanged(),                             3,        40,      movedEye),
            new("night scene", SceneJson(310,-41), new Applied(4), 4, 310, movedEye),
            new("below physical minimum", SceneJson(310,-91), new Rejected("sun or marker out of range"), 4, 310, movedEye),
        ];

        try
        {
            foreach (var reloadCase in cases)
            {
                if (reloadCase.SavedText is { } text)
                {
                    await File.WriteAllTextAsync(configPath, text);
                }

                await CheckAsync(reloader, camera, reloadCase);

                // The camera moves after the first check. Every subsequent reload must preserve that position.
                camera.Eye = movedEye;
            }
        }
        finally
        {
            File.Delete(configPath);
        }

        await RockToneCheck.RunAsync();
    }

    /// <summary>Builds a test scene in the same format the reloader reads.</summary>
    private static string SceneJson(double azimuth,double elevation=25) =>
        JsonSerializer.Serialize(new SceneSettings(1, new LightingSettings(azimuth, elevation), new LandingMarker(0, 0)));

    /// <summary>Checks the reload outcome, active lighting, revision, and independent camera state.</summary>
    private static async Task CheckAsync(SceneReloader reloader, CameraState camera, ReloadCase expected)
    {
        var outcome = await reloader.CheckForChangesAsync();
        var azimuth = reloader.ActiveScene?.Sun?.Azimuth;
        var state = $"{Describe(outcome)}; revision {reloader.Revision}, azimuth {azimuth}, camera {camera.Eye}";

        // A union has no equality of its own, so compare the case records it holds.
        if (!Equals(outcome.Value, expected.Outcome.Value) || reloader.Revision != expected.Revision
            || azimuth != expected.Azimuth || camera.Eye != expected.Eye)
        {
            throw new InvalidOperationException($"{expected.Name}: got {state}");
        }

        Console.WriteLine($"PASS {expected.Name}: {state}");
    }

    /// <summary>Formats an outcome. There is no default arm, so the compiler flags any case added later.</summary>
    private static string Describe(ReloadOutcome outcome) => outcome switch
    {
        Applied(var revision) => $"Applied({revision})",
        Rejected(var reason) => $"Rejected({reason})",
        Unchanged => "Unchanged",
    };

    private sealed record ReloadCase(
        string Name, string? SavedText, ReloadOutcome Outcome, int Revision, double Azimuth, Vector3 Eye);

    private sealed class CameraState(Vector3 eye)
    {
        public Vector3 Eye { get; set; } = eye;
    }
}

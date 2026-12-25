using System.Reflection;

namespace PlanetaryExpeditions.SceneReload;

/// <summary>Schema 2: the rock tone gain, and the edits that must leave the whole last valid scene in place.</summary>
internal static class RockToneCheck
{
    private const string BadField = "schema 2 has an unknown, repeated, missing or mistyped field";
    private const string BadGain = "rock tone gain out of range";
    private const string Sun = "\"Sun\":{\"Azimuth\":85,\"Elevation\":25}";
    private const string MovedSun = "\"Sun\":{\"Azimuth\":200,\"Elevation\":40}";
    private const string Marker = "\"Marker\":{\"East\":0,\"North\":0}";

    public static async Task RunAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"jezero-rock-tone-{Guid.NewGuid():N}.json");
        var reloader = new SceneReloader(path);

        // The camera stays put because a scene has nowhere to carry one: these are all the parts a reload can change.
        var parts = string.Join(", ", typeof(SceneSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public).Select(p => p.Name).Order());
        if (parts != "Marker, RockToneGain, Schema, Sun") throw new InvalidOperationException($"A scene now carries {parts}");
        Console.WriteLine($"PASS rock tone, a scene carries no camera: {parts}");

        var marker = new LandingMarker(0, 0);
        const string good = "{\"Schema\":2," + Sun + "," + Marker + ",\"RockToneGain\":1.25}";

        // name, saved text, expected outcome, then the active revision, azimuth and gain
        (string Name, string Text, ReloadOutcome Outcome, int Revision, double Azimuth, double Gain)[] cases =
        [
            ("schema 1 stays neutral", "{\"Schema\":1," + Sun + "," + Marker + "}", new Applied(1), 1, 85, 1),
            ("schema 1 still skips unknown names", "{\"Schema\":1," + Sun + "," + Marker + ",\"RockToneGain\":\"x\"}", new Applied(2), 2, 85, 1),
            ("schema 2 without a gain is neutral", "{\"Schema\":2," + Sun + "," + Marker + "}", new Applied(3), 3, 85, 1),
            ("a gain is applied", good, new Applied(4), 4, 85, 1.25),
            ("half-written file", good[..40], new Rejected("malformed JSON"), 4, 85, 1.25),
            ("misspelled gain with a new sun", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGian\":0.8}", new Rejected(BadField), 4, 85, 1.25),
            ("gain in the wrong case", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"rockToneGain\":0.8}", new Rejected(BadField), 4, 85, 1.25),
            ("gain twice", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":0.8,\"RockToneGain\":0.9}", new Rejected(BadField), 4, 85, 1.25),
            ("gain as text", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":\"0.8\"}", new Rejected(BadField), 4, 85, 1.25),
            ("null gain", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":null}", new Rejected(BadField), 4, 85, 1.25),
            ("valid gain with a camera", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":0.8,\"Camera\":{\"East\":3}}", new Rejected(BadField), 4, 85, 1.25),
            ("valid gain without a marker", "{\"Schema\":2," + MovedSun + ",\"RockToneGain\":0.8}", new Rejected(BadField), 4, 85, 1.25),
            ("valid gain with half a sun", "{\"Schema\":2,\"Sun\":{\"Azimuth\":200}," + Marker + ",\"RockToneGain\":0.8}", new Rejected(BadField), 4, 85, 1.25),
            ("valid gain with a bad sun", "{\"Schema\":2,\"Sun\":{\"Azimuth\":999,\"Elevation\":25}," + Marker + ",\"RockToneGain\":0.8}", new Rejected("sun or marker out of range"), 4, 85, 1.25),
            ("valid sun with a gain too high", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":1.51}", new Rejected(BadGain), 4, 85, 1.25),
            ("valid sun with a gain too low", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":0.49}", new Rejected(BadGain), 4, 85, 1.25),
            ("infinite gain", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":1e999}", new Rejected(BadGain), 4, 85, 1.25),
            ("unknown schema", "{\"Schema\":3," + MovedSun + "," + Marker + ",\"RockToneGain\":0.8}", new Rejected("incomplete scene or unsupported schema"), 4, 85, 1.25),
            ("the last good file again", good, new Applied(5), 5, 85, 1.25),
            ("lowest gain with a new sun", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":0.5}", new Applied(6), 6, 200, 0.5),
            ("highest gain", "{\"Schema\":2," + MovedSun + "," + Marker + ",\"RockToneGain\":1.5}", new Applied(7), 7, 200, 1.5),
            ("back to schema 1 is neutral again", "{\"Schema\":1," + Sun + "," + Marker + "}", new Applied(8), 8, 85, 1),
        ];

        try
        {
            foreach (var expected in cases)
            {
                await File.WriteAllTextAsync(path, expected.Text);
                var previous = reloader.ActiveScene;
                var outcome = await reloader.CheckForChangesAsync();
                var scene = reloader.ActiveScene!;
                var state = $"{outcome.Value}; revision {reloader.Revision}, azimuth {scene.Sun!.Azimuth}, gain {scene.RockToneGain}";
                if (!Equals(outcome.Value, expected.Outcome.Value) || reloader.Revision != expected.Revision
                    || scene.Sun.Azimuth != expected.Azimuth || scene.RockToneGain != expected.Gain
                    || scene.Marker != marker // the app builds the mesh again only when this differs
                    || (outcome.Value is Rejected && !ReferenceEquals(previous, scene)))
                    throw new InvalidOperationException($"{expected.Name}: got {state}");
                Console.WriteLine($"PASS rock tone, {expected.Name}: {state}");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}

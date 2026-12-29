using System.Globalization;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    /// <summary>Drives the rover by a fixed list of held keys, then takes one picture: "D60 W900" is right for 60 ticks, then ahead for 900.</summary>
    private const string RoverScriptVariable = "PLANETARY_ROVER_SCRIPT";

    /// <summary>For a film: a picture every so many ticks of the script's last key too, from the same place unless --view is left out.</summary>
    private const string RoverScriptEveryVariable = "PLANETARY_ROVER_SCRIPT_EVERY";

    // A hidden capture only, before the frame loop: the same script always ends in the same place and picture.
    private static void RunRoverScript(VulkanRenderer renderer, Stage stage, LightingSettings sun, WalkCamera camera, RoverDrive? drive, string script, Options options, Action updateHud)
    {
        if (!options.Hidden || options.CaptureDirectory is not { } folder) throw new InvalidDataException("A rover script needs --hidden and --capture-dir.");
        if (drive is null || !drive.Enter(new(camera.Eye, camera.Target))) throw new InvalidDataException("There is no rover to drive.");
        var every = Environment.GetEnvironmentVariable(RoverScriptEveryVariable) is not { Length: > 0 } text ? 0
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var given) && given is > 0 and <= 3600 ? given : throw new InvalidDataException($"{RoverScriptEveryVariable} is not a number of ticks.");
        var words = script.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var frame = 0;
        foreach (var (word, held) in words.Index())
        {
            if (!int.TryParse(held.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks > 36_000) throw new InvalidDataException($"'{held}' is not a key and a number of ticks.");
            RoverDrive.Stick stick = held[0] switch { 'W' => new(1, 0), 'S' => new(-1, 0), 'D' => new(0, 1), 'A' => new(0, -1), _ => throw new InvalidDataException($"'{held}' does not start with W, S, A or D.") };
            var refused = 0;
            for (var i = 0; i < ticks; i++)
            {
                drive.Tick(stick);
                if (drive.Blocked != RoverBlock.None) refused++;
                if (every > 0 && word == words.Length - 1 && i % every == 0) Shoot(Path.Combine(folder, $"rover-{frame++:0000}.png"));
            }

            Console.WriteLine(FormattableString.Invariant($"ROVER SCRIPT {held}: at {drive.Position}, heading {drive.Heading:F4}, {refused} ticks refused{(drive.Blocked == RoverBlock.None ? "" : $", {drive.Reason()}")}{(drive.Rock is { } hit ? FormattableString.Invariant($" at {hit.Place}") : "")}{(drive.Arms is null ? "" : $", wheels {string.Join(' ', drive.Lifts.Select(lift => (lift * 100).ToString("F0", CultureInfo.InvariantCulture)))} cm up")}"));
        }

        var file = Path.Combine(folder, "rover-script.png");
        Shoot(file);
        Console.WriteLine($"ROVER SCRIPT wrote {file}");

        void Shoot(string path)
        {
            (renderer.RoverMotion, renderer.RoverArms) = (drive.Motion, drive.Arms);
            if (options.ViewPath is null)
            {
                var chase = drive.Camera(0);
                camera.SetView(chase.Eye, chase.Target);
            }

            updateHud();
            var written = false;
            for (var attempt = 0; attempt < 3 && !written; attempt++)
                written = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), DistantViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, drive.Position, 12), path);
            if (!written || !File.Exists(path)) throw new InvalidOperationException("The rover script's picture failed.");
        }
    }
}

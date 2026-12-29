using System.Globalization;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    /// <summary>Drives the rover by a fixed list of held keys, then takes one picture: "D60 W900" is right for 60 ticks, then ahead for 900.</summary>
    private const string RoverScriptVariable = "PLANETARY_ROVER_SCRIPT";

    // A hidden capture only, before the frame loop: the same script always ends in the same place and picture.
    private static void RunRoverScript(VulkanRenderer renderer, Stage stage, LightingSettings sun, WalkCamera camera, RoverDrive? drive, string script, Options options, Action updateHud)
    {
        if (!options.Hidden || options.CaptureDirectory is not { } folder) throw new InvalidDataException("A rover script needs --hidden and --capture-dir.");
        if (drive is null || !drive.Enter(new(camera.Eye, camera.Target))) throw new InvalidDataException("There is no rover to drive.");
        foreach (var held in script.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(held.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks > 36_000) throw new InvalidDataException($"'{held}' is not a key and a number of ticks.");
            RoverDrive.Stick stick = held[0] switch { 'W' => new(1, 0), 'S' => new(-1, 0), 'D' => new(0, 1), 'A' => new(0, -1), _ => throw new InvalidDataException($"'{held}' does not start with W, S, A or D.") };
            var refused = 0;
            for (var i = 0; i < ticks; i++)
            {
                drive.Tick(stick);
                if (drive.Blocked != RoverBlock.None) refused++;
            }

            Console.WriteLine(FormattableString.Invariant($"ROVER SCRIPT {held}: at {drive.Position}, heading {drive.Heading:F4}, {refused} ticks refused{(drive.Blocked == RoverBlock.None ? "" : $", {drive.Reason()}")}{(drive.Rock is { } hit ? FormattableString.Invariant($" at {hit.Place}") : "")}"));
        }

        renderer.RoverMotion = drive.Motion;
        if (options.ViewPath is null)
        {
            var chase = drive.Camera(0);
            camera.SetView(chase.Eye, chase.Target);
        }

        updateHud();
        var file = Path.Combine(folder, "rover-script.png");
        var written = false;
        for (var attempt = 0; attempt < 3 && !written; attempt++)
            written = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), DistantViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, drive.Position, 12), file);
        if (!written || !File.Exists(file)) throw new InvalidOperationException("The rover script's picture failed.");
        Console.WriteLine($"ROVER SCRIPT wrote {file}");
    }
}

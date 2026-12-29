using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    /// <summary>One flight or walk to a rock, then one picture: "land EAST,NORTH" or "walk EAST,NORTH EAST,NORTH", in metres.</summary>
    private const string RockScriptVariable = "PLANETARY_ROCK_SCRIPT";

    // A hidden capture only, before the frame loop, like the rover's: the same script always ends in the same place and picture.
    private static void RunRockScript(VulkanRenderer renderer, Stage stage, LightingSettings sun, WalkCamera camera, RobotPilot? robots, DroneFlight? flight, string script, Options options, Action updateHud)
    {
        if (!options.Hidden || options.CaptureDirectory is not { } folder) throw new InvalidDataException("A rock script needs --hidden and --capture-dir.");
        var words = script.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var places = words.Skip(1).Select(word => word.Split(',') is [var e, var n] && float.TryParse(e, CultureInfo.InvariantCulture, out var east) && float.TryParse(n, CultureInfo.InvariantCulture, out var north)
            && float.IsFinite(east) && float.IsFinite(north) ? new Vector2(east, -north) : throw new InvalidDataException($"'{word}' is not an east and a north.")).ToArray();
        var file = Path.Combine(folder, "rock-script.png");
        switch (words.FirstOrDefault(), places.Length)
        {
            case ("land", 1):
                if (robots is null || flight is null || !flight.Launch()) throw new InvalidDataException("There is no drone to fly: PLANETARY_ROBOT_VIEW=drone.");
                FlyTo(places[0]);
                Console.WriteLine($"ROCK SCRIPT over the place at {flight.Position}: landing {(flight.Land() ? "accepted" : "refused")}, {(flight.Reason() is { Length: > 0 } why ? why : "nothing in the way")}");
                for (var i = 0; i < 120 * 60 && flight.Active; i++) flight.Update(1f / 120, default);
                Console.WriteLine(FormattableString.Invariant($"ROCK SCRIPT the drone is {flight.Mode} at {flight.Position}, {Vector2.Distance(places[0], new(flight.Position.X, flight.Position.Z)):F2} m from the place asked for"));
                // Always towards the place that was asked for, so that two runs show the same rock.
                var spot = Geometry.World(places[0].X, -places[0].Y, stage.Ground!(places[0].X, -places[0].Y)!.Value);
                if (!DrawDroneView(renderer, stage, sun, robots, flight, file, new(spot + new Vector3(1.5f, .75f, 1.9f), spot + new Vector3(0, .2f, 0), 40), false)) throw new InvalidOperationException("The rock script's picture failed.");
                break;
            case ("walk", 2):
                var eye = Geometry.World(places[0].X, -places[0].Y, stage.Ground!(places[0].X, -places[0].Y)!.Value + stage.EyeHeight);
                var ahead = Vector2.Normalize(places[1] - places[0]);
                camera.SetView(eye, eye + new Vector3(ahead.X, 0, ahead.Y));
                var stops = new List<string>();
                for (var i = 0; i < 60 * 60 && Vector2.Dot(places[1] - new Vector2(camera.Eye.X, camera.Eye.Z), ahead) > 0; i++)
                {
                    var before = camera.Eye;
                    camera.Walk(1, 0, 1f / 60);
                    if (camera.Reason() is { Length: > 0 } stop && !stops.Contains(stop)) stops.Add(stop);
                    if (camera.Eye == before) break;
                }

                Console.WriteLine($"ROCK SCRIPT the walker is at {camera.Eye}; {(stops.Count == 0 ? "nothing in the way" : "stopped by " + string.Join(" and ", stops))}");
                camera.Look(0, -.75f);
                updateHud();
                if (!renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), DistantViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), file)) throw new InvalidOperationException("The rock script's picture failed.");
                break;
            default: throw new InvalidDataException("A rock script is \"land EAST,NORTH\" or \"walk EAST,NORTH EAST,NORTH\".");
        }

        Console.WriteLine($"ROCK SCRIPT wrote {file}");

        // By the sticks, like a pilot: it can be stopped by everything that stops one.
        void FlyTo(Vector2 place)
        {
            for (var i = 0; i < 120 * 60; i++)
            {
                var way = place - new Vector2(flight.Position.X, flight.Position.Z);
                var forward = new Vector2(MathF.Sin(flight.Yaw), -MathF.Cos(flight.Yaw));
                var speed = way.Length() > 1e-4f ? Vector2.Normalize(way) * Math.Min(2.2f, way.Length() * 1.2f) : Vector2.Zero;
                if (way.Length() < .004f && i > 240) return;
                // A stick at rest hands over to the automatic flight, so it keeps a trace of up.
                flight.Update(1f / 120, new(Vector2.Dot(speed, forward) / 3.2f, Vector2.Dot(speed, new(-forward.Y, forward.X)) / 2.4f, i < 240 ? 1 : 1e-4f, 0));
            }

            throw new InvalidDataException($"The drone did not get there; it is at {flight.Position}, {flight.LastMotionLimit}.");
        }
    }
}

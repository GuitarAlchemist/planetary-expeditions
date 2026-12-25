using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Illustrative, seeded weather animation. An explicit scene second supports identical replays; live time
/// belongs to Program (never the renderer or a shader). No link to current Martian weather.</summary>
internal sealed record WeatherMotion(double? FixedSecond)
{
    public const string Variable = "PLANETARY_MARS_WEATHER_MOTION";
    public const string SecondVariable = "PLANETARY_MARS_WEATHER_SECOND";
    public const double MaxSecond = 86400;
    // A small assumed constant advection at the height of the cloud sheet, in kilometres/second, east/south.
    private static readonly Vector2 CloudVelocity = new(.014f, -.006f);
    private const double RecurSeconds = 150;
    private const double FirstDustSecond = 8;
    private const float FadeSeconds = 2;
    public readonly record struct DustMoment(float Seconds, float Opacity);

    public static WeatherMotion? Read(string? mode, string? fixedSecond, bool hidden)
    {
        if (string.IsNullOrEmpty(mode) || mode == "0") return null;
        if (mode != "1") throw new InvalidDataException($"{Variable} is 0 or 1.");
        if (fixedSecond is null)
        {
            if (hidden) throw new InvalidDataException($"Hidden weather motion requires an explicit {SecondVariable}.");
            return new WeatherMotion((double?)null);
        }
        if (!double.TryParse(fixedSecond, NumberStyles.Float, CultureInfo.InvariantCulture, out var second)
            || !double.IsFinite(second) || second < 0 || second > MaxSecond)
            throw new InvalidDataException($"{SecondVariable} is a finite second from 0 to {MaxSecond}.");
        return new WeatherMotion(second);
    }

    public double Second(double sceneSecond) => FixedSecond ?? Math.Clamp(
        double.IsFinite(sceneSecond) ? sceneSecond : 0, 0, MaxSecond);
    public Vector2 CloudOffset(double sceneSecond) => CloudVelocity * (float)Second(sceneSecond);

    public DustMoment? DustAt(double sceneSecond)
    {
        var time = Second(sceneSecond);
        // One passing column now and then. No teleport is drawn because the entire interval outside the path is empty.
        var local = (float)((time - FirstDustSecond) % RecurSeconds);
        if (time < FirstDustSecond || local <= 0 || local >= DustDevil.LastSecond) return null;
        var fade = Math.Clamp(Math.Min(local, DustDevil.LastSecond - local) / FadeSeconds, 0, 1);
        return new DustMoment(local, fade * fade * (3 - 2 * fade));
    }
}

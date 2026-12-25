using System.Diagnostics;
using System.Globalization;

namespace PlanetaryExpeditions;

internal enum VisualTraceKind { F9, F4, Submit }

/// <summary>
/// Optional host-side receipt: a key handler and the successful queue submission
/// share the GPU timestamp frame ID. This does not measure display latency.
/// </summary>
internal sealed class VisualTimingTrace : IDisposable
{
    internal const string PathVariable = "PLANETARY_VISUAL_TIMES";
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly StreamWriter writer;

    private VisualTimingTrace(string path)
    {
        // Never silently overwrite a previous experiment.
        writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        writer.WriteLine("frame_id,kind,host_ms,mode,capture");
    }

    internal static VisualTimingTrace? Open() =>
        Environment.GetEnvironmentVariable(PathVariable) is { Length: > 0 } path ? new(path) : null;

    internal void Record(int frame, VisualTraceKind kind, RasterMode mode, bool capture = false)
    {
        var milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{frame},{kind},{milliseconds:F6},{mode},{(capture ? 1 : 0)}"));
    }

    public void Dispose() => writer.Dispose();
}

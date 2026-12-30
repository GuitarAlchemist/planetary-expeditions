using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>The demo's round, shown by the owner of the places. Off unless PLANETARY_DEMO_CIRCUIT names the file of its shots.</summary>
internal sealed partial class SiteGuide : ICircuitScene
{
    public const string CircuitVariable = "PLANETARY_DEMO_CIRCUIT"; // the file of the shots
    public const string CircuitIdleVariable = "PLANETARY_DEMO_CIRCUIT_SECONDS"; // without any input before it starts: 10 to 3600, 60 if not given
    private const float PointerSlack = 4; // pixels: a table that trembles is not a person

    private Circuit? _circuit;
    private double _circuitIdle = 60, _quietSince = double.NaN;
    private double2? _pointer;
    private (string Id, Task<SiteScene> Read, CancellationTokenSource Stop)? _ahead;
    private Vertex[] _veil = [];
    private (float, CircuitTitle?)? _veiled;

    public bool CircuitRunning => _circuit?.Running == true;

    /// <summary>Whether Jezero may be left now. Set by the scene, which alone knows whether someone drives, flies or reads.</summary>
    public Func<bool>? MayStartCircuit { get; set; }

    internal Circuit? OpenCircuit(Action<string>? say = null)
    {
        if (Environment.GetEnvironmentVariable(CircuitVariable) is not { Length: > 0 } path || path is "0" or "off") return null;
        try
        {
            if (Environment.GetEnvironmentVariable(CircuitIdleVariable) is { Length: > 0 } text) _circuitIdle = double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var s) && s is >= 10 and <= 3600 ? s : throw new InvalidDataException($"{CircuitIdleVariable} is 10 to 3600");
            return _circuit = new(this, CircuitFile.Load(path), _french, say ?? Console.WriteLine);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.WriteLine($"CIRCUIT off: {e.Message}");
            return null;
        }
    }

    internal void StopCircuit(string why)
    {
        _quietSince = double.NaN;
        _circuit?.Stop(why);
        if (_circuit is { Running: false }) DropAhead();
    }

    // Any key, Escape included, ends the round and does nothing else: it was pressed at a film, not at the scene behind it.
    private bool CircuitTakes(GlfwKeyAction action)
    {
        var running = CircuitRunning;
        if (action != GlfwKeyAction.Release) StopCircuit("a key");
        return running;
    }

    private void CircuitPointer(double2 position)
    {
        if (_pointer is { } last && Math.Abs(position.X - last.X) + Math.Abs(position.Y - last.Y) < PointerSlack) return;
        _pointer = position;
        StopCircuit("the pointer");
    }

    /// <summary>Null: no round, the frame goes on as ever. True: a place was drawn. False: Jezero is to be drawn, under the veil.</summary>
    private bool? CircuitFrame(double now, float seconds)
    {
        if (_circuit is not { } circuit) return null;
        if (!circuit.Running)
        {
            if (Busy || MayStartCircuit?.Invoke() != true) _quietSince = double.NaN;
            else if (double.IsNaN(_quietSince)) _quietSince = now;
            else if (now - _quietSince >= _circuitIdle)
            {
                Opened?.Invoke();
                circuit.Start();
            }

            if (!circuit.Running) return null;
        }

        if (!_renderer.Ready())
        {
            StopCircuit("the window was put away");
            return null;
        }

        circuit.Advance(seconds);
        if (!circuit.Running) DropAhead();
        if (_scene is not { } scene) return false;
        Draw(scene, null);
        return true;
    }

    private void EndCircuit()
    {
        StopCircuit("the window closes");
        DropAhead();
    }

    private void DropAhead()
    {
        if (_ahead is not { } ahead) return;
        _ahead = null;
        ahead.Stop.Cancel();
        ((IAsyncResult)ahead.Read).AsyncWaitHandle.WaitOne(); // it holds files; it stops a few megabytes further on
        _ = ahead.Read.Exception;
        ahead.Stop.Dispose();
    }

    (int Width, int Height) ICircuitScene.Size => _renderer.Size;

    void ICircuitScene.Read(CircuitShot shot)
    {
        DropAhead();
        var stop = new CancellationTokenSource();
        var entry = SiteCatalog.All.FirstOrDefault(e => e.Id == shot.Id);
        _ahead = (shot.Id, Task.Run(() => entry is null ? throw new InvalidDataException("there is no such place here")
            : !Directory.Exists(FolderOf(entry)) ? throw new InvalidDataException("its data are not here")
            : Read(entry, stop.Token, whole: true)), stop); // a demo is never a place without what it wears, whatever PLANETARY_SITES_WHOLE says
    }

    bool ICircuitScene.HasRead(string id) => _ahead is { } ahead && ahead.Id == id && ahead.Read.IsCompleted;

    CircuitGround ICircuitScene.Enter(string id)
    {
        if (_ahead is not { } ahead || ahead.Id != id) throw new InvalidDataException("it was not read");
        _ahead = null;
        try
        {
            var next = ahead.Read.GetAwaiter().GetResult();
            Leave(silent: true);
            Enter(next);
            return next.View.ForShots;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or VkResultError or OperationCanceledException)
        {
            throw new InvalidDataException(e.Message.ReplaceLineEndings(" "), e);
        }
        finally
        {
            ahead.Stop.Dispose();
        }
    }

    bool ICircuitScene.Look(Vector3 eye, Vector3 direction, bool film) => _scene?.View.Put(eye, direction, film) == true;

    void ICircuitScene.Veil(float dark, CircuitTitle? title)
    {
        if (_veiled == (dark, title)) return;
        _veiled = (dark, title);
        _renderer.SetCircuitVeil(CircuitWords.Build(_renderer.Size, dark, title, RealText.Active!));
    }

    void ICircuitScene.Home()
    {
        if (_scene is null) return;
        Leave(silent: true);
        Returned?.Invoke();
    }

    /// <summary>The round as pictures, one every so many of a second, for a film and for the checks. The camera, the words and the ways are the live ones.</summary>
    /// <param name="only">The first picture, the one after the last, and one in how many: the others are advanced through, not drawn.</param>
    internal void FilmCircuit(string folder, double fps, (int From, int To, int Each) only, Func<string, bool> jezero)
    {
        var circuit = OpenCircuit() ?? throw new InvalidOperationException($"{CircuitVariable} names no usable file");
        if (!jezero(Path.Combine(folder, "jezero-avant.png"))) throw new InvalidOperationException("Jezero could not be drawn");
        using var log = new StreamWriter(Path.Combine(folder, "circuit.jsonl")) { AutoFlush = true };
        circuit.Start();
        for (var frame = 0; circuit.Running; frame++)
        {
            // The dark lasts as long as the reading, which is not the same twice: a film waits for it outside of its own time.
            if (_ahead is { } ahead && circuit.Now == Circuit.Phase.Dark) ((IAsyncResult)ahead.Read).AsyncWaitHandle.WaitOne();
            circuit.Advance(1 / fps);
            var drawn = frame >= only.From && frame < only.To && (frame - only.From) % only.Each == 0;
            var path = Path.Combine(folder, $"f{frame:00000}.png");
            var clock = Stopwatch.StartNew();
            if (drawn && !(_scene is { } scene ? Draw(scene, path) : jezero(path))) throw new InvalidOperationException("a picture could not be drawn");
            var view = _scene?.View;
            log.WriteLine(JsonSerializer.Serialize(new { frame, phase = circuit.Now.ToString(), place = _scene?.Id, at = Math.Round(circuit.At.Seconds, 4), eye = view is null ? null : new[] { view.Eye.X, view.Eye.Y, view.Eye.Z }, look = view is null ? null : new[] { view.Direction.X, view.Direction.Y, view.Direction.Z }, drawn, ms = Math.Round(clock.Elapsed.TotalMilliseconds) }));
            if (frame >= only.To) { circuit.Stop("the film has what it asked for"); break; }
        }

        DropAhead();
        if (!jezero(Path.Combine(folder, "jezero-apres.png"))) throw new InvalidOperationException("Jezero could not be drawn");
        var same = File.ReadAllBytes(Path.Combine(folder, "jezero-avant.png")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "jezero-apres.png")));
        Console.WriteLine($"CIRCUIT FILM: Jezero after is {(same ? "the same picture, byte for byte" : "ANOTHER PICTURE")}.");
        if (!same) throw new InvalidOperationException("Jezero is not as it was left");
    }
}

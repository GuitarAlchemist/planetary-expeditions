using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>What shows the shots. One owner has it: the scene that owns the window, the renderer and the places. The circuit asks; it holds none of them.</summary>
internal interface ICircuitScene
{
    /// <summary>The picture is this large. The circuit never changes it, and ends if it changes.</summary>
    (int Width, int Height) Size { get; }

    /// <summary>Begins to read the place of a shot beside the frames. The picture stays as it is. A place without what it wears is refused here (<see cref="SiteDressing"/>).</summary>
    void Read(CircuitShot shot);

    /// <summary>Whether it has been read. Throws <see cref="InvalidDataException"/> when it is refused.</summary>
    bool HasRead(string id);

    /// <summary>Puts the place that was read on the screen. Only asked in the dark. Throws <see cref="InvalidDataException"/> when the card refuses.</summary>
    CircuitGround Enter(string id);

    /// <summary>One pose of the place on the screen. False: the place does not allow it, and nothing has moved.</summary>
    bool Look(Vector3 eye, Vector3 direction, bool film);

    /// <summary>Darkness from 0 to 1, and a title with its own opacity. A null title takes the words away.</summary>
    void Veil(float dark, CircuitTitle? title);

    /// <summary>Jezero, as it was left. May be asked at any moment, more than once.</summary>
    void Home();
}

internal readonly record struct CircuitTitle(string Name, string Line, float Opacity, bool Centred);

/// <summary>
/// The demo's round: Jezero darkens, each place appears already moving, says its name, and goes while still moving; at the end Jezero comes back. The
/// next place is read during the shot before it, so that the dark between two is short and carries the next name. Any input ends it at once. Only a
/// camera moves: nothing here knows a robot, a ground to walk on or a clock.
/// </summary>
internal sealed class Circuit
{
    internal enum Phase { Off, Leaving, Dark, Playing, Returning }

    // CHOSEN by eye, in seconds.
    internal const double Fade = .9, ShortestDark = 1.1, LongestRead = 40, LongestFrame = .1, TitleFrom = .5, TitleFor = 5, TitleFade = .7;

    private readonly ICircuitScene _scene;
    private readonly CircuitFile _file;
    private readonly bool _french;
    private readonly Action<string> _say;
    private readonly List<(string Id, string Why)> _out = [];
    private (int, int) _size;
    private int _next, _shown;
    private double _time;
    private CircuitShot? _shot;
    private CircuitRail? _rail;

    public Circuit(ICircuitScene scene, CircuitFile file, bool french, Action<string> say) => (_scene, _file, _french, _say) = (scene, file, french, say);

    public Phase Now { get; private set; }
    public bool Running => Now != Phase.Off;
    /// <summary>The shot on the screen, and its time.</summary>
    public (string? Id, double Seconds) At => (Now == Phase.Playing ? _shot!.Id : null, _time);
    public IReadOnlyList<(string Id, string Why)> Refused => _out;
    /// <summary>The places that were shown to their end since the start.</summary>
    public int Shown => _shown;

    public void Start()
    {
        if (Running) return;
        (_next, _shown, _time, _size, _shot, _rail) = (0, 0, 0, _scene.Size, null, null);
        _out.Clear();
        _say($"CIRCUIT start: {_file.Shots.Length} shots, file {_file.Sha256[..8]}, {_size.Item1}x{_size.Item2}; camera only, no robot moves");
        Now = Phase.Leaving;
        ReadNext();
    }

    /// <summary>Ends it now, in this very call: Jezero, no veil, no words.</summary>
    public void Stop(string why)
    {
        if (!Running) return;
        var at = Now;
        Now = Phase.Off;
        _scene.Home();
        _scene.Veil(0, null);
        _say($"CIRCUIT stopped: {why}, while {at} {_shot?.Id} {_time:F1} s; {_shown} shown, Jezero as it was left");
    }

    /// <summary>Once a frame. A frame that was late does not make the camera leap: it goes on from where it was.</summary>
    public void Advance(double seconds)
    {
        if (!Running) return;
        if (_scene.Size != _size) { Stop("the size of the picture changed"); return; }
        if (!(seconds >= 0)) { Stop("time went back"); return; }
        _time += Math.Min(seconds, LongestFrame);
        try
        {
            switch (Now)
            {
                case Phase.Leaving:
                    _scene.Veil(Ease(_time / Fade), null);
                    if (_time >= Fade) Darken();
                    break;
                case Phase.Dark: Wait(); break;
                case Phase.Playing: Play(); break;
                case Phase.Returning:
                    _scene.Veil(1 - Ease(_time / Fade), null);
                    if (_time < Fade) break;
                    Now = Phase.Off;
                    _scene.Veil(0, null);
                    _say($"CIRCUIT complete: {_shown} of {_file.Shots.Length} shown{string.Concat(_out.Select(o => $"; {o.Id} out: {o.Why}"))}; Jezero as it was left");
                    break;
            }
        }
        catch (InvalidDataException e) when (_shot is { } shot)
        {
            Out(shot, e.Message);
        }
    }

    private void Darken()
    {
        (Now, _time, _rail) = (Phase.Dark, 0, null);
        if (_shot is null) { Return(); return; }
        _scene.Veil(1, null);
    }

    private void Wait()
    {
        var shot = _shot!;
        var title = (float)Math.Clamp(_time / .4, 0, 1);
        _scene.Veil(1, Title(shot, title, centred: true));
        if (!_scene.HasRead(shot.Id))
        {
            if (_time > LongestRead) throw new InvalidDataException("it took too long to read");
            return;
        }

        if (_time < ShortestDark) return;
        var ground = _scene.Enter(shot.Id);
        _rail = CircuitRail.Lay(shot, ground, out var why) ?? throw new InvalidDataException(why);
        var m = _rail.Measured;
        _say(FormattableString.Invariant($"CIRCUIT {shot.Id}: {_rail.Seconds:F1} s, {m.Travel:F1} m, {m.Turned:F0} degrees, {m.Speed:F2} m/s, never under {m.Lowest:F2} m, rail {_rail.Sha256[..8]}"));
        (Now, _time) = (Phase.Playing, 0);
        ReadAfter(); // before the first pose: a place that refuses it is left for the next one, not for the end
        Play();
    }

    private CircuitShot? _after;

    private void Play()
    {
        var (shot, rail) = (_shot!, _rail!);
        var (eye, direction) = rail.At(_time);
        if (!_scene.Look(eye, direction, shot.Film)) throw new InvalidDataException(FormattableString.Invariant($"the place refused the camera at {_time:F2} s"));
        var dark = Math.Max(1 - Ease(_time / Fade), Ease((_time - (rail.Seconds - Fade)) / Fade));
        var word = Math.Min(Ease((_time - TitleFrom) / TitleFade), 1 - Ease((_time - TitleFrom - Math.Min(TitleFor, rail.Seconds - (2 * Fade) - TitleFade)) / TitleFade));
        _scene.Veil(dark, word > 0 ? Title(shot, word, centred: false) : null);
        if (_time < rail.Seconds) return;
        _shown++;
        _say($"CIRCUIT {shot.Id}: shown to its end");
        _shot = _after;
        Darken();
    }

    private void Out(CircuitShot shot, string why)
    {
        _out.Add((shot.Id, why));
        _say($"CIRCUIT {shot.Id} out: {why}");
        _scene.Home();
        if (Now is Phase.Playing) _shot = _after; else ReadNext();
        Darken();
    }

    private void ReadNext()
    {
        _shot = _next < _file.Shots.Length ? _file.Shots[_next++] : null;
        if (_shot is { } shot) _scene.Read(shot);
    }

    private void ReadAfter()
    {
        var playing = _shot;
        ReadNext();
        (_after, _shot) = (_shot, playing);
    }

    private void Return()
    {
        _scene.Home();
        _scene.Veil(1, null);
        (Now, _time) = (Phase.Returning, 0);
    }

    private CircuitTitle Title(CircuitShot shot, float opacity, bool centred) => new(_french ? shot.Name.Fr : shot.Name.En, _french ? shot.Line.Fr : shot.Line.En, opacity, centred);

    private static float Ease(double t)
    {
        var x = (float)Math.Clamp(t, 0, 1);
        return x * x * (3 - (2 * x));
    }
}

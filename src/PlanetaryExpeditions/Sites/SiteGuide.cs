using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>
/// The way from Jezero to the other places and back, in the ordinary scene. Off unless PLANETARY_SITES names the folder of the
/// places. One key, F5, opens the list; all other keys it uses mean something only while the list is open or at a place,
/// and then the ordinary scene does not see them.
/// </summary>
internal sealed class SiteGuide : IDisposable
{
    public const string Variable = "PLANETARY_SITES";
    public const string TourVariable = "PLANETARY_SITES_TOUR";
    public const GlfwKey MenuKey = GlfwKey.F5; // beside F6, F7 and F8, which go to the moons and back

    private readonly GlfwWindow _window;
    private readonly VulkanRenderer _renderer;
    private readonly string _root;
    private readonly bool _french, _live;
    private readonly SiteMenu _menu = new();
    private readonly HashSet<GlfwKey> _held = [];
    private readonly Dictionary<string, string> _refused = [];
    private SiteScene? _scene;

    // One reader at a time. A visit that is given up is told to stop and stays here until it has: only then may the next one begin.
    private sealed record Reading(SiteEntry Entry, Task<SiteScene> Read, CancellationTokenSource Stop)
    {
        public bool GivenUp { get; set; }
    }

    private Reading? _loading;
    private SiteEntry? _next;

    private double2? _dragged;
    private Vector2 _look;
    private string _title = "", _status = "", _shownMenu = "", _shownWords = "";
    private double _nextWords;

    private SiteGuide(GlfwWindow window, VulkanRenderer renderer, string root)
    {
        (_window, _renderer, _root) = (window, renderer, root);
        _french = RealText.Active!.IsFrench;
        _live = Environment.GetEnvironmentVariable(SiteBricksTuner.Variable) == "1";
        window.OnFocus += (_, _) => LetGo();
        window.OnMouseButton += (w, button, action, _) =>
        {
            _dragged = Away && !_menu.Open && action == GlfwButtonAction.Press ? w.CursorPos : null;
            if (_menu.Open && button == GlfwMouseButton.Left && action == GlfwButtonAction.Press && Pixel(w.CursorPos) is { } at) Click(at);
        };
        window.OnCursorPos += (_, position) =>
        {
            if (_menu.Open && Pixel(position) is { } at && SiteMenu.RowAt(_renderer.Size, Rows().Count, at) is >= 0 and var row && Rows()[row].Enabled) _menu.Point(row);
            if (_dragged is not { } last) return;
            _look += new Vector2((float)(position.X - last.X), (float)(last.Y - position.Y)) * 0.003f;
            _dragged = position;
        };
    }

    /// <summary>Whether one is elsewhere than at Jezero.</summary>
    public bool Away => _scene is not null;

    /// <summary>While true, keys and mouse belong to the list or to the place, not to the ordinary scene.</summary>
    public bool Busy => Away || _menu.Open;

    public bool Touring => Tour is "1" || Tour.StartsWith("refusals", StringComparison.Ordinal);

    /// <summary>"1": every way between two places. "refusals", or "refusals:place,place": the card refuses each step of opening one.</summary>
    internal string Tour { get; private init; } = "";

    internal string FolderOf(SiteEntry entry) => Path.Combine(_root, entry.Folder);

    /// <summary>Opens Jezero's own map with its marked places, when it is on. Set by the scene.</summary>
    public Action? OpenMap { get; set; }

    /// <summary>Called when the list opens over Jezero, so that nothing goes on walking.</summary>
    public Action? Opened { get; set; }

    /// <summary>Called when one is back at Jezero.</summary>
    public Action? Returned { get; set; }

    /// <summary>The guide, or null when it is off or cannot work. Its absence changes nothing.</summary>
    public static SiteGuide? FromEnvironment(GlfwWindow window, VulkanRenderer renderer, bool ordinaryJezero)
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } root) return null;
        var why = !ordinaryJezero ? "only the ordinary Jezero scene has it"
            : RealText.Active is null ? $"it needs {RealText.EnabledVariable}=1 with a usable font"
            : !Directory.Exists(root) ? $"there is no folder {root}" : null;
        if (why is not null)
        {
            Console.WriteLine($"SITES off: {why}.");
            return null;
        }

        Console.WriteLine($"SITES {MenuKey}: the list of places | there: W A S D move, R F up and down, Shift faster, arrows or drag look, Home start again, Escape or F8 Jezero.");
        return new(window, renderer, Path.GetFullPath(root)) { Tour = Environment.GetEnvironmentVariable(TourVariable) ?? "" };
    }

    /// <summary>A key, before the ordinary scene sees it. True when it was for the list or the place.</summary>
    /// <param name="free">Whether one plainly stands at Jezero: not driving, flying, on a moon, in the telescope or in a menu.</param>
    public bool Takes(GlfwKey key, GlfwKeyAction action, bool free)
    {
        if (action == GlfwKeyAction.Release) _held.Remove(key);
        if (!Busy && !(key == MenuKey && action == GlfwKeyAction.Press)) return false;
        if (action != GlfwKeyAction.Press) return true;
        if (key == MenuKey)
        {
            if (_menu.Open) CloseMenu();
            else if (Away || free) OpenMenu();
            else Console.WriteLine("SITES: first come back to walking at Jezero.");
            return true;
        }

        if (_menu.Open)
        {
            switch (key)
            {
                case GlfwKey.Escape: CloseMenu(); break;
                case GlfwKey.Up: _menu.Step(-1, Rows()); break;
                case GlfwKey.Down: _menu.Step(1, Rows()); break;
                case GlfwKey.Enter or GlfwKey.KpEnter: Choose(_menu.Selected); break;
                case GlfwKey.F8: Choose(0); break;
                case var digit when (int)digit is >= '1' and <= '9': Choose((int)digit - '1'); break; // GLFW numbers these keys by their characters
            }

            return true;
        }

        switch (key)
        {
            case GlfwKey.Escape or GlfwKey.F8: Leave(); break;
            case GlfwKey.Home: _scene!.View.Reset(); break;
            default: _held.Add(key); break;
        }

        return true;
    }

    /// <summary>
    /// Once a frame, before the ordinary scene. True when a place was drawn, and the ordinary scene must not be.
    /// A place is read beside the frames: Jezero, or the place one is leaving, stays on screen until then.
    /// </summary>
    public bool Frame(double now, float seconds)
    {
        if (_loading is { Read.IsCompleted: true }) Finish();

        ShowMenu();
        if (_scene is not { } scene) return false;
        if (!_menu.Open)
        {
            scene.View.Turn(_look.X + (Axis(GlfwKey.Right, GlfwKey.Left) * seconds), _look.Y + (Axis(GlfwKey.Up, GlfwKey.Down) * seconds));
            scene.View.Move(Axis(GlfwKey.W, GlfwKey.S), Axis(GlfwKey.D, GlfwKey.A), Axis(GlfwKey.R, GlfwKey.F), seconds, _held.Contains(GlfwKey.LeftShift) || _held.Contains(GlfwKey.RightShift));
        }

        _look = default;
        if (_renderer.SiteTuner?.Update(now) is { } tuned) Console.WriteLine($"SITES {tuned}");
        if (!_renderer.Ready())
        {
            Thread.Sleep(50); // minimized
            return true;
        }

        if (now >= _nextWords)
        {
            _nextWords = now + .25;
            ShowWords(scene);
        }

        Draw(scene, null);
        return true;

        int Axis(GlfwKey plus, GlfwKey minus) => (_held.Contains(plus) ? 1 : 0) - (_held.Contains(minus) ? 1 : 0);
    }

    public void Dispose()
    {
        GiveUp();
        try { _loading?.Read.Wait(TimeSpan.FromSeconds(10)); }
        catch (AggregateException) { } // refused or stopped: nobody is waiting for it
        _renderer.CloseSites();
    }

    // Reads beside the frames, or says what comes after the one that is still stopping.
    private void Begin(SiteEntry entry)
    {
        if (_loading is { GivenUp: true })
        {
            _next = entry;
            return;
        }

        var stop = new CancellationTokenSource();
        _loading = new(entry, Task.Run(() => Read(entry, stop.Token)), stop);
    }

    private void Finish()
    {
        var done = _loading!;
        _loading = null;
        done.Stop.Dispose();
        if (!done.GivenUp) Arrive(done.Entry, done.Read);
        else
        {
            _ = done.Read.Exception; // seen: it was told to stop
            if (_next is { } entry)
            {
                _next = null;
                Begin(entry);
            }
        }
    }

    private void GiveUp()
    {
        _next = null;
        if (_loading is not { GivenUp: false } reading) return;
        reading.GivenUp = true;
        reading.Stop.Cancel();
        Console.WriteLine($"SITES {reading.Entry.Id}: given up while it was being read.");
    }

    /// <summary>Goes to a place as a person does from the list, and waits. For the tour, which has no frames to keep going.</summary>
    internal SiteScene Go(SiteEntry entry)
    {
        GiveUp();
        Begin(entry);
        while (_loading is { } reading)
        {
            ((IAsyncResult)reading.Read).AsyncWaitHandle.WaitOne();
            Finish();
        }

        return _scene?.Id == entry.Id ? _scene : throw new InvalidOperationException($"{entry.Id} could not be opened: {_refused.GetValueOrDefault(entry.Id)}");
    }

    internal void Leave(bool silent = false)
    {
        if (_scene is null) return;
        _renderer.LeavePlace();
        _scene = null;
        LetGo();
        _shownWords = "";
        if (silent) return;
        _window.Title = _title;
        Returned?.Invoke();
        Console.WriteLine("SITES back at Jezero, as it was left.");
    }

    internal bool Draw(SiteScene scene, string? path)
    {
        var (center, radius) = scene.Shadow(scene.View.Eye, _renderer.ShadowTexels);
        return _renderer.DrawFrame(scene.View.Near(_renderer.Size), scene.View.Around(_renderer.Size), Geometry.SunView(scene.Sun, center, radius), path);
    }

    internal void ShowWords(SiteScene scene)
    {
        var (width, height) = _renderer.Size;
        var lines = scene.Lines(_french);
        var key = $"{width}x{height}\n{string.Join('\n', lines)}";
        if (key == _shownWords) return;
        _shownWords = key;
        _window.Title = $"Planetary Expeditions - {lines[0]}";
        var mesh = new List<Vertex>();
        foreach (var (row, line) in lines.Index()) RealText.Active!.AddLabel(mesh, line, row);
        _renderer.SetPlaceWords([.. mesh]);
    }

    /// <summary>The list as it is shown, for the tour's picture of it.</summary>
    internal void OpenMenu()
    {
        LetGo();
        if (!Away) Opened?.Invoke();
        _status = _french ? "Essai : aucun de ces lieux n'est encore admis dans la version stable." : "Trial: none of these places is in the stable version yet.";
        _menu.Show(_scene is { } scene ? 1 + SiteCatalog.All.ToList().FindIndex(e => e.Id == scene.Id) : 0);
        ShowMenu();
    }

    internal void CloseMenu()
    {
        _menu.Close();
        GiveUp();
        ShowMenu();
    }

    /// <summary>Jezero first, then the places, then Jezero's map.</summary>
    internal IReadOnlyList<SiteRow> Rows()
    {
        var rows = new List<SiteRow>
        {
            new(_french ? "Jezero, arrivée de Perseverance" : "Jezero, Perseverance's landing", Away ? (_french ? "à pied et en rover, là où vous étiez" : "on foot and by rover, where you were") : Here, true, !Away),
        };
        foreach (var entry in SiteCatalog.All)
        {
            var there = Directory.Exists(Path.Combine(_root, entry.Folder));
            var refused = _refused.GetValueOrDefault(entry.Id);
            var limit = _french ? entry.Limit.Fr : entry.Limit.En;
            rows.Add(new(_french ? entry.Name.Fr : entry.Name.En,
                _scene?.Id == entry.Id ? $"{Here}, {limit}" : refused is not null ? $"{(_french ? "refusé" : "refused")} : {refused}" : there ? limit : _french ? "données absentes" : "no data here", there, _scene?.Id == entry.Id));
        }

        if (OpenMap is not null) rows.Add(new(_french ? "Jezero, carte des 29 repères" : "Jezero, map of the 29 places", _french ? "une carte à lire, pas un droit d'y marcher" : "a map to read, not leave to walk there", true, false));
        return rows;
    }

    private string Here => _french ? "vous êtes ici" : "you are here";

    private void Choose(int row)
    {
        var rows = Rows();
        if (row < 0 || row >= rows.Count || !rows[row].Enabled || _loading is { GivenUp: false } || _next is not null) return;
        _menu.Point(row);
        if (row == 0 || row > SiteCatalog.All.Count)
        {
            CloseMenu();
            Leave();
            if (row > 0) OpenMap?.Invoke();
            return;
        }

        var entry = SiteCatalog.All[row - 1];
        if (_scene?.Id == entry.Id)
        {
            CloseMenu();
            return;
        }

        _refused.Remove(entry.Id);
        _status = _french ? $"Lecture et vérification : {entry.Name.Fr}..." : $"Reading and checking: {entry.Name.En}...";
        Begin(entry);
    }

    private void Click(Vector2 at)
    {
        var row = SiteMenu.RowAt(_renderer.Size, Rows().Count, at);
        if (row >= 0) Choose(row);
        else if (!SiteMenu.Frame(_renderer.Size, Rows().Count).Contains(at)) CloseMenu();
    }

    private SiteScene Read(SiteEntry entry, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var scene = entry.Load(Path.Combine(_root, entry.Folder), stop);
        stop.ThrowIfCancellationRequested();
        if (scene.Id != entry.Id) throw new InvalidDataException($"the place says it is {scene.Id}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SITES {entry.Id}: read and checked in {clock.Elapsed.TotalMilliseconds:F0} ms, {scene.Near.Length / 3} triangles, {(scene.Around?.Length ?? 0) / 3} around, {(scene.Bricks?.Stones.Length ?? 0) / 3} of invented stones; {entry.Limit.En}."));
        return scene;
    }

    private void Arrive(SiteEntry entry, Task<SiteScene> read)
    {
        try
        {
            var next = read.GetAwaiter().GetResult();
            Leave(silent: true);
            Enter(next);
            CloseMenu();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or VkResultError)
        {
            // Unreadable data leave one where one is. A card that is full leaves one at Jezero.
            _refused[entry.Id] = e.Message.ReplaceLineEndings(" ");
            _status = _french ? $"{entry.Name.Fr} : refusé, rien n'a changé." : $"{entry.Name.En}: refused, nothing changed.";
            Console.Error.WriteLine($"SITES {entry.Id} refused: {e.Message}");
            if (_scene is not null) return;
            _window.Title = _title.Length > 0 ? _title : _window.Title;
            Returned?.Invoke();
        }
    }

    /// <summary>Shows a place that was read. If the card refuses any of it, one is at Jezero, as it was left.</summary>
    internal void Enter(SiteScene next)
    {
        if (_title.Length == 0) _title = _window.Title;
        _renderer.EnterPlace(next);
        _scene = next;
        (_shownWords, _nextWords) = ("", 0);
        LetGo();
        if (_live && next is { Bricks: { } bricks, BricksFolder: { } folder })
        {
            _renderer.SiteTuner = new SiteBricksTuner(folder, bricks, _renderer);
            Console.WriteLine($"SITE BRICKS live: {Path.Combine(folder, "site.json")}");
        }

        Console.WriteLine($"SITES at {next.Id}, {_renderer.PlaceBytes / 1e6:F0} MB on the card");
    }

    private void LetGo()
    {
        _held.Clear();
        (_dragged, _look) = (null, default);
    }

    private Vector2? Pixel(double2 cursor)
    {
        var (width, height) = _window.Size;
        return LocationPopover.Pixels(new((float)cursor.X, (float)cursor.Y), width, height, _renderer.Size.Width, _renderer.Size.Height);
    }

    private void ShowMenu()
    {
        if (!_menu.Open)
        {
            if (_shownMenu.Length > 0) _renderer.SetPlaceMenu([]);
            _shownMenu = "";
            return;
        }

        var rows = Rows();
        var key = $"{_renderer.Size}|{_menu.Selected}|{_status}|{string.Join('|', rows)}";
        if (key == _shownMenu) return;
        _shownMenu = key;
        _renderer.SetPlaceMenu(_menu.Build(_renderer.Size, rows, _french ? "ALLER À" : "GO TO", _status,
            _french ? "Flèches et Entrée, chiffres ou souris. F5 ou Échap : fermer." : "Arrows and Enter, digits or mouse. F5 or Escape: close.", RealText.Active!));
    }
}

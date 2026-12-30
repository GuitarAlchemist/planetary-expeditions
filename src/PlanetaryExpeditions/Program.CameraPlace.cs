using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Brutal.GlfwApi;
using Brutal.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    private const string CameraPlaceUsage = "Usage: PlanetaryExpeditions --camera-place PLACE.json --terrain JEZERO.json [--capture-dir NEW_DIR] [--size WIDTHxHEIGHT]";
    private const string CameraPlaceKeys = "KEYS | V: the place | J: Jezero, where you left it | W A S D: move | R, F: up, down | Shift: faster | arrows or drag: look | L: shadows | Home: start again | Escape: close";

    /// <summary>
    /// A separate start: Jezero, a real place seen by a camera in the air, and Jezero again. The ordinary scene has no new key
    /// and draws no other pixel. No robot, rover or aircraft is loaded here, so none can be taken there.
    /// </summary>
    private static int RunCameraPlace(string[] args)
    {
        string? terrain = null, captures = null;
        int2? asked = null;
        var good = args.Length >= 4 && args.Length % 2 == 0;
        for (var i = 2; good && i + 1 < args.Length; i += 2)
        {
            if (args[i] == "--terrain" && terrain is null) terrain = args[i + 1];
            else if (args[i] == "--capture-dir" && captures is null) captures = Path.GetFullPath(args[i + 1]);
            else if (args[i] == "--size" && asked is null && args[i + 1].Split('x') is [var w, var h] && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var wide) && int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var high)
                && wide is >= 540 and <= 7680 && high is >= 200 and <= 4320) asked = new(wide, high);
            else good = false;
        }

        if (!good || terrain is null)
        {
            Console.Error.WriteLine(CameraPlaceUsage);
            return 2;
        }

        if (captures is not null && Path.Exists(captures))
        {
            Console.Error.WriteLine("Cannot start: the capture folder must be new.");
            return 2;
        }

        try
        {
            // The looks made for Jezero (soil, dust, haze at its altitude, rocks, robots) would be inventions 24 km higher.
            foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(n => n.StartsWith("PLANETARY_", StringComparison.OrdinalIgnoreCase)
                && n is not (RealText.EnabledVariable or RealText.LanguageVariable or RealText.FontVariable or "PLANETARY_FINE_SHADOW_MAP" or "PLANETARY_GPU_TIMES")).ToList())
            {
                Environment.SetEnvironmentVariable(name, null);
                Console.WriteLine($"CAMERA PLACE: {name} is not used here.");
            }

            Environment.SetEnvironmentVariable("PLANETARY_SKY_STUDY", "1"); // the sky alone, without haze over the ground
            var tile = TerrainTile.Load(terrain);
            var place = CameraPlace.Load(args[1]);
            var camera = new PlaceCamera(place);
            VertexLayout.Check();
            var shaders = ShaderSources.LoadTerrain(ShaderSources.Folder);
            using var text = RealText.FromEnvironment() ?? (File.Exists(RealText.DefaultFont) ? RealText.Open(RealText.DefaultFont, french: false) : null);
            var jezero = tile.GroundLevelStage();
            var jezeroMesh = jezero.BuildMesh(new LandingMarker(0, 0));
            var (square, around) = (place.BuildSquare(), place.BuildAround());
            Console.WriteLine($"CAMERA PLACE {place.Place.Id}: {square.Vertices.Length / 3} triangles of measured relief, {around.Length / 3} around it, no vertical exaggeration, nothing added, no ground to stand on.");
            if (!Glfw.Init())
            {
                Console.Error.WriteLine("Cannot start: GLFW did not initialize.");
                return 1;
            }

            try
            {
                Glfw.WindowHint(GlfwWindowHint.ClientApi, 0);
                Glfw.WindowHint(GlfwWindowHint.Visible, captures is null ? 1 : 0);
                using var window = Glfw.CreateWindow(new GlfwWindow.CreateInfo { Title = jezero.Title, Size = asked ?? InitialSize });
                window.SetSizeLimits(SmallestSize, new int2(NoLimit, NoLimit));
                using var renderer = new VulkanRenderer(window, shaders);
                var visit = new CameraVisit(window, renderer, jezero, jezeroMesh, camera, place, square, around, text);
                return captures is null ? visit.Live() : visit.Pictures(captures, asked);
            }
            finally
            {
                Glfw.Terminate();
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }
    }

    private sealed class CameraVisit
    {
        private static readonly LightingSettings JezeroSun = new(280, 20);
        private static readonly LightingSettings PlaceSun = new(250, 30); // chosen to show the relief, not measured
        private readonly GlfwWindow _window;
        private readonly VulkanRenderer _renderer;
        private readonly Stage _jezero;
        private readonly StageMesh _jezeroMesh, _square;
        private readonly PlaceCamera _camera;
        private readonly CameraPlace _place;
        private readonly RealText? _text;
        private readonly bool _french = Environment.GetEnvironmentVariable(RealText.LanguageVariable) == "fr";
        private readonly WalkCamera _walker; // Jezero's camera; the visit never touches it
        private readonly VulkanRenderer.GpuMesh? _jezeroAround;
        private readonly HashSet<GlfwKey> _held = [];
        private bool _away, _dragging, _shadows = true;
        private Vector2 _look;
        private double2? _dragged;

        public CameraVisit(GlfwWindow window, VulkanRenderer renderer, Stage jezero, StageMesh jezeroMesh, PlaceCamera camera, CameraPlace place, StageMesh square, Vertex[] around, RealText? text)
        {
            (_window, _renderer, _jezero, _jezeroMesh, _camera, _place, _square, _text) = (window, renderer, jezero, jezeroMesh, camera, place, square, text);
            _walker = new WalkCamera(jezero);
            _jezeroAround = renderer.SwapDistant(null);
            _placeAround = renderer.Upload(around);
            Show(away: false);
            window.OnKey += (_, key, _, action, _) =>
            {
                if (action == GlfwKeyAction.Release) _held.Remove(key);
                if (action == GlfwKeyAction.Press && _held.Add(key)) Press(key);
            };
            window.OnFocus += (_, _) =>
            {
                _held.Clear();
                (_dragging, _dragged) = (false, null);
            };
            window.OnMouseButton += (_, button, action, _) => (_dragging, _dragged) = (button == GlfwMouseButton.Left && action == GlfwButtonAction.Press, null);
            window.OnCursorPos += (_, position) =>
            {
                if (_dragging && _dragged is { } last) _look += new Vector2((float)(position.X - last.X), (float)(last.Y - position.Y)) * 0.003f;
                if (_dragging) _dragged = position;
            };
        }

        private readonly VulkanRenderer.GpuMesh _placeAround;

        public int Live()
        {
            try
            {
                Console.WriteLine(CameraPlaceKeys);
                var clock = Stopwatch.StartNew();
                var (last, said) = (0.0, -1.0);
                while (!_window.ShouldClose)
                {
                    Glfw.PollEvents();
                    if (_window.ShouldClose || !_renderer.Ready()) continue;
                    var now = clock.Elapsed.TotalSeconds;
                    Step((float)Math.Min(now - last, 0.1));
                    last = now;
                    if (now - said > 0.25)
                    {
                        said = now;
                        _window.Title = _away ? $"Planetary Expeditions - {string.Join(" | ", Lines())}" : _jezero.Title;
                    }

                    Draw(null);
                }

                return 0;
            }
            finally
            {
                Release();
            }
        }

        /// <summary>
        /// Jezero, the opening view, all around, up to the ceiling, out against each side of the square, and Jezero again: the
        /// same picture, or it fails.
        /// </summary>
        public int Pictures(string folder, int2? asked)
        {
            try
            {
                if (asked is { } size && _renderer.Size != (size.X, size.Y)) throw new InvalidOperationException($"the window is {_renderer.Size.Width} x {_renderer.Size.Height}, not the size asked for");
                Directory.CreateDirectory(folder);
                using var receipt = new StreamWriter(Path.Combine(folder, "frames.jsonl"));
                var before = (_walker.Eye, _walker.Target);
                Keep("jezero-before");
                Press(GlfwKey.V);
                Keep("arrival");
                for (var i = 1; i < 6; i++)
                {
                    _camera.Turn(MathF.Tau / 6, 0);
                    Keep($"around-{i}");
                }

                _camera.Reset();
                Until(0, 1);
                Face(228, -8);
                Keep("crater-from-the-air");
                foreach (var (name, bearing) in new[] { ("north", 0), ("east", 90), ("south", 180), ("west", 270) })
                {
                    _camera.Reset();
                    Until(0, 1);
                    Face(bearing, -20);
                    Until(1, 0);
                    Keep($"edge-{name}");
                }

                Press(GlfwKey.J);
                Keep("jezero-after");
                var same = File.ReadAllBytes(Path.Combine(folder, "jezero-before.png")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "jezero-after.png")));
                var stood = before == (_walker.Eye, _walker.Target);
                Console.WriteLine($"CAMERA PLACE {_place.Place.Id}: back at Jezero, {(same ? "the same picture, byte for byte" : "ANOTHER PICTURE")}, {(stood ? "where it was left" : "ELSEWHERE")}.");
                return same && stood ? 0 : 1;

                void Face(float bearing, float climb)
                {
                    var (now, up) = (MathF.Atan2(_camera.Direction.X, -_camera.Direction.Z), MathF.Asin(_camera.Direction.Y));
                    _camera.Turn(float.DegreesToRadians(bearing) - now, float.DegreesToRadians(climb) - up);
                }

                void Until(int forward, int up)
                {
                    for (var i = 0; i < 24 * 120; i++)
                    {
                        var from = _camera.Eye;
                        _camera.Move(forward, 0, up, 1 / 24f, fast: true);
                        if (Vector3.Distance(from, _camera.Eye) < 0.01f) break;
                    }
                }

                void Keep(string name)
                {
                    if (!Draw(Path.Combine(folder, $"{name}.png"))) throw new InvalidOperationException($"the picture {name} could not be drawn");
                    var eye = _away ? _camera.Eye : _walker.Eye;
                    receipt.WriteLine(JsonSerializer.Serialize(new { name, place = _away ? _place.Place.Id : "jezero", width = _renderer.Size.Width, height = _renderer.Size.Height, east = eye.X, north = -eye.Z, up = eye.Y, aboveRelief = _away ? _camera.AboveRelief : (float?)null, stopped = _away && _camera.Stopped }));
                }
            }
            finally
            {
                Release();
            }
        }

        // The renderer frees the scenery it draws; the other one is freed here.
        private void Release()
        {
            _renderer.SwapDistant(_placeAround);
            if (_jezeroAround is not null) _renderer.ReleaseUnusedNeighbor(_jezeroAround);
        }

        private void Press(GlfwKey key)
        {
            switch (key)
            {
                case GlfwKey.Escape: _window.ShouldClose = true; break;
                case GlfwKey.V when !_away: Show(away: true); break;
                case GlfwKey.J when _away: Show(away: false); break;
                case GlfwKey.Home when _away: _camera.Reset(); break;
                case GlfwKey.L when _away: _renderer.Shadows = _shadows = !_shadows; break;
            }
        }

        private void Show(bool away)
        {
            _away = away;
            _renderer.Shadows = !away || _shadows;
            _renderer.SetMesh(away ? _square : _jezeroMesh);
            _renderer.SwapDistant(away ? _placeAround : _jezeroAround);
            _renderer.SetCameraPlaceText([]);
        }

        private void Step(float seconds)
        {
            var look = _look + (new Vector2(Axis(GlfwKey.Right, GlfwKey.Left), Axis(GlfwKey.Up, GlfwKey.Down)) * seconds);
            _look = default;
            if (_away)
            {
                _camera.Turn(look.X, look.Y);
                _camera.Move(Axis(GlfwKey.W, GlfwKey.S), Axis(GlfwKey.D, GlfwKey.A), Axis(GlfwKey.R, GlfwKey.F), seconds, _held.Contains(GlfwKey.LeftShift));
            }
            else
            {
                _walker.Look(look.X, look.Y);
                _walker.Walk(Axis(GlfwKey.W, GlfwKey.S), Axis(GlfwKey.D, GlfwKey.A), seconds);
            }

            int Axis(GlfwKey plus, GlfwKey minus) => (_held.Contains(plus) ? 1 : 0) - (_held.Contains(minus) ? 1 : 0);
        }

        private bool Draw(string? path)
        {
            if (!_away) return _renderer.DrawFrame(ViewProjection(_jezero, _walker, _renderer.Size), DistantViewProjection(_jezero, _walker, _renderer.Size), Geometry.SunView(JezeroSun, _jezero.ShadowCenter, _jezero.ShadowRadius), path);
            _renderer.SetCameraPlaceText(Text());
            return _renderer.DrawFrame(_camera.SquareProjection(_renderer.Size), _camera.AroundProjection(_renderer.Size), Geometry.SunView(PlaceSun, _camera.Stage.ShadowCenter, _camera.Stage.ShadowRadius), path);
        }

        private string[] Lines()
        {
            var height = _place.Elevation(_camera.Eye.X, -_camera.Eye.Z, _camera.Eye.Y);
            var above = _camera.AboveRelief;
            var culture = CultureInfo.InvariantCulture;
            return _french
                ?
                [
                    string.Create(culture, $"OLYMPUS MONS, PRÈS DU CRATÈRE PANGBOCHE   {height:F0} m"),
                    string.Create(culture, $"CAMÉRA SEULE, {above:F0} m au-dessus du relief : {(_camera.Stopped ? "limite atteinte" : "on ne marche pas ici")}"),
                    "ILLUSTRATIF : couleurs, ciel, Soleil",
                    "RELIEF RÉEL : HiRISE à 1 m, puis 20 m ; MOLA au loin, décrochement au raccord",
                ]
                :
                [
                    string.Create(culture, $"{_place.Place.Title}   {height:F0} m"),
                    string.Create(culture, $"CAMERA ONLY, {above:F0} m above the relief: {(_camera.Stopped ? "limit reached" : "nobody walks here")}"),
                    "ILLUSTRATIVE: colors, sky, sun",
                    "REAL RELIEF: HiRISE, 1 m then 20 m; MOLA far away, a step where they meet",
                ];
        }

        private Vertex[] Text()
        {
            var mesh = new List<Vertex>();
            if (_text is null)
            {
                Geometry.AddLabel(mesh, "CAMERA ONLY", 0); // the block letters lack some; the window's title says the rest
                return [.. mesh];
            }

            foreach (var (row, line) in Lines().Index())
            {
                var before = mesh.Count;
                _text.AddLabel(mesh, line, row);
                if (mesh.Count <= _renderer.CameraPlaceTextRoom) continue;
                mesh.RemoveRange(before, mesh.Count - before); // a font with richer shapes: the title still says every line
                break;
            }

            return [.. mesh];
        }
    }
}

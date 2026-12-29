using System.Numerics;
using System.Text.Json;
using Brutal.GlfwApi;
using Brutal.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    /// <summary>
    /// A separate start that only takes pictures: Jezero, Candor on foot, and Jezero again, in a hidden window. It has no key,
    /// no mouse and no loop, so nobody can walk there with it. It writes in one new folder and reads files the app knows.
    /// </summary>
    private static int RunCandorCapture(string[] args)
    {
        try
        {
            var plan = CandorCapture.Plan(args, Environment.GetEnvironmentVariables().Keys.Cast<string>(), Environment.GetEnvironmentVariable(CandorCapture.Variable), Environment.CurrentDirectory);
            Environment.SetEnvironmentVariable("PLANETARY_SKY_STUDY", "1"); // draws the sky, which the look below colors
            Stage jezero;
            using (var held = new PinnedFolder(plan.Cache, [CandorCapture.JezeroTile, CandorCapture.JezeroPosts])) jezero = TerrainTile.Load(held.PathOf(CandorCapture.JezeroTile.Name)).GroundLevelStage();
            var walk = new PlaceWalk(MeasuredPlace.Load(plan.Place, MeasuredPlace.Candor));
            VertexLayout.Check();
            var shaders = ShaderSources.LoadTerrain(ShaderSources.Folder) with { Fragment = PlaceAir.Fragment(ShaderSources.Folder, walk.Place.ElevationMeters) };
            using var text = RealText.FromEnvironment() ?? (File.Exists(RealText.DefaultFont) ? RealText.Open(RealText.DefaultFont, french: false) : null);
            var jezeroMesh = jezero.BuildMesh(new LandingMarker(0, 0));
            Console.WriteLine(walk.Said);
            if (!Glfw.Init())
            {
                Console.Error.WriteLine("Cannot start: GLFW did not initialize.");
                return 1;
            }

            try
            {
                Glfw.WindowHint(GlfwWindowHint.ClientApi, 0);
                Glfw.WindowHint(GlfwWindowHint.Visible, 0);
                using var window = Glfw.CreateWindow(new GlfwWindow.CreateInfo { Title = jezero.Title, Size = new int2(CandorCapture.Width, CandorCapture.Height) });
                using var renderer = new VulkanRenderer(window, shaders);
                return new CandorPictures(renderer, jezero, jezeroMesh, walk, text).Take(plan);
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

    private sealed class CandorPictures
    {
        private static readonly LightingSettings JezeroSun = new(280, 20);
        private readonly VulkanRenderer _renderer;
        private readonly Stage _jezero;
        private readonly StageMesh _jezeroMesh;
        private readonly PlaceWalk _walk;
        private readonly RealText? _text;
        private readonly WalkCamera _walker; // Jezero's camera; the visit never touches it
        private bool _away;
        private readonly bool _french = Environment.GetEnvironmentVariable(RealText.LanguageVariable) == "fr";
        private readonly VulkanRenderer.GpuMesh? _jezeroAround;
        private VulkanRenderer.GpuMesh _placeAround;
        private bool _tonedAround = true; // which surroundings are on the graphics card

        public CandorPictures(VulkanRenderer renderer, Stage jezero, StageMesh jezeroMesh, PlaceWalk walk, RealText? text)
        {
            (_renderer, _jezero, _jezeroMesh, _walk, _text) = (renderer, jezero, jezeroMesh, walk, text);
            _walker = new WalkCamera(jezero);
            _jezeroAround = renderer.SwapPlaceAround(null);
            _placeAround = renderer.Upload(walk.Around);
            Show(away: false, toned: true);
        }

        /// <summary>
        /// Jezero, the opening view plain and with the picture's brightness, all around, a walk to the dark dunes and then at the
        /// mountain until something stops it, and Jezero again: the same picture, or it fails.
        /// </summary>
        public int Take(CandorCapture plan)
        {
            try
            {
                if (_renderer.Size != (CandorCapture.Width, CandorCapture.Height)) throw new InvalidOperationException($"the window is {_renderer.Size.Width} x {_renderer.Size.Height}, not {CandorCapture.Width} x {CandorCapture.Height}");
                plan.Create();
                var (folder, taken) = (plan.Output, 0);
                using var receipt = new StreamWriter(new FileStream(Path.Combine(folder, "frames.jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read));
                var before = (_walker.Eye, _walker.Target);
                Keep("jezero-before");
                Show(away: true, toned: false);
                Keep("start-relief-only");
                Show(away: true, toned: true);
                Keep("start");
                for (var i = 1; i < 6; i++)
                {
                    Turn(MathF.Tau / 6);
                    Keep($"around-{i}");
                }

                _walk.Restart();
                var start = new Vector2(_walk.Camera.Eye.X, -_walk.Camera.Eye.Z);
                foreach (var (name, to) in new[] { ("dunes", start + new Vector2(31, 144)), ("mountain", start + new Vector2(400, 170)), ("back", start) })
                {
                    for (var (frame, still) = (0, 0); still < 24 && frame < 24 * 600; frame++)
                    {
                        var from = _walk.Camera.Eye;
                        var way = to - new Vector2(from.X, -from.Z);
                        if (way.Length() < 0.5f) break;
                        var facing = _walk.Camera.Direction;
                        var turn = MathF.IEEERemainder(MathF.Atan2(way.X, way.Y) - MathF.Atan2(facing.X, -facing.Z), MathF.Tau);
                        _walk.Advance(1 / 24f, new(turn, 0), 1, 0, fast: true);
                        still = Vector3.Distance(from, _walk.Camera.Eye) < 0.02f ? still + 1 : 0;
                    }

                    Keep(name);
                    if (name == "dunes")
                    {
                        Turn(MathF.PI / 3);
                        Keep("dunes-and-mountain");
                    }
                }

                Show(away: false, toned: true);
                Keep("jezero-after");
                var same = File.ReadAllBytes(Path.Combine(folder, "jezero-before.png")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "jezero-after.png")));
                var stood = before == (_walker.Eye, _walker.Target);
                Console.WriteLine($"CANDOR CAPTURE: {taken} pictures, {_walk.Walked:F0} m on foot; back at Jezero, {(same ? "the same picture, byte for byte" : "ANOTHER PICTURE")}, {(stood ? "where it was left" : "ELSEWHERE")}.");
                return same && stood && taken == 13 ? 0 : 1;

                void Turn(float right) => _walk.Advance(0, new(right, 0), 0, 0, false);

                void Keep(string name)
                {
                    if (!Draw(Path.Combine(folder, $"{name}.png")) || _renderer.Size != (CandorCapture.Width, CandorCapture.Height)) throw new InvalidOperationException($"the picture {name} could not be drawn");
                    taken++;
                    var eye = _away ? _walk.Camera.Eye : _walker.Eye;
                    receipt.WriteLine(JsonSerializer.Serialize(new { name, place = _away ? _walk.Place.Id : "jezero", width = _renderer.Size.Width, height = _renderer.Size.Height, east = eye.X, north = -eye.Z, eyeUp = eye.Y, ground = _away ? _walk.Measured.Grid.At(eye.X, -eye.Z) : null, walkedM = _walk.Walked, tooSteep = _away && _walk.TooSteep }));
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
            _renderer.SwapPlaceAround(_placeAround);
            _renderer.ReleasePlaceAround(_jezeroAround);
        }

        private void Show(bool away, bool toned)
        {
            _away = away;
            if (_walk.Toned != toned) _walk.ToggleTone();
            if (_tonedAround != _walk.Toned)
            {
                _renderer.SwapPlaceAround(null);
                _renderer.ReleasePlaceAround(_placeAround);
                (_placeAround, _tonedAround) = (_renderer.Upload(_walk.Around), _walk.Toned);
            }

            _renderer.Shadows = true;
            _renderer.SetMesh(away ? _walk.Mesh : _jezeroMesh);
            _renderer.SwapPlaceAround(away ? _placeAround : _jezeroAround);
            _renderer.SetPlaceText([]);
        }

        private bool Draw(string path)
        {
            if (!_away) return _renderer.DrawFrame(ViewProjection(_jezero, _walker, _renderer.Size), DistantViewProjection(_jezero, _walker, _renderer.Size), Geometry.SunView(JezeroSun, _jezero.ShadowCenter, _jezero.ShadowRadius), path);
            _renderer.SetPlaceText(Text());
            var sun = _walk.Place.Sun;
            return _renderer.DrawFrame(ViewProjection(_walk.Stage, _walk.Camera, _renderer.Size), _walk.AroundProjection(_renderer.Size), Geometry.SunView(sun, MeasuredPlace.ShadowCenter(_walk.Camera.Eye, sun, _renderer.PlaceShadowTexels), MeasuredPlace.ShadowRadius), path);
        }

        private string[] Lines() => _french ? _walk.LinesFr : _walk.Lines;

        private Vertex[] Text()
        {
            var mesh = new List<Vertex>();
            if (_text is null)
            {
                Geometry.AddLabel(mesh, "CANDOR", 0); // the block letters have no digits; frames.jsonl says the rest
                return [.. mesh];
            }

            foreach (var (row, line) in Lines().Index())
            {
                var before = mesh.Count;
                _text.AddLabel(mesh, line, row);
                if (mesh.Count <= _renderer.PlaceTextRoom) continue;
                mesh.RemoveRange(before, mesh.Count - before); // a font with richer shapes
                break;
            }

            return [.. mesh];
        }
    }
}

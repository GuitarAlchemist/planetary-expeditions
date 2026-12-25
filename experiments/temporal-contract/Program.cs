// CPU checks of the temporal contract, then what the renderer still lacks. No window, GPU or Streamline.
using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

const int width = 1920, height = 1080;
const float field = 0.8f;
var size = new Vector2(width, height);
var folder = Path.GetDirectoryName(ThisFile())!;
var app = Path.GetFullPath(Path.Combine(folder, "..", "..", "src", "PlanetaryExpeditions"));

var neuralFolder = Path.Combine(folder, "..", "neural-material");
if (args.SequenceEqual(new[] {"--fit-neural-coupon"}))
{
    File.WriteAllText(Path.Combine(neuralFolder, "weights.csv"), NeuralMaterialCoupon.Fit().Serialize());
    return 0;
}
if (args.SequenceEqual(new[] {"--neural-coupon"}))
{
    NeuralMaterialCoupon.Check(neuralFolder, folder, Check);
    return 0;
}
Jitter();
CameraMotion();
PartMotion();
Depths();
History();
Refusals();
Shaders();
NearInputWitness.Run(folder, Check);
Readiness();
return 0;

void Jitter()
{
    var offsets = Enumerable.Range(0, 8).Select(TemporalMath.Offset).ToArray();
    Check(offsets.Distinct().Count() == 8 && offsets.All(o => MathF.Abs(o.X) <= .5f && MathF.Abs(o.Y) <= .5f), "8 different offsets, each within half a pixel");
    var view = View(new(3, 2, 5), new(0.2f, -0.1f, -1));
    var offset = new Vector2(.25f, -.375f);
    foreach (var (matrix, point, name) in new[] { (view.Near, new Vector3(3.4f, 1.5f, 3), "2 m"), (view.Distant, new Vector3(2000, 300, -9000), "9 km") })
    {
        var moved = TemporalMath.Jittered(matrix, offset, width, height);
        Check(Near(Pixel(moved, point) - Pixel(matrix, point), offset, .002f), $"jitter moves a point {name} away by exactly its pixels");
        var (plain, shifted) = (Vector4.Transform(point, matrix), Vector4.Transform(point, moved));
        Check(plain.Z == shifted.Z && plain.W == shifted.W, $"and leaves its depth alone ({name})");
    }
}

void CameraMotion()
{
    var history = new TemporalHistory(8);
    var still = View(new(3, 2, 5), new(0, 0, -1));
    var point = new Vector3(4, 1, -7);
    history.Commit(history.Begin(still));
    var second = history.Begin(still);
    Check(second.Reset == HistoryReset.None && second.Motion(point, point) == Vector2.Zero, "nothing moves: motion is zero while the jitter changes");
    var wrong = Pixel(TemporalMath.Jittered(still.Near, TemporalMath.Offset(0), width, height), point) - Pixel(second.RasterNear, point);
    Check(wrong.Length() > .1f, $"control: jittered matrices would report {wrong.Length():F2} pixels of motion here");
    history.Commit(second);

    // An independent pinhole for a camera that looks along -z, in double precision.
    var eye = new Vector3(3.1f, 2.05f, 4.8f);
    var walked = history.Begin(View(eye, new(0, 0, -1)));
    var expected = Pinhole(point, new(3, 2, 5)) - Pinhole(point, eye);
    var motion = walked.Motion(point, point)!.Value;
    Check(expected.Length() > 5 && Near(motion, expected, .02f), $"a step gives previous minus current, y down: {motion}");
    Check(!Near(-motion, expected, .02f) && !Near(motion with { Y = -motion.Y }, expected, .02f), "control: a flipped sign or a flipped y is not accepted");
    Check(walked.Motion(new(3, 2, 4.9f), new(3, 2, 6)) is null, "a point behind the camera has no motion rather than an invented one");
}

void PartMotion()
{
    var history = new TemporalHistory(8);
    var camera = View(new(0, 1, 6), new(0, 0, -1));
    Vector4 before = new(.2f, 1, -1, .3f), now = new(.35f, 1.1f, -1.05f, .3f + (254 * MathF.PI / 180)); // about a rotor's turn in 1/60 s
    var tip = new Vector3(.6f, .1f, 0);
    history.Commit(history.Begin(camera with { Parts = [before] }));
    var given = new[] { now };
    var frame = history.Begin(camera with { Parts = given });
    given[0] = default;
    Check(frame.View.Parts[0] == now && frame.PreviousParts[0] == before, "both poses of a part are kept, even if the caller reuses its array");
    var (here, there) = (TemporalMath.Place(now, tip), TemporalMath.Place(before, tip));
    var expected = Pinhole(Turned(before, tip), new(0, 1, 6)) - Pinhole(Turned(now, tip), new(0, 1, 6));
    var motion = frame.Motion(here, there)!.Value;
    Check(expected.Length() > 50 && Near(motion, expected, .03f), $"a turning part moves by both its poses: {motion}");
    Check(frame.Motion(here, here) == Vector2.Zero, "control: camera motion alone would call it still");

    static Vector3 Turned(Vector4 pose, Vector3 local) =>
        Vector3.Transform(local, Matrix4x4.CreateRotationY(pose.W)) + new Vector3(pose.X, pose.Y, pose.Z);
}

void Depths()
{
    var view = View(Vector3.Zero, new(0, 0, -1));
    float Raster(Matrix4x4 m, float meters) { var c = Vector4.Transform(new Vector3(0, 0, -meters), m); return c.Z / c.W; }
    float[] distances = [.2f, 2, 50, 900, 5000, 20_000];
    Check(distances.All(d => MathF.Abs(TemporalMath.Depth(d) - Raster(view.Distant, d)) < 2e-7f), "the shared depth is the distant projection's");
    Check(distances.Zip(distances.Skip(1)).All(p => TemporalMath.Depth(p.First) < TemporalMath.Depth(p.Second)), "it grows with distance across both terrains");
    Check(Raster(view.Near, 950) > Raster(view.Distant, 1500), "control: the two passes' own depths put 950 m behind 1500 m");
}

void History()
{
    var history = new TemporalHistory(8);
    var a = View(new(0, 2, 0), new(0, 0, -1));
    var b = View(new(1, 2, 0), new(0, 0, -1));
    var first = history.Begin(a);
    Check(first.Reset == HistoryReset.FirstFrame && first.Previous == a.Near, "the first frame has no history");
    history.Commit(first);
    var dropped = history.Begin(b);
    var again = history.Begin(View(new(2, 2, 0), new(0, 0, -1)));
    Check(again.Previous == a.Near && again.Jitter == dropped.Jitter, "a dropped frame moves neither history nor jitter");
    history.Commit(again);
    Check(Throws<InvalidOperationException>(() => history.Commit(first)), "an old frame cannot be committed");

    history.Begin(b with { Cut = true }); // dropped
    var after = history.Begin(b);
    Check(after.Reset == HistoryReset.Cut && after.Previous == b.Near, "a cut in a dropped frame still resets the next");
    history.Commit(after);
    Check(history.Begin(b).Reset == HistoryReset.None, "and only that one");
    Check(history.Begin(b with { Width = 1280 }).Reset == HistoryReset.Size, "a new size resets");
    Check(history.Begin(b with { Scene = 1 }).Reset == HistoryReset.Scene, "another ground resets");
    Check(history.Begin(b with { Parts = [Vector4.Zero] }).Reset == HistoryReset.Parts, "a part without an earlier pose resets");
}

void Refusals()
{
    var history = new TemporalHistory(8);
    var good = View(new(0, 2, 0), new(0, 0, -1));
    var other = View(new(0, 2, 1), new(0, 0, -1));
    Check(Throws<ArgumentException>(() => history.Begin(good with { Distant = other.Near })), "a distant view from another place is refused");
    Check(Throws<ArgumentException>(() => history.Begin(good with { Near = good.Near with { M11 = float.NaN } })), "a matrix that is not finite is refused");
    Check(Throws<ArgumentException>(() => history.Begin(good with { Height = 0 })), "a frame without height is refused");
}

void Shaders()
{
    var vertex = Path.Combine(folder, "motion.vert");
    var solid = ShaderSources.Compile(vertex, ShaderKind.VertexShader);
    var moving = ShaderSources.Compile(vertex, ShaderKind.VertexShader, s => s.Replace("#version 450", "#version 450\n#define MOVING_PART", StringComparison.Ordinal));
    var fragment = ShaderSources.Compile(Path.Combine(folder, "motion.frag"), ShaderKind.FragmentShader);
    Check(new[] { solid, moving, fragment }.All(s => BitConverter.ToUInt32(s) == 0x07230203) && moving.Length > solid.Length, "the motion shaders compile to SPIR-V, still and moving");
    Check(Throws<InvalidDataException>(() => ShaderSources.Compile(vertex, ShaderKind.VertexShader, s => s.Replace("frame.Previous", "frame.Missing", StringComparison.Ordinal))), "control: a missing previous matrix does not compile");
    const string turn = "vec3(c*p.x + s*p.z, p.y, -s*p.x + c*p.z)";
    Check(File.ReadAllText(vertex).Contains(turn, StringComparison.Ordinal) && Source("shaders", "pilot", "flight-pose.glsl").Contains(turn, StringComparison.Ordinal), "a part turns as it does in the app's flight shader");
}

// Not a pass or a failure: the lines in the app that keep it from feeding an upscaler today.
void Readiness()
{
    var frame = Source("VulkanRenderer.cs");
    (string Missing, bool Blocked)[] items =
    [
        ("depth outlives the pass", Source("Rendering", "SceneMultisampling.cs").Contains("Format = depth,\n            Samples = samples,\n            LoadOp = VkAttachmentLoadOp.Clear,\n            StoreOp = VkAttachmentStoreOp.DontCare", StringComparison.Ordinal)),
        ("one depth range for near and distant terrain", frame.Contains("new TerrainPush(distantViewProjection", StringComparison.Ordinal)),
        ("a scene image apart from the window's", frame.Contains("Multisampled ? sceneColorView : views[i]", StringComparison.Ordinal)),
        ("HUD after the scene pass", frame.IndexOf("DrawTelescopeOverlay(cb)", StringComparison.Ordinal) < frame.IndexOf("Stamp(cb, 2)", StringComparison.Ordinal)),
        ("no labels in the ground's mesh", Source("Terrain", "TerrainTile.cs").Contains("AddLabel(mesh", StringComparison.Ordinal)),
        ("a motion pass", !frame.Contains("motion.vert", StringComparison.Ordinal)),
        ("Streamline's device extensions", frame.Contains("Extensions = [\"VK_KHR_swapchain\"]", StringComparison.Ordinal)),
    ];
    foreach (var (missing, blocked) in items) Console.WriteLine($"{(blocked ? "MISSING " : "CHANGED, review ")}{missing}");
    Console.WriteLine($"READINESS: {items.Count(i => i.Blocked)} of {items.Length} still missing. DLSS/DLAA NOT_AVAILABLE; GPU NOT_MEASURED.");
}

// Program.ViewProjection and DistantViewProjection, which are private to the app.
TemporalView View(Vector3 eye, Vector3 direction)
{
    Matrix4x4 Projection(float far)
    {
        var p = Matrix4x4.CreatePerspectiveFieldOfView(field, width / (float)height, .1f, far);
        p.M22 = -p.M22;
        return Matrix4x4.CreateLookTo(eye, direction, Vector3.UnitY) * p;
    }

    return new(Projection(1000), Projection(25_000), width, height, Scene: 0, Parts: []);
}

Vector2 Pinhole(Vector3 point, Vector3 eye)
{
    var focal = height / 2.0 / Math.Tan(field / 2.0);
    var ahead = (double)eye.Z - point.Z;
    return new((float)((width / 2.0) + (focal * ((double)point.X - eye.X) / ahead)), (float)((height / 2.0) - (focal * ((double)point.Y - eye.Y) / ahead)));
}

Vector2 Pixel(Matrix4x4 m, Vector3 p) => TemporalMath.Pixel(m, p, size)!.Value;
string Source(params string[] path) => File.ReadAllText(Path.Combine([app, .. path])).ReplaceLineEndings("\n");
static bool Near(Vector2 a, Vector2 b, float pixels) => Vector2.Distance(a, b) <= pixels;
static string ThisFile([CallerFilePath] string path = "") => path;

static bool Throws<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}

static void Check(bool passed, string name)
{
    if (!passed) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
}

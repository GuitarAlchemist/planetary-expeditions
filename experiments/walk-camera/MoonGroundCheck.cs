using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions;

/// <summary>
/// The moons' ground and the hop. Without files it uses a made-up patch with a hole; with the measured shapes and the
/// separate CPU projection of them it checks the real places too.
/// </summary>
internal static class MoonGroundCheck
{
    private const float Phobos = 0.005773f;
    private const float Deimos = 0.002503f;

    public static void Run(Action<string, bool, string> check)
    {
        // A 1.6 km rolling patch of 40 m facets on a 10 km body, without the facets from 40 to 80 m north of the middle.
        var shape = Patch((e, n) => (8 * MathF.Sin(e / 90)) + (5 * MathF.Cos(n / 70)), hole: (e, n) => e is >= -40 and < 40 && n is >= 40 and < 80);
        var ground = new MoonGround(shape, 7);
        Shared("made-up patch", ground, check);

        check("no data gives no ground", ground.Height(0, 60) is null && ground.Height(39, 41) is null && ground.Height(0, 39.5f) is { }, "hole refused, its edge kept");
        check("outside or not a number gives no ground",
            new[] { (96.01f, 0f), (0f, -96.01f), (1e9f, 0f), (float.NaN, 0f), (0f, float.PositiveInfinity) }.All(p => ground.Height(p.Item1, p.Item2) is null)
            && ground.Height(96, -96) is { }, "refused beyond 96 m");
        var camera = Walked(ground, 0, 60);
        check("walking stops before the hole", -camera.Eye.Z is > 39.5f and <= 40, $"{-camera.Eye.Z:F3} m north");

        var same = Mesh(new MoonGround(shape, 7));
        check("the same seed gives the same ground", same.SequenceEqual(Mesh(ground)) && !same.SequenceEqual(Mesh(new MoonGround(shape, 8))), $"{same.Count / 3} triangles");

        Hops(check);
    }

    /// <param name="shapes">The folder of measured-moon-shapes.json.</param>
    /// <param name="native">The folder of the CPU projection made apart from this code: near and macro CSV files.</param>
    public static void RunMeasured(string shapes, string native, Action<string, bool, string> check)
    {
        foreach (var (name, body) in new[] { ("phobos", 401), ("deimos", 402) })
        {
            var shape = MoonShape.Load(shapes, body);
            var ground = new MoonGround(shape, (uint)body);
            Shared(name, ground, check);

            var (worst, facets, count) = (0.0, 0, 0);
            foreach (var row in Rows($"{name}-near.csv"))
            {
                worst = Math.Max(worst, Math.Abs(row.Up - (ground.Measured(row.East, row.North) ?? double.NaN)));
                facets += ground.FacetAt(row.East, row.North) == row.Facet ? 1 : 0;
                count++;
            }
            check($"{name}, near ground is the measured shape", worst < 0.001 && count == 121, $"{count} places, at most {worst * 1000:F3} mm apart, {facets} on the same facet");

            // Beyond the square: the drawn triangles themselves, straight down.
            var mesh = Mesh(ground);
            (worst, count) = (0, 0);
            var hidden = 0;
            foreach (var row in Rows($"{name}-macro.csv").Where(r => Math.Max(Math.Abs(r.East), Math.Abs(r.North)) > MoonGround.Half))
            {
                count++;
                if (Drawn(mesh, (float)row.East, (float)row.North) is { } up) worst = Math.Max(worst, Math.Abs(row.Up - up));
                else if (TurnedAway(shape, ground, row.Facet)) hidden++; // left out on purpose
                else worst = double.PositiveInfinity;
            }
            check($"{name}, distant drawn ground is the measured shape", worst < 0.01 && count == 288, $"{count} places to 2 km, at most {worst * 1000:F3} mm apart; {hidden} on facets no eye in the square can see");
        }

        var copy = Directory.CreateTempSubdirectory("planetary-moon-shapes-");
        try
        {
            foreach (var file in Directory.GetFiles(shapes).Where(f => Path.GetExtension(f) is ".json" or ".f32" or ".u32" or ".bin"))
                File.Copy(file, Path.Combine(copy.FullName, Path.GetFileName(file)));
            _ = MoonShape.Load(copy.FullName, 402);
            foreach (var file in copy.GetFiles().Where(f => f.Extension != ".json"))
            {
                var bytes = File.ReadAllBytes(file.FullName);
                bytes[bytes.Length / 2] ^= 1;
                File.WriteAllBytes(file.FullName, bytes);
            }
            check("an altered shape is refused", Refused(copy.FullName), "one bit changed in each file");
            foreach (var file in copy.GetFiles().Where(f => f.Extension != ".json")) file.Delete();
            check("a missing shape is refused", Refused(copy.FullName), "no files");
        }
        finally
        {
            foreach (var file in copy.GetFiles()) file.Delete();
            copy.Delete();
        }

        IEnumerable<(double East, double North, double Up, int Facet)> Rows(string file) =>
            File.ReadLines(Path.Combine(native, file)).Skip(1).Select(line => line.Split(',')).Select(c =>
                (Number(c[0]), Number(c[1]), Number(c[2]), int.Parse(c[3], CultureInfo.InvariantCulture)));
        // No eye above the walkable square, from 60 m below its middle to 60 m above, is in front of the facet.
        static bool TurnedAway(MoonShape shape, MoonGround ground, int facet)
        {
            Vector3 At(int corner) => shape.Corners[shape.Triangles[(facet * 3) + corner]] * (float)(shape.RadiusKm * 1000);
            var normal = Vector3.Cross(At(1) - At(0), At(2) - At(0));
            return new[] { -60, 60 }.All(u => new[] { -96, 96 }.All(e => new[] { -96, 96 }.All(n =>
                Vector3.Dot(normal, new Vector3((float)ground.AnchorRadius + u, e, n) - At(0)) <= 0)));
        }
        static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
        static bool Refused(string folder)
        {
            try { _ = MoonShape.Load(folder, 402); return false; }
            catch (Exception e) when (e is IOException or InvalidDataException) { return true; }
        }
    }

    /// <summary>What must hold on any ground.</summary>
    private static void Shared(string name, MoonGround ground, Action<string, bool, string> check)
    {
        // Every drawn triangle in the walkable square, at several places inside it, against the height to stand on.
        var mesh = Mesh(ground);
        var (worst, triangles) = (0f, 0);
        for (var i = 0; i < mesh.Count; i += 3)
        {
            var (a, b, c) = (mesh[i].Position, mesh[i + 1].Position, mesh[i + 2].Position);
            var middle = (a + b + c) / 3;
            if (MathF.Abs(middle.X) >= MoonGround.Walkable || MathF.Abs(middle.Z) >= MoonGround.Walkable || mesh[i].Normal.Y <= 0) continue;
            triangles++;
            foreach (var p in new[] { middle, Vector3.Lerp(middle, a, .9f), Vector3.Lerp(middle, b, .9f), Vector3.Lerp(middle, c, .9f) })
                worst = MathF.Max(worst, MathF.Abs(p.Y - (ground.Height(p.X, -p.Z) ?? float.PositiveInfinity)));
        }
        var cells = 0;
        for (var e = -MoonGround.Walkable; e < MoonGround.Walkable; e++)
            for (var n = -MoonGround.Walkable; n < MoonGround.Walkable; n++)
                cells += ground.Height(e + .5f, n + .5f) is null ? 0 : 1;
        check($"{name}, stands on what is drawn", worst < 0.001f && triangles == 2 * cells && cells > 30_000, $"{triangles} triangles, 4 places each, at most {worst * 1000:F3} mm apart");

        var most = 0f;
        for (var e = -MoonGround.Walkable; e <= MoonGround.Walkable; e++)
            for (var n = -MoonGround.Walkable; n <= MoonGround.Walkable; n++)
                if (ground.Height(e, n) is { } up) most = MathF.Max(most, MathF.Abs(up - ground.Measured(e, n)!.Value));
        check($"{name}, synthetic bumps stay small", most is > 0.05f and <= MoonGround.LargestBump, $"at most {most:F3} m from the measured facets");

        // On the join, the grid's straight 1 m edges against the facets they meet.
        var step = 0f;
        for (var along = -MoonGround.Half + 0.05; along < MoonGround.Half; along += 0.1)
            foreach (var side in new[] { -MoonGround.Half, MoonGround.Half })
            {
                var (low, part) = (Math.Floor(along), along - Math.Floor(along));
                float? Apart(Func<double, float?> at) => at(low) is { } from && at(low + 1) is { } to && at(along) is { } there
                    ? MathF.Abs(from + ((to - from) * (float)part) - there) : null;
                step = Math.Max(step, Math.Max(Apart(x => ground.Measured(x, side)) ?? 0, Apart(x => ground.Measured(side, x)) ?? 0));
            }
        check($"{name}, no step at the join", step < 0.5f, $"at most {step:F4} m, behind a 1 m skirt on both sides");

        foreach (var (way, turn) in new[] { ("north", 0f), ("east", MathF.PI / 2), ("south", MathF.PI), ("west", -MathF.PI / 2) })
        {
            var camera = Walked(ground, turn, 60);
            var (far, up) = (MathF.Max(MathF.Abs(camera.Eye.X), MathF.Abs(camera.Eye.Z)), ground.Height(camera.Eye.X, -camera.Eye.Z));
            check($"{name}, walking {way} stays on data", far <= MoonGround.Walkable && (far > 95 || name == "made-up patch")
                && up is { } u && MathF.Abs(camera.Eye.Y - u - WalkCamera.EyeHeight) < 1e-4f, $"stopped at {far:F2} m, eye 2 m above the ground");
        }
    }

    private static void Hops(Action<string, bool, string> check)
    {
        foreach (var (place, gravity, expected) in new[] { ("Mars", 3.73f, 0.463), ("Phobos", Phobos, 11.772), ("Deimos", Deimos, 17.878) })
        {
            foreach (var rate in new[] { 30, 60, 240 })
            {
                var camera = new WalkCamera(Flat(gravity));
                var (eye, target) = (camera.Eye, camera.Target);
                var (started, again) = (camera.Hop(), camera.Hop());
                var (highest, frames) = (0f, 0);
                while (!camera.Grounded && frames < 100_000)
                {
                    camera.Fall(1f / rate);
                    camera.Walk(1, 1, 1f / rate, fast: true);
                    highest = MathF.Max(highest, camera.Eye.Y - eye.Y);
                    if (!camera.Grounded && (camera.Eye.X, camera.Eye.Z) != (eye.X, eye.Z)) highest = float.PositiveInfinity; // moved in the air
                    frames++;
                    if (camera.Grounded) break;
                }
                var time = frames / (double)rate;
                // The frame that lands may walk: compare the height only.
                check($"hop on {place} at {rate} frames a second", started && !again && highest is > 0.095f and < 0.10001f
                    && time >= expected - 0.001 && time <= expected + (1.0 / rate) + 0.001 && camera.Eye.Y == eye.Y, $"{highest:F4} m high, down after {time:F3} s (theory {expected:F3} s)");
            }
        }

        var landing = new WalkCamera(Flat(3.73f));
        var before = (landing.Eye, landing.Target);
        landing.Hop();
        landing.Fall(0.2f);
        var up = landing.Eye.Y;
        landing.Reset();
        check("reset ends a hop", up > before.Eye.Y && landing.Grounded && (landing.Eye, landing.Target) == before, $"{landing.Eye}");
        landing.Hop();
        landing.Fall(10);
        check("a stalled frame lands", landing.Grounded && landing.Eye == before.Eye, $"{landing.Eye}");
        landing.SetView(new(0, 50, 0), new(0, 50, -1));
        check("no hop away from the ground", !landing.Hop() && landing.Grounded, "eye 50 m up");
        landing.SetView(new(0, 1.7f, 0), new(0, 1.7f, -1));
        var lower = landing.Hop();
        landing.Fall(10);
        check("an eye a little lower hops and returns to its own height", lower && landing.Eye == new Vector3(0, 1.7f, 0), $"{landing.Eye}");
        landing.SetView(new(0, 0.57f, 0), new(0, 0.57f, -1));
        check("no hop from a close-up", !landing.Hop(), "eye 0.57 m up");
        check("no hop without gravity", !new WalkCamera(Flat(0)).Hop(), "gravity 0");
        check("no hop without ground", !new WalkCamera(Flat(3.73f) with { Ground = null }).Hop(), "fixed view");
        check("no hop where data is missing", !new WalkCamera(Flat(3.73f) with { Ground = (_, _) => null }).Hop(), "no data under the feet");
    }

    private static Stage Flat(float gravity, Func<float, float, float?>? ground = null) => new("check", new(0, WalkCamera.EyeHeight, 0), new(0, WalkCamera.EyeHeight, -1),
        100, Vector3.Zero, 10, _ => new([]), ground ?? ((_, _) => 0), Gravity: gravity);

    internal static WalkCamera Walked(MoonGround ground, float turn, float seconds, float east = 0, float north = 0)
    {
        var eye = Geometry.World(east, north, ground.Height(east, north)!.Value + WalkCamera.EyeHeight);
        var camera = new WalkCamera(Flat(Phobos, ground.Height) with { Eye = eye, Target = eye - Vector3.UnitZ });
        camera.Look(turn, 0);
        for (var i = 0; i < seconds * 60; i++) camera.Walk(1, 0, 1 / 60f);
        return camera;
    }

    internal static List<Vertex> Mesh(MoonGround ground)
    {
        var mesh = new List<Vertex>();
        ground.AddTo(mesh);
        return mesh;
    }

    /// <summary>The highest drawn triangle over a place.</summary>
    private static float? Drawn(List<Vertex> mesh, float east, float north)
    {
        float? best = null;
        for (var i = 0; i < mesh.Count; i += 3)
        {
            var (a, b, c) = (mesh[i].Position, mesh[i + 1].Position, mesh[i + 2].Position);
            double Side(Vector3 p, Vector3 q) => (((double)q.X - p.X) * (-north - p.Z)) - (((double)q.Z - p.Z) * (east - p.X));
            var (x, y, z) = (Side(b, c), Side(c, a), Side(a, b));
            var area = x + y + z;
            if (Math.Abs(area) < 1e-6 || Math.Min(x / area, Math.Min(y / area, z / area)) < -1e-7) continue;
            var up = (float)(((x * a.Y) + (y * b.Y) + (z * c.Y)) / area);
            best = best is { } b0 ? MathF.Max(b0, up) : up;
        }
        return best;
    }

    internal static MoonShape Patch(Func<float, float, float> relief, Func<int, int, bool> hole)
    {
        const int cells = 40, size = 40, side = cells + 1;
        var corners = new Vector3[side * side];
        for (var r = 0; r < side; r++)
            for (var q = 0; q < side; q++)
            {
                var (e, n) = ((q - (cells / 2)) * (float)size, (r - (cells / 2)) * (float)size);
                corners[(r * side) + q] = new Vector3(10_000 + relief(e, n), e, n) / 10_000;
            }
        var triangles = new List<int>();
        for (var r = 0; r < cells; r++)
            for (var q = 0; q < cells; q++)
            {
                if (hole((q - (cells / 2)) * size, (r - (cells / 2)) * size)) continue;
                var at = (r * side) + q;
                triangles.AddRange([at, at + 1, at + side + 1, at, at + side + 1, at + side]);
            }
        return new(10, corners, [.. triangles]);
    }
}

using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

/// <summary>
/// The measured square of sol 709. PLACE alone: that it is what was measured, and that damaged data is refused.
/// PLACE --wheels ASSETS [ROUTES [ahead|turn]] and PLACE --across ASSETS [EVERY]: Perseverance on it. No window or GPU.
/// </summary>
internal static partial class MeasuredGroundCheck
{
    private static int _failed;

    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var tile = TerrainTile.Load(Path.Combine(args[0], "relief.json"));
        using var whole = SitePins.Open(args[0], "jezero-sol-709");
        var ground = MeasuredGround.Load(whole, tile, tile.SamplesSha256);
        if (args is [_, "--wheels", var assets, ..]) Wheels(assets, tile, ground, args.ElementAtOrDefault(3), args.ElementAtOrDefault(4));
        else if (args is [_, "--across", var robots, ..]) Across(robots, tile, ground, args[0], args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 1);
        else
        {
            Same(args[0], tile, ground);
            Damaged(args[0], tile, null);
            var sharp = Path.Combine(args[0], MeasuredGround.DetailFolder);
            if (Directory.Exists(sharp))
            {
                OnlyDrawn(args[0], sharp, tile, ground, whole);
                Damaged(args[0], tile, sharp);
            }

            Console.WriteLine(_failed == 0 ? "ALL GOOD" : $"{_failed} FAILED");
        }

        return _failed;
    }

    private static void Check(string what, bool good, string found)
    {
        if (!good) _failed++;
        Console.WriteLine($"{(good ? "ok    " : "FAILED")} {what}: {found}");
    }

    private static void Same(string place, TerrainTile tile, MeasuredGround ground)
    {
        var e = ground.Edges;
        Check("the edge meets the tile", ground.EdgeGap() < .02f, $"{ground.EdgeGap() * 1000:F2} mm at most");
        var whole = tile.RegionalNativeGroundMesh();
        var (kept, all) = (ground.Cut(whole).Length / 3, whole.Length / 3);
        float Area(Vertex[] t) { var sum = 0d; for (var i = 0; i < t.Length; i += 3) { Vector3 p = t[i].Position, q = t[i + 1].Position - p, r = t[i + 2].Position - p; sum += Math.Abs((q.X * r.Z) - (q.Z * r.X)) / 2; } return (float)sum; }
        var (gone, square) = (Area(whole) - Area(ground.Cut(whole)), (e.East - e.West) * (e.North - e.South));
        Check("the tile's own triangles are gone there, and only there", MathF.Abs(gone - square) < .2f, $"{all - kept} of {all}, {gone:F1} square metres for a square of {square:F1}");

        // The highest drawn triangle over every post of the grid, against the post.
        const float step = .02f;
        var (columns, rows) = ((int)((e.East - e.West) / step), (int)((e.North - e.South) / step));
        var top = new float[columns * rows];
        Array.Fill(top, float.NegativeInfinity);
        var (mesh, _) = ground.Mesh();
        for (var i = 0; i < mesh.Length; i += 3)
        {
            Vector3 p = mesh[i].Position, q = mesh[i + 1].Position - p, r = mesh[i + 2].Position - p;
            var area = (q.X * r.Z) - (q.Z * r.X);
            if (MathF.Abs(area) < 1e-6f) continue; // the skirt
            var (x0, x1) = (MathF.Min(0, MathF.Min(q.X, r.X)) + p.X - e.West, MathF.Max(0, MathF.Max(q.X, r.X)) + p.X - e.West);
            var (z0, z1) = (MathF.Min(0, MathF.Min(q.Z, r.Z)) + p.Z + e.North, MathF.Max(0, MathF.Max(q.Z, r.Z)) + p.Z + e.North);
            for (var row = Math.Max(0, (int)MathF.Ceiling((z0 / step) - .5f)); row < rows && (row + .5f) * step <= z1; row++)
                for (var column = Math.Max(0, (int)MathF.Ceiling((x0 / step) - .5f)); column < columns && (column + .5f) * step <= x1; column++)
                {
                    var (x, z) = (((column + .5f) * step) + e.West - p.X, ((row + .5f) * step) - e.North - p.Z);
                    var (u, v) = (((x * r.Z) - (z * r.X)) / area, ((q.X * z) - (q.Z * x)) / area);
                    if (u < -1e-3f || v < -1e-3f || u + v > 1.001f) continue;
                    ref var held = ref top[(row * columns) + column];
                    held = MathF.Max(held, p.Y + (u * q.Y) + (v * r.Y));
                }
        }

        var (seen, far, holes) = (new List<float>(), 0f, 0);
        for (var i = 0; i < top.Length; i++)
        {
            var (east, north) = (((i % columns) + .5f) * step + e.West, e.North - (((i / columns) + .5f) * step));
            if (float.IsInfinity(top[i])) { holes++; continue; }
            var off = MathF.Abs(top[i] - ground.Height(east, north)!.Value);
            if (ground.State(east, north) == MeasuredGround.Measured) seen.Add(off);
            else far = MathF.Max(far, off);
        }

        seen.Sort();
        var most = seen[(int)(seen.Count * .999)];
        Check("the picture shows the measured ground", holes == 0 && most < .008f && seen[^1] < .02f && far < .02f,
            $"{mesh.Length / 3} triangles, {holes} holes; where it was measured {seen[seen.Count / 2] * 1000:F1} mm off (median), {most * 1000:F1} mm for 999 of 1000, {seen[^1] * 1000:F1} mm at most; {far * 1000:F1} mm at most elsewhere");
        var site = SiteBricks.Load(place, tile.SamplesSha256);
        var on = 0;
        for (var i = 0; i < site.Stones.Length; i += 3)
        {
            var m = (site.Stones[i].Position + site.Stones[i + 1].Position + site.Stones[i + 2].Position) / 3;
            if (ground.State(m.X, -m.Z) == MeasuredGround.Measured && m.Y > ground.Height(m.X, -m.Z)) on++;
        }

        Check("no invented stone stands on measured ground", on == 0, $"{on} triangles of stones");
        Check("outside the square nothing changes", ground.Height(e.East + 5, e.North + 5) == tile.DrawnHeight(e.East + 5, e.North + 5) && ground.State(e.East + 5, e.North + 5) is null, "the tile's own height, and no state");
    }

    /// <summary>The detail is for the picture: with it every height is the same to the bit.</summary>
    private static void OnlyDrawn(string place, string sharp, TerrainTile tile, MeasuredGround ground, PinnedFolder whole)
    {
        using var over = SitePins.Open(sharp, $"jezero-sol-709/{MeasuredGround.DetailFolder}", under: whole);
        var fine = MeasuredGround.Load(over, tile, tile.SamplesSha256);
        var (e, odd, all) = (ground.Edges, 0, 0);
        for (var x = e.West; x <= e.East; x += .013f)
            for (var y = e.South; y <= e.North; y += .013f)
            {
                all++;
                if (BitConverter.SingleToInt32Bits(ground.Height(x, y)!.Value) != BitConverter.SingleToInt32Bits(fine.Height(x, y)!.Value)) odd++;
            }

        Check("the detail changes no height", odd == 0 && fine.Maps.Count == 2 && ground.Maps.Count == 0, $"{odd} of {all} heights differ with it");
        Check("the detail leaves the edge and the rover where they were", fine.EdgeGap() == ground.EdgeGap() && fine.Rover == ground.Rover && fine.Photo == ground.Photo && fine.Sun == ground.Sun, "the same");
    }

    private static void Damaged(string place, TerrainTile tile, string? sharp)
    {
        var folder = Directory.CreateTempSubdirectory("sol-").FullName;
        string[] names = ["ground.json", "ground.f32", "ground-state.u8", "ground-slabs.u8", "ground-tone.u8", "ground-sky.u8", .. sharp is null ? [] : new[] { "ground-fine.rgba8", "ground-seen.rgba8" }];
        string From(string name) => sharp is not null && File.Exists(Path.Combine(sharp, name)) ? Path.Combine(sharp, name) : Path.Combine(place, name);
        void Fault(string what, Action spoil)
        {
            foreach (var name in names) File.Copy(From(name), Path.Combine(folder, name), true);
            spoil();
            string? said = null;
            // Held as if the app knew these very bytes: here it is the ground's own rules that must refuse them.
            try
            {
                using var held = new PinnedFolder(folder, names.Where(n => File.Exists(Path.Combine(folder, n))).Select(n => File.ReadAllBytes(Path.Combine(folder, n)) is var b ? new PinnedFile(n, new PinnedForm(b.Length, Convert.ToHexStringLower(SHA256.HashData(b)))) : throw new IOException()).ToArray());
                MeasuredGround.Load(held, tile, tile.SamplesSha256);
            }
            catch (Exception x) when (x is InvalidDataException or IOException or KeyNotFoundException or InvalidOperationException or FormatException or System.Text.Json.JsonException) { said = x.Message; }
            Check($"refused, {(sharp is null ? "" : "with the detail, ")}{what}", said is not null, said?.Replace(folder, "") ?? "it was read");
        }

        void Bytes(string name, Func<byte[], byte[]> change, bool signed)
        {
            var path = Path.Combine(folder, name);
            var bytes = change(File.ReadAllBytes(path));
            File.WriteAllBytes(path, bytes);
            if (signed) Json(j => j["files"]![name]!["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }

        void Json(Action<JsonObject> change)
        {
            var path = Path.Combine(folder, "ground.json");
            var j = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            change(j);
            File.WriteAllText(path, j.ToJsonString());
        }

        byte[] Raise(byte[] b, float by)
        {
            for (var i = 0; i < b.Length; i += 4) BitConverter.TryWriteBytes(b.AsSpan(i), BitConverter.ToSingle(b, i) + by);
            return b;
        }

        try
        {
            Fault("one byte of the heights changed", () => Bytes("ground.f32", b => { b[1234567] ^= 1; return b; }, false));
            Fault("heights cut short, with a new sum", () => Bytes("ground.f32", b => b[..^4096], true));
            Fault("a height that is not a number, with a new sum", () => Bytes("ground.f32", b => { BitConverter.TryWriteBytes(b.AsSpan(4000), float.NaN); return b; }, true));
            Fault("the whole square raised by 10 cm, with a new sum", () => Bytes("ground.f32", b => Raise(b, .1f), true));
            Fault("an unknown state, with a new sum", () => Bytes("ground-state.u8", b => { b[99] = 9; return b; }, true));
            Fault("an invented post passed off as measured, with a new sum", () => Bytes("ground-state.u8", b => { b[Array.IndexOf(b, MeasuredGround.Sown)] = MeasuredGround.Measured; return b; }, true));
            Fault("the same, and the count put right", () => { Bytes("ground-state.u8", b => { b[Array.IndexOf(b, MeasuredGround.Sown)] = MeasuredGround.Measured; return b; }, true); Json(j => j["measuredCells"] = (int)j["measuredCells"]! + 1); });
            Fault("a file missing", () => File.Delete(Path.Combine(folder, "ground-sky.u8")));
            Fault("ground.json cut in half", () => File.WriteAllText(Path.Combine(folder, "ground.json"), File.ReadAllText(Path.Combine(folder, "ground.json"))[..400]));
            Fault("another schema", () => Json(j => j["schema"] = "planetary-measured-ground/2"));
            Fault("feet", () => Json(j => j["units"] = "foot"));
            Fault("another frame", () => Json(j => j["frame"] = "east-north-up"));
            Fault("another tile", () => Json(j => j["tileSha256"] = new string('0', 64)));
            Fault("a step of one metre", () => Json(j => j["step"] = 1.0));
            if (sharp is not null)
            {
                Fault("one byte of the detail changed", () => Bytes("ground-fine.rgba8", b => { b[1234567] ^= 1; return b; }, false));
                Fault("detail without its smaller sizes, with a new sum", () => Bytes("ground-seen.rgba8", b => b[..(1600 * 1600 * 4)], true));
                Fault("detail moved out of the square", () => Json(j => j["detail"]!["fine"]!["west"] = 0.0));
                Fault("detail with one layer too few", () => Json(j => j["detail"]!["fine"]!["layers"] = 1));
                Fault("a sky five times too red", () => Json(j => j["skyHue"] = new JsonArray(5, 1, 1)));
                Fault("an exposure of ten", () => Json(j => j["exposure"] = 10));
            }

            Fault("a size that is not the files'", () => Json(j => j["size"] = 1599));
            Fault("the square moved by 5 m", () => Json(j => j["firstEast"] = (double)j["firstEast"]! + 5));
            Fault("no rover", () => Json(j => j.Remove("rover")));
            Fault("a colour out of range", () => Json(j => j["slabColor"]![0] = 2));
        }
        finally { Directory.Delete(folder, true); }
    }
}

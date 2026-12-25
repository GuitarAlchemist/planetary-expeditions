using System.Numerics;
using PlanetaryExpeditions;

/// <summary>The Sol 3 ground coupon without a window: a made-up grid always, and the real source folder if given.</summary>
internal static class Sol3CouponCheck
{
    public static void Run(Action<string, bool, string> check, string? folder, string? pointsFolder, string? exportFolder)
    {
        Shapes(check);
        StereoWall(check);

        // 14 x 14 samples: 9 whole blocks. One missing sample inside the last, one made-up height inside the first.
        const int side = 14;
        var points = new Vector3[side * side];
        var inside = Enumerable.Repeat(true, points.Length).ToArray();
        var observed = Enumerable.Repeat(true, points.Length).ToArray();
        for (var i = 0; i < points.Length; i++)
        {
            var (c, r) = (i % side, i / side);
            points[i] = new(c * 0.001f, r * 0.001f, 0.0002f * ((c * 7 + r * 5) % 11));
        }

        inside[(10 * side) + 10] = observed[(10 * side) + 10] = false;
        points[(10 * side) + 10].Z = float.NaN;
        observed[(1 * side) + 1] = false;
        var coupon = new Sol3Coupon(side, side, points, inside, observed);
        Levels(check, "synthetic", coupon, blocks: 8);

        var source = points.Where((_, i) => inside[i]).Select(p => Geometry.World(p.X, p.Y, p.Z)).ToHashSet();
        foreach (var step in new[] { 1, 2, 4 })
        {
            var mesh = coupon.BuildGround(step, CouponPaint.Provenance);
            check($"{step} mm level holds source heights only", mesh.All(v => source.Contains(v.Position)), $"{mesh.Length} corners");
            check($"{step} mm level leaves the block with a hole open", !mesh.Chunk(3).Any(t => t.All(v => v.Position.X >= 0.0079f && -v.Position.Z >= 0.0079f)), "no triangle");
            // Clockwise from above, as TerrainTile winds its triangles.
            check($"{step} mm level faces up", mesh.Chunk(3).All(t => Vector3.Cross(t[1].Position - t[0].Position, t[2].Position - t[0].Position).Y < 0 && t.All(v => v.Normal.Y > 0)), "every triangle");
            // A made-up height that a coarse level skips must still mark the cell above it.
            var guessed = mesh.Count(v => v.Color.X > 0.5f) / 6;
            check($"{step} mm level shows the made-up height", guessed == (step == 1 ? 4 : 1), $"{guessed} cells");
        }

        Refused("a level of 3 mm", () => coupon.BuildGround(3, CouponPaint.Plain));
        Refused("an unknown view", () => coupon.Stage(1, "walk", CouponPaint.Plain));
        Refused("observed outside the coupon", () => new Sol3Coupon(side, side, points, new bool[points.Length], observed));
        Refused("a missing height marked present", () => new Sol3Coupon(side, side, points, Enumerable.Repeat(true, points.Length).ToArray(), observed));
        Refused("arrays of different sizes", () => new Sol3Coupon(side, side - 1, points, inside, observed));
        check("the coupon has no ground to walk on", coupon.Stage(1, "rover", CouponPaint.Plain) is { Ground: null, Gravity: 0 }, "fixed view");

        check("hidden capture is allowed", Sol3Coupon.Conflict(true, true, false, ["PATH", "PLANETARY_GPU_TIMES"]) is null, "timing only");
        check("a visible window is refused", Sol3Coupon.Conflict(false, true, false, []) is not null, "--hidden");
        check("a run without captures is refused", Sol3Coupon.Conflict(true, false, false, []) is not null, "--capture-dir");
        check("other terrain is refused", Sol3Coupon.Conflict(true, true, true, []) is not null, "--terrain");
        check("a visible walk is allowed", Sol3Coupon.Conflict(false, false, false, [], walk: true) is null, "--coupon-walk");
        check("a walk on other terrain is refused", Sol3Coupon.Conflict(false, false, true, [], walk: true) is not null, "--terrain");
        check("a walk with robots is refused", Sol3Coupon.Conflict(false, false, false, ["PLANETARY_ROBOT_ASSETS"], walk: true) is not null, "variable");
        check("robots are refused", Sol3Coupon.Conflict(true, true, false, ["PLANETARY_ROBOT_ASSETS"]) is not null, "variable");

        var scratch = Path.Combine(Path.GetTempPath(), "planetary-coupon-" + Guid.NewGuid());
        Directory.CreateDirectory(scratch);
        try
        {
            Refused("an empty folder", () => Sol3Coupon.Load(scratch));
            File.WriteAllText(Path.Combine(scratch, "receipt.json"), "{}");
            Refused("a receipt that is not the pinned one", () => Sol3Coupon.Load(scratch));
            if (folder is null)
            {
                Console.WriteLine("NOT_MEASURED: the real Sol 3 coupon needs its local folder.");
                return;
            }

            var real = Sol3Coupon.Load(folder);
            check("real coupon counts", (real.ObservedCount, real.InferredCount) == (585321, 65140), $"{real.ObservedCount} observed, {real.InferredCount} inferred");
            Levels(check, "real", real, blocks: null);
            PaintOnly(check, "real", real);
            if (pointsFolder is not null)
            {
                RealStereo(check, Sol3Coupon.Load(folder, pointsFolder), exportFolder);
                Refused("a folder without the stereo points", () => Sol3Coupon.Load(folder, scratch));
            }

            File.Copy(Path.Combine(folder, "receipt.json"), Path.Combine(scratch, "receipt.json"), overwrite: true);
            var tile = File.ReadAllBytes(Path.Combine(folder, "terrain-tile.npz"));
            tile[tile.Length / 2] ^= 1;
            File.WriteAllBytes(Path.Combine(scratch, "terrain-tile.npz"), tile);
            Refused("a tile with one changed bit", () => Sol3Coupon.Load(scratch));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true); // the folder made above, by its new name
        }

        void Refused(string what, Func<object> attempt)
        {
            try
            {
                attempt();
                check($"{what} is refused", false, "accepted");
            }
            catch (Exception e) when (e is InvalidDataException or IOException)
            {
                check($"{what} is refused", true, e.Message);
            }
        }
    }

    /// <summary>A made-up slope with one stone, one dip, one swell, one gap in the evidence and one stone nobody saw.</summary>
    private static void Shapes(Action<string, bool, string> check)
    {
        const int side = 320; // mm
        var points = new Vector3[side * side];
        var inside = Enumerable.Repeat(true, points.Length).ToArray();
        var observed = Enumerable.Repeat(true, points.Length).ToArray();
        static float Dome(int c, int r, int atC, int atR, float up) => up * MathF.Max(0, 1 - ((((c - atC) * (c - atC)) + ((r - atR) * (r - atR))) / 625f)); // 25 mm radius
        for (var i = 0; i < points.Length; i++)
        {
            var (c, r) = (i % side, i / side);
            // The ground itself rises 10 degrees: 56 mm across the piece, far more than any stone.
            points[i] = new(c * 0.001f, r * 0.001f, (0.1763f * c * 0.001f) + Dome(c, r, 80, 80, 0.020f) + Dome(c, r, 240, 80, -0.020f) + Dome(c, r, 80, 240, 0.020f)
                + (0.012f * MathF.Exp(-(((c - 240) * (c - 240)) + ((r - 230) * (r - 230))) / 2000f))); // gentle, but as high as a stone
            observed[i] = !(Math.Abs(c - 80) < 30 && Math.Abs(r - 240) < 30);
        }

        int At(int c, int r) => (r * side) + c;
        var mask = Sol3ShapeMask.From(side, side, points, inside, observed);
        check("a stone on a slope is raised", mask.At(At(80, 80)) == CouponShape.Raised, $"{mask.At(At(80, 80))}");
        check("the slope beside it is level", new[] { (160, 160), (300, 130), (20, 160) }.All(p => mask.At(At(p.Item1, p.Item2)) == CouponShape.Level), "low, middle and high side");
        check("a dip is not raised", mask.At(At(240, 80)) != CouponShape.Raised, $"{mask.At(At(240, 80))}");
        check("a gentle swell is not raised", mask.At(At(240, 230)) == CouponShape.Unknown, $"{mask.At(At(240, 230))}");
        check("a stone nobody observed is not raised", mask.At(At(80, 240)) == CouponShape.Unknown, $"{mask.At(At(80, 240))}");

        var small = Sol3ShapeMask.From(60, 60, [.. Enumerable.Range(0, 3600).Select(i => new Vector3(i % 60, i / 60, 0) * 0.001f)], new bool[3600], new bool[3600]);
        check("nothing observed leaves everything unknown", small.Count(CouponShape.Unknown) == 3600, "3600");
        PaintOnly(check, "synthetic", new Sol3Coupon(side, side, points, inside, observed));
    }

    /// <summary>A 30 mm wall that faces the camera, with ground before and behind it, as a picture would sample them.</summary>
    private static void StereoWall(Action<string, bool, string> check)
    {
        const int side = 64;
        var eye = new Vector3(0.032f, -1, 1);
        // Row by row from the top of the picture: ground behind, then the wall from top to foot, then ground in front.
        static Vector3 Place(int u, int v) => new(u * 0.001f, v < 60 ? 0.119f - (v * 0.001f) : v < 90 ? 0.030f : 0.119f - (v * 0.001f), v < 60 ? 0 : v < 90 ? 0.030f - ((v - 60) * 0.001f) : 0);
        var places = Enumerable.Range(0, side * 120).Select(i => Place(i % side, i / side)).ToArray();
        var valid = Enumerable.Repeat(true, places.Length).ToArray();
        void Hole(int u0, int v0, int size)
        {
            for (var i = 0; i < size * size; i++)
            {
                valid[((v0 + (i / size)) * side) + u0 + (i % size)] = false;
            }
        }

        Hole(20, 70, 5); // on the wall
        Hole(4, 4, 50); // too wide to close
        Hole(0, 100, 5); // open at the picture's edge
        Hole(56, 57, 5); // across the wall's top, with far ground behind it
        for (var i = 0; i < places.Length; i++)
        {
            places[i] = valid[i] ? places[i] : default;
        }

        // The grid of the same scene keeps only the top of the wall in its row.
        var points = Enumerable.Range(0, side * 120).Select(i => new Vector3(i % side * 0.001f, i / side * 0.001f, i / side == 30 ? 0.030f : 0)).ToArray();
        var all = Enumerable.Repeat(true, points.Length).ToArray();
        var coupon = new Sol3Coupon(side, 120, points, all, all);
        Refused(check, "a stereo surface without points", () => coupon.BuildStereoGround(CouponPaint.Plain, out _));
        coupon.SetStereo(new StereoPoints(side, 120, places, valid), eye);

        var mesh = coupon.BuildStereoGround(CouponPaint.Provenance, out var count);
        var seen = mesh.Chunk(3).Where(t => t[0].Color.X < 0.5f).ToArray();
        var source = places.Where((_, i) => valid[i]).Select(p => Geometry.World(p.X, p.Y, p.Z)).ToHashSet();
        check("seen triangles use the camera's own points", seen.Length == count.Seen && seen.All(t => t.All(v => source.Contains(v.Position))), $"{seen.Length}");
        var wall = seen.Where(t => t.All(v => v.Position.Z == -0.030f)).ToArray();
        check("the wall is made of short triangles", wall.Length > 2500 && wall.All(t => Sol3Coupon.Longest(t[0].Position, t[1].Position, t[2].Position) < 0.0015f), $"{wall.Length}");
        check("its middle faces the camera", wall.SelectMany(t => t).Where(v => v.Position.Y is > 0.005f and < 0.025f).All(v => v.Normal.Z > 0.99f), "level normals");
        check("the jump from the wall's top to the ground behind is not called seen", seen.All(t => Sol3Coupon.Longest(t[0].Position, t[1].Position, t[2].Position) < 0.005f), "no long triangle");
        var usable = coupon.Stereo.WithSmallHolesClosed().Usable;
        check("only the small inner hole is closed", usable.Count(u => u) - valid.Count(v => v) == 25 && usable[(72 * side) + 22], "25 points");
        check("the closed hole is not called seen", mesh.Chunk(3).Any(t => t[0].Color.X > 0.5f && t.All(v => MathF.Abs(v.Position.Z + 0.030f) < 0.0001f && v.Position.X is > 0.019f and < 0.026f)), "amber");
        check("the wide hole and the wall's hidden back stay open", count.OpenCells >= (48 * 48) + (60 * 27), $"{count.OpenCells} cells");
        // Behind the wall, from its top down to where the camera sees ground again, nothing may be drawn.
        check("no back is made up behind the wall", mesh.All(v => -v.Position.Z is <= 0.0301f or >= 0.0599f), "nothing between");
        foreach (var paint in new[] { CouponPaint.Plain, CouponPaint.Mask, CouponPaint.Material })
        {
            check($"stereo {paint} changes colour only", coupon.BuildStereoGround(paint, out _).Zip(mesh).All(p => p.First.Position == p.Second.Position && p.First.Normal == p.Second.Normal), $"{mesh.Length} corners");
        }

        Walk(check, "synthetic", coupon);
        Refused(check, "a stereo surface at 2 mm", () => coupon.Stage(2, "close", CouponPaint.Plain).BuildMesh(null!));
    }

    /// <summary>10,000 random steps: the walker stays on the patch, at its eye height, and never near a stone's top.</summary>
    private static void Walk(Action<string, bool, string> check, string name, Sol3Coupon coupon)
    {
        var stage = coupon.WalkStage(CouponPaint.Plain);
        var camera = new WalkCamera(stage);
        var random = new Random(3);
        var (first, count) = (coupon.Sample(0).Place, coupon.Columns * coupon.Rows);
        var last = coupon.Sample(count - 1).Place;
        var (on, highest, longest, reached) = (true, float.MinValue, 0f, 0f);
        for (var i = 0; i < 10_000; i++)
        {
            var before = camera.Eye;
            camera.Look(((float)random.NextDouble() - 0.5f) * 0.6f, 0);
            camera.Walk(random.Next(-1, 2), random.Next(-1, 2), 0.05f, fast: i % 3 == 0);
            var (x, y) = (camera.Eye.X, -camera.Eye.Z);
            var ground = coupon.Footing(x, y);
            on &= ground is { } g && MathF.Abs(camera.Eye.Y - g - Sol3Coupon.WalkEye) < 1e-4f && x >= first.X - 0.001f && x <= last.X + 0.001f && y >= first.Y - 0.001f && y <= last.Y + 0.001f;
            longest = MathF.Max(longest, Vector2.Distance(new(before.X, before.Z), new(camera.Eye.X, camera.Eye.Z)));
            reached = MathF.Max(reached, Vector3.Distance(camera.Eye, stage.Eye));
        }

        // Stone tops against the footing under the eye, wherever one can stand.
        for (var i = 0; i < count; i += 7)
        {
            if (coupon.Sample(i).Place is var place && float.IsFinite(place.Z) && coupon.Footing(place.X, place.Y) is { } g)
            {
                highest = MathF.Max(highest, place.Z - g);
            }
        }

        check($"{name} walk stays on the patch", on && longest <= 0.0501f, $"longest step {longest * 1000:F0} mm, went {reached * 1000:F0} mm away");
        check($"{name} walk keeps stones out of the near plane", highest < Sol3Coupon.WalkEye - 0.1f, $"highest stone {highest * 1000:F0} mm above the footing under it");
        // The scene is the surface as it is, one plate below it, and labels the block letters can spell.
        var surface = coupon.BuildStereoGround(CouponPaint.Plain, out _);
        var scene = stage.BuildMesh(null!).Vertices;
        check($"{name} walk adds only a plate and labels", surface.AsSpan().SequenceEqual(scene.AsSpan(0, surface.Length)) && scene.Skip(surface.Length).Take(6).All(v => v.Position.Y < surface.Min(s => s.Position.Y)) && scene.Skip(surface.Length + 6).All(v => v.Normal == Vector3.Zero), $"{scene.Length - surface.Length} extra corners");
        check($"{name} walk has no footing outside", coupon.Footing(first.X - 0.01f, first.Y) is null && coupon.Footing(last.X, last.Y + 0.01f) is null, "null");
        camera.Reset();
        check($"{name} walk returns to its start", camera.Eye == stage.Eye && camera.Target == stage.Target, $"{camera.Eye}");
    }

    private static void RealStereo(Action<string, bool, string> check, Sol3Coupon coupon, string? exportFolder)
    {
        // Put the points back into 1 mm places and keep the highest: that must give the grid's observed heights.
        var points = coupon.Stereo;
        var origin = coupon.Sample(0).Place;
        var highest = new Dictionary<int, float>();
        var lost = new List<float>();
        int Cell(Vector3 p) => ((int)MathF.Round((p.Y - origin.Y) * 1000) * coupon.Columns) + (int)MathF.Round((p.X - origin.X) * 1000);
        for (var i = 0; i < points.Places.Length; i++)
        {
            if (points.Valid[i])
            {
                highest[Cell(points.Places[i])] = MathF.Max(highest.GetValueOrDefault(Cell(points.Places[i]), float.MinValue), points.Places[i].Z);
            }
        }

        var same = highest.Count(h => h.Key >= 0 && h.Key < coupon.Columns * coupon.Rows && coupon.Sample(h.Key) is { Observed: true } s && MathF.Abs(s.Place.Z - h.Value) < 1e-5f);
        check("the points give back the grid's observed heights", points.Valid.Count(v => v) == 1512780 && same > 0.999 * coupon.ObservedCount, $"{same} of {coupon.ObservedCount} within 0.01 mm");

        for (var i = 0; i < points.Places.Length; i++)
        {
            if (points.Valid[i] && Cell(points.Places[i]) is >= 0 and var cell && cell < coupon.Columns * coupon.Rows && coupon.Mask.At(cell) == CouponShape.Raised)
            {
                lost.Add((highest[cell] - points.Places[i].Z) * 1000);
            }
        }

        lost.Sort();
        Console.WriteLine($"FLANK points on raised places {lost.Count}; below the height the grid keeps, mm: p50 {lost[lost.Count / 2]:F2} p95 {lost[lost.Count * 95 / 100]:F2} max {lost[^1]:F1}");
        var stereo = coupon.BuildStereoGround(CouponPaint.Mask, out var count);
        foreach (var (name, mesh) in new[] { ("grid", coupon.BuildGround(1, CouponPaint.Mask)), ("stereo", stereo) })
        {
            // Blue corners are raised and seen in both meshes.
            var stone = mesh.Chunk(3).Where(t => t.All(v => v.Color.Z > 0.7f)).Select(t => (Edge: Sol3Coupon.Longest(t[0].Position, t[1].Position, t[2].Position) * 1000, Area: Vector3.Cross(t[1].Position - t[0].Position, t[2].Position - t[0].Position).Length() / 2)).OrderBy(t => t.Edge).ToArray();
            Console.WriteLine($"FLANK {name}: {stone.Length} raised triangles, longest edge mm p50 {stone[stone.Length / 2].Edge:F2} p95 {stone[stone.Length * 95 / 100].Edge:F2} max {stone[^1].Edge:F1}; surface in triangles longer than 5 mm {stone.Where(t => t.Edge > 5).Sum(t => t.Area) / stone.Sum(t => t.Area):P1}");
        }

        if (exportFolder is not null)
        {
            Directory.CreateDirectory(exportFolder);
            coupon.WriteMask(Path.Combine(exportFolder, "mask.bin"));
            WriteMesh(Path.Combine(exportFolder, "grid.bin"), coupon.BuildGround(1, CouponPaint.Provenance));
            WriteMesh(Path.Combine(exportFolder, "stereo.bin"), coupon.BuildStereoGround(CouponPaint.Provenance, out _));
        }

        Walk(check, "real", coupon);
        check("real stereo: every seen triangle is short or squarely seen", count.Seen > 2_900_000, $"{count}");
        check("real stereo: Material changes colour only", coupon.BuildStereoGround(CouponPaint.Material, out _).Zip(stereo).All(p => p.First.Position == p.Second.Position && p.First.Normal == p.Second.Normal), $"{stereo.Length} corners");
    }

    // Per triangle: three corners in the coupon's axes, then 1 if it was seen and 0 if it was made up.
    private static void WriteMesh(string path, Vertex[] mesh)
    {
        using var file = new BinaryWriter(new BufferedStream(new FileStream(path, FileMode.CreateNew), 1 << 20));
        foreach (var triangle in mesh.Chunk(3))
        {
            foreach (var corner in triangle)
            {
                file.Write(corner.Position.X);
                file.Write(-corner.Position.Z);
                file.Write(corner.Position.Y);
            }

            file.Write(triangle.All(v => v.Color.X < 0.5f));
        }
    }

    private static void Refused(Action<string, bool, string> check, string what, Func<object> attempt)
    {
        try
        {
            attempt();
            check($"{what} is refused", false, "accepted");
        }
        catch (InvalidDataException e)
        {
            check($"{what} is refused", true, e.Message);
        }
    }

    private static void PaintOnly(Action<string, bool, string> check, string name, Sol3Coupon coupon)
    {
        foreach (var step in new[] { 1, 2 })
        {
            var plain = coupon.BuildGround(step, CouponPaint.Plain);
            foreach (var paint in new[] { CouponPaint.Provenance, CouponPaint.Mask, CouponPaint.Material })
            {
                var other = coupon.BuildGround(step, paint);
                check($"{name}: {paint} at {step} mm changes colour only", other.Length == plain.Length && other.Zip(plain).All(p => p.First.Position == p.Second.Position && p.First.Normal == p.Second.Normal), $"{plain.Length} corners");
            }
        }

        // The same place has the same colour at both levels.
        var fine = coupon.BuildGround(1, CouponPaint.Material).DistinctBy(v => v.Position).ToDictionary(v => v.Position, v => v.Color);
        check($"{name}: 1 and 2 mm share their colours", coupon.BuildGround(2, CouponPaint.Material).All(v => fine[v.Position] == v.Color), $"{fine.Count} places");
    }

    private static void Levels(Action<string, bool, string> check, string name, Sol3Coupon coupon, int? blocks)
    {
        var levels = new[] { 1, 2, 4 }.Select(step => coupon.BuildGround(step, CouponPaint.Plain)).ToArray();
        var counts = levels.Select(m => m.Length / 3).ToArray();
        check($"{name}: each level has a quarter of the triangles", counts[0] == 4 * counts[1] && counts[1] == 4 * counts[2] && (blocks is null || counts[2] == 2 * blocks), string.Join(", ", counts));
        // Plan area, in units of the grid so that rounding in the source does not matter.
        var areas = levels.Select(m => -m.Chunk(3).Sum(t => (double)Vector3.Cross(t[1].Position - t[0].Position, t[2].Position - t[0].Position).Y / 2)).ToArray();
        check($"{name}: every level covers the same ground", areas.All(a => a > 0 && Math.Abs(a / areas[0] - 1) < 1e-4), string.Join(", ", areas.Select(a => $"{a:F6} m2")));
    }
}

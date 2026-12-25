using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;

/// <summary>
/// The measured sector in the ordinary terrain: contact against the drawn triangles, moves tested along their whole
/// length, and the walk in, up to a gap, and back. With the local data it runs on the real sector and tile too.
/// </summary>
internal static class SectorCheck
{
    private delegate float Interpolation(float h00, float h10, float h01, float h11, float x, float z);

    public static void Run(Action<string, bool, string> check, string? folder, string? points, string? tilePath, string? receipt)
    {
        Saddle(check);
        Synthetic(check);
        ThinHole(check);
        CrossingStones(check);
        if (folder is null || points is null || tilePath is null)
        {
            Console.WriteLine("NOT_MEASURED: the real sector needs its local folders and tile.");
            return;
        }

        var tile = TerrainTile.Load(tilePath);
        var ordinary = tile.GroundLevelStage();
        var (stage, sector) = Sol3Coupon.Load(folder, points).PlaceIn(ordinary, tile.GroundVertices, tile.DrawnHeight, CouponPaint.Provenance);
        check("real sector is lifted, not sunk or thrown up", sector.Lift is > -1 and < 1, $"lift {sector.Lift:F3} m");
        AgainstTriangles(check, "real sector", sector, 4000);
        OverWholeArea(check, sector, tile.DrawnHeight);
        var walk = Walk(check, "real", stage, sector);
        // Where the scene with robots starts. A frame of this walk ends on the sector's very edge.
        Walk(check, "real from the robots", stage with { Eye = new(0.95000005f, 1.8719938f, 11.799999f), Target = new(0, 1.5f, 5) }, sector);
        if (receipt is not null)
        {
            File.WriteAllText(receipt, JsonSerializer.Serialize(new
            {
                schema = "planetary-sector-contact/1",
                place = "ILLUSTRATIVE: 4 m ahead of the start, turned to face it, lifted straight up; not a georeference",
                east = sector.Middle.X, north = sector.Middle.Y, lift_m = sector.Lift,
                contact_tests = new { measured = walk.Counts.Measured, closed_gap_made_up = walk.Counts.MadeUp, fallback_hirise = walk.Counts.Fallback, edges_crossed = walk.Counts.Edges },
                rejected_moves = new { unknown = walk.Counts.RefusedUnknown, stone = walk.Counts.RefusedStone, steep = walk.Counts.RefusedSteep, no_ground = walk.Counts.RefusedNoGround },
                nearest_surface_to_eye_m = walk.Nearest, near_plane_corner_m = walk.Corner, eye_off_its_height_in_sector_m = walk.Off,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>Four corners agree for any interpolation. Only the places between them tell which triangles are drawn.</summary>
    private static void Saddle(Action<string, bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("planetary-saddle-").FullName;
        try
        {
            // Rows run south, as z does.
            float[] heights = [0, .12f, .12f, 0];
            var bytes = MemoryMarshal.AsBytes(heights.AsSpan()).ToArray();
            var path = Path.Combine(folder, "saddle.json");
            File.WriteAllBytes(Path.ChangeExtension(path, ".f32"), bytes);
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                columns = 2, rows = 2, noData = -9999f, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                anchor = new { latitudeDeg = 0.0, longitudeDegEast = 0.0, elevationMeters = 0f },
                localFrame = new { firstPixelEast = 0.0, firstPixelNorth = 0.0, eastPerColumn = 1.0, northPerRow = -1.0 },
            }));
            var tile = TerrainTile.Load(path);
            var drawn = tile.BuildDistantMesh(1); // the same two triangles the ground is drawn with
            var worst = 0f;
            Interpolation bilinear = (a, b, c, d, x, z) => float.Lerp(float.Lerp(a, b, x), float.Lerp(c, d, x), z);
            Interpolation other = (a, b, c, d, x, z) => x + z <= 1 ? a + ((b - a) * x) + ((c - a) * z) : d + ((c - d) * (1 - x)) + ((b - d) * (1 - z));
            var (missedBilinear, missedOther) = (0, 0);
            for (var i = 0; i <= 20; i++)
            {
                for (var k = 0; k <= 20; k++)
                {
                    var (x, z) = (Math.Clamp(i / 20f, 0.001f, 0.999f), Math.Clamp(k / 20f, 0.001f, 0.999f));
                    var expected = .12f * MathF.Abs(x - z);
                    worst = MathF.Max(worst, MathF.Max(MathF.Abs(tile.DrawnHeight(x, -z)!.Value - expected), MathF.Abs(Under(drawn, x, -z)!.Value - expected)));
                    missedBilinear += MathF.Abs(bilinear(0, .12f, .12f, 0, x, z) - expected) < 0.001f ? 1 : 0;
                    missedOther += MathF.Abs(other(0, .12f, .12f, 0, x, z) - expected) < 0.001f ? 1 : 0;
                }
            }

            check("saddle: contact and drawn triangles are .12|x-z|", worst < 1e-5f, $"worst {worst * 1000:F4} mm over 441 places");
            check("saddle: the middle and (.75,.25)", MathF.Abs(tile.DrawnHeight(.5f, -.5f)!.Value) < 1e-6f && MathF.Abs(tile.DrawnHeight(.75f, -.25f)!.Value - .06f) < 1e-6f, "0 and .06");
            check("saddle: the bilinear mutant is caught", MathF.Abs(bilinear(0, .12f, .12f, 0, .5f, .5f) - .06f) < 1e-6f && MathF.Abs(bilinear(0, .12f, .12f, 0, .75f, .25f) - .075f) < 1e-6f && missedBilinear < 441 / 4, $"wrong at {441 - missedBilinear} of 441 places");
            check("saddle: the other-diagonal mutant is caught", MathF.Abs(other(0, .12f, .12f, 0, .5f, .5f) - .12f) < 1e-6f && MathF.Abs(other(0, .12f, .12f, 0, .75f, .25f) - .12f) < 1e-6f && missedOther < 441 / 4, $"wrong at {441 - missedOther} of 441 places");
            // Along the drawn fold every place is at 0, though the mutants climb.
            check("saddle: walking the fold stays level", Enumerable.Range(1, 99).All(i => MathF.Abs(tile.DrawnHeight(i / 100f, -i / 100f)!.Value) < 1e-5f), "99 places");
        }
        finally
        {
            Directory.Delete(folder, recursive: true); // the folder made above, by its new name
        }
    }

    /// <summary>A 0.4 m sector with a stone, a hole and one made-up patch, on sloping coarse ground.</summary>
    private static void Synthetic(Action<string, bool, string> check)
    {
        const int side = 400;
        static bool Hole(int c, int r) => c is >= 180 and < 220 && r is >= 200 and < 240;
        static bool Stone(int c, int r) => c is >= 80 and < 120 && r is >= 100 and < 140;
        static float Height(int c, int r) => (0.004f * MathF.Sin(c / 23f) * MathF.Cos(r / 31f)) + (Stone(c, r) ? 0.04f : 0);
        var (surface, seen, blocks, stone) = (new List<Vertex>(), new List<bool>(), new bool[side * side], new bool[side * side]);
        for (var r = 0; r < side; r++)
        {
            for (var c = 0; c < side; c++)
            {
                (blocks[(r * side) + c], stone[(r * side) + c]) = (!Hole(c, r), Stone(c, r));
            }
        }

        for (var r = 0; r < side; r += 2)
        {
            for (var c = 0; c < side; c += 2)
            {
                if (Hole(c, r))
                {
                    continue;
                }

                Vertex Corner(int x, int y) => new(new(x * 0.001f, y * 0.001f, Height(x, y)), Vector3.UnitZ, new(0.4f));
                surface.AddRange([Corner(c, r + 2), Corner(c + 2, r + 2), Corner(c + 2, r), Corner(c, r + 2), Corner(c + 2, r), Corner(c, r)]);
                seen.AddRange([c < 300, c < 300]);
            }
        }

        static float? Coarse(float east, float north) => MathF.Abs(east) > 20 || MathF.Abs(north) > 20 ? null : 0.05f * east;
        var place = new SectorPlacement(new(1, 6), Vector2.Normalize(new(0.3f, 1)));
        MeasuredSector Make(Func<float, float, float?> coarse) => new([.. surface], [.. seen], blocks, stone, side, side, Vector2.Zero, place, coarse);
        var sector = Make(Coarse);
        Vector2 At(float c, float r) => sector.ToScene(new(c * 0.001f, r * 0.001f));

        AgainstTriangles(check, "synthetic sector", sector, 4000);
        check("each kind of ground is told apart", (sector.At(At(20, 20)).Kind, sector.At(At(350, 20)).Kind, sector.At(At(200, 220)).Kind, sector.At(At(100, 120)).Kind, sector.At(At(200, -50)).Kind, sector.At(new(30, 0)).Kind)
            == (ContactKind.Measured, ContactKind.MadeUp, ContactKind.Unknown, ContactKind.Stone, ContactKind.Fallback, ContactKind.NoGround), "six places");
        // Both ends are fine; only what lies between is not.
        check("a step over the hole is refused", sector.Blocks(At(150, 220), At(250, 220)) == ContactBlock.Unknown, "40 mm hole, 100 mm step");
        check("a step over the stone is refused", sector.Blocks(At(60, 120), At(150, 120)) is ContactBlock.Stone or ContactBlock.Steep, "40 mm stone, 90 mm step; its steep side may come first");
        check("a step around them is allowed", sector.Blocks(At(60, 170), At(250, 170)) is null, "same length");
        check("a long step across the whole sector is refused", sector.Blocks(At(200, -900), At(200, 1300)) == ContactBlock.Unknown, "2.2 m");
        check("the end-only mutant would miss the hole", sector.At(At(250, 220)).Kind == ContactKind.Measured, "its end is measured");
        check("a coarse hole on the way is refused", Make(Coarse).Blocks(new(19, 0), new(21, 0)) == ContactBlock.NoGround, "terrain edge");

        // The coarse ground may show nowhere through the surface.
        var mesh = sector.BuildMesh();
        check("the surface lies above the coarse ground", mesh.Take(surface.Count).All(v => v.Position.Y - Coarse(v.Position.X, -v.Position.Z) > 0.007f), "at least 7 mm");
        check("the plate lies between them", mesh.Skip(surface.Count).Where(v => v.Normal == Vector3.UnitY).All(v => v.Position.Y - Coarse(v.Position.X, -v.Position.Z) is > 0.002f and < 0.004f), "3 mm");
        try
        {
            _ = Make((_, _) => null);
            check("a place off the terrain is refused", false, "accepted");
        }
        catch (InvalidDataException e)
        {
            check("a place off the terrain is refused", true, e.Message);
        }

        var eye = Geometry.World(-0.5f, 1, 1.975f);
        var stage = new Stage("check", eye, Geometry.World(1, 6, 0), 100, default, 60, _ => mesh, sector.Ground, Contact: sector);
        // A neighbor tile that joins later adds ground around the sector, and takes neither its mesh nor its contact.
        var late = Make(Coarse);
        var own = stage with { Contact = late, Ground = late.Ground };
        var (past, inside) = (late.Blocks(new(19, 0), new(21, 0)), late.At(At(20, 20)));
        var joinedStage = late.Extend(own with { ViewDistance = 1200, BuildMesh = _ => new Vertex[3], Ground = (_, _) => 0 }, own, (east, _) => 0.05f * east);
        check("a neighbor joins the ground and leaves the sector", past == ContactBlock.NoGround && late.Blocks(new(19, 0), new(21, 0)) is null && late.At(At(20, 20)) == inside
            && joinedStage.BuildMesh == own.BuildMesh && joinedStage.Contact == late && joinedStage.Ground!(1, 6) == late.Ground(1, 6) && joinedStage.ViewDistance == 1200, "ground past the first tile's edge");
        // A stone that the scene made up and that reaches the sector is left out; one beside it stays.
        Vertex[] Thing(Vector2 at) => [.. Enumerable.Range(0, 3).Select(i => new Vertex(Geometry.World(at.X + (i * 0.01f), at.Y, Coarse(at.X, at.Y)!.Value + 0.05f), Vector3.UnitY, default))];
        var joined = sector.AddTo((Vertex[])[.. Thing(At(100, 100)), .. Thing(new(-3, 0))], 0, mesh, []);
        check("made-up stones are kept off the sector", joined.Vertices.Length == mesh.Length + 3, "one of two left out");
        check("made-up soil is painted on the ordinary ground only", joined.Painted == 3 && joined.Vertices.AsSpan()[3..].SequenceEqual(mesh), "the sector's vertices come after it, unchanged");
        Walk(check, "synthetic", stage, sector);
        // The scene with robots starts elsewhere than the bare one: here, behind the sector and beside it.
        foreach (var (name, x, y) in new[] { ("from behind", 2.5f, 11f), ("from the side", 5f, 5f) })
        {
            var there = Geometry.World(x, y, Coarse(x, y)!.Value + 2);
            Walk(check, $"synthetic {name}", stage with { Eye = there, Target = Geometry.World(1, 6, 0) }, sector);
        }

        // Without a contact the camera is the old one, to the bit.
        var plain = new WalkCamera(stage with { Contact = null, Ground = Coarse });
        var (x0, z0) = (plain.Eye.X, plain.Eye.Z);
        plain.Walk(1, 0, 1 / 60f);
        var before = plain.Eye;
        plain.Settle(1);
        check("without a sector nothing settles", plain.Eye == before && before.Y == Coarse(before.X, 0)!.Value + 2 && (before.X, before.Z) != (x0, z0), $"{before}");
    }

    internal static MeasuredSector Flat(int side, Func<int, int, bool> hole, SectorPlacement place)
    {
        var (surface, seen, blocks) = (new List<Vertex>(), new List<bool>(), new bool[side * side]);
        for (var r = 0; r < side; r++)
        {
            for (var c = 0; c < side; c++)
            {
                if (!hole(c, r))
                {
                    static Vertex Corner(int x, int y) => new(new(x * 0.001f, y * 0.001f, 0), Vector3.UnitZ, new(0.4f));
                    surface.AddRange([Corner(c, r + 1), Corner(c + 1, r + 1), Corner(c + 1, r), Corner(c, r + 1), Corner(c + 1, r), Corner(c, r)]);
                    seen.AddRange([true, true]);
                    blocks[(r * side) + c] = true;
                }
            }
        }

        return new([.. surface], [.. seen], blocks, new bool[side * side], side, side, Vector2.Zero, place, (_, _) => 0);
    }

    /// <summary>
    /// One missing 1 mm cell. How much of a way lies in it is worked out here from the square alone, so a way that
    /// really crosses it must be refused, whatever its angle and wherever its steps fall. A place in the scene is
    /// rounded to about a micrometre, so ways within 2 micrometres of the square's sides are counted for neither.
    /// </summary>
    private static void ThinHole(Action<string, bool, string> check)
    {
        var sector = Flat(60, (c, r) => (c, r) == (30, 30), new(new(2, 3), Vector2.Normalize(new(0.4f, 1))));
        var random = new Random(5);
        var (crossed, missed, wronglyRefused, clear) = (0, 0, 0, 0);
        for (var i = 0; i < 4000; i++)
        {
            // Straight along an axis, exactly diagonal, or at any angle; through or beside the hole.
            var angle = (i % 3) switch { 0 => 0, 1 => MathF.PI / 4, _ => random.NextSingle() * MathF.Tau };
            var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var through = new Vector2(0.0305f, 0.0305f) + (new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.004f);
            var (from, to) = (through - (way * (0.004f + (random.NextSingle() * 0.01f))), through + (way * (0.004f + (random.NextSingle() * 0.01f))));
            var inside = InSquare(from, to, 0.030002f, 0.030998f);
            var refused = sector.Blocks(sector.ToScene(from), sector.ToScene(to)) == ContactBlock.Unknown;
            if (inside > 0.00002f)
            {
                crossed++;
                missed += refused ? 0 : 1;
            }
            else if (InSquare(from, to, 0.029998f, 0.031002f) == 0)
            {
                clear++;
                wronglyRefused += refused ? 1 : 0;
            }
        }

        check("a 1 mm hole is never stepped over", missed == 0 && crossed > 500, $"missed {missed} of {crossed} ways with more than 0.02 mm in it");
        check("ways beside the 1 mm hole stay open", wronglyRefused == 0 && clear > 500, $"refused {wronglyRefused} of {clear}");

        // A way may also end on the hole's side, or less than a micrometre past it. The feet must not stop there.
        var plain = Flat(60, (c, r) => (c, r) == (30, 30), new(Vector2.Zero, new(0, 1)));
        var (unknownEnds, accepted) = (0, 0);
        for (var i = -20; i <= 20; i++)
        {
            foreach (var (side, way) in ((float, float)[])[(0.030f, 1), (0.031f, -1)])
            {
                var end = side + (way * i * 1e-7f);
                foreach (var (from, to) in ((Vector2, Vector2)[])[(new(side - (way * 0.004f), 0.0305f), new(end, 0.0305f)), (new(0.0305f, side - (way * 0.004f)), new(0.0305f, end))])
                {
                    if (plain.At(plain.ToScene(to)).Kind == ContactKind.Unknown)
                    {
                        unknownEnds++;
                        accepted += plain.Blocks(plain.ToScene(from), plain.ToScene(to)) is null ? 1 : 0;
                    }
                }
            }
        }

        check("no way ends on the hole's side or just past it", accepted == 0 && unknownEnds > 20, $"accepted {accepted} of {unknownEnds} ends in the unknown, 0 to 2 micrometres deep");
    }

    // The length of a way inside a square, by cutting it at the square's four sides.
    private static float InSquare(Vector2 from, Vector2 to, float low, float high)
    {
        var (start, end) = (0.0, 1.0);
        foreach (var (a, b) in new[] { ((double)from.X, (double)to.X), (from.Y, to.Y) })
        {
            if (Math.Abs(b - a) < 1e-9)
            {
                if (a <= low || a >= high) return 0;
                continue;
            }

            var (s, t) = ((low - a) / (b - a), (high - a) / (b - a));
            (start, end) = (Math.Max(start, Math.Min(s, t)), Math.Min(end, Math.Max(s, t)));
        }

        return end <= start ? 0 : (float)((end - start) * Vector2.Distance(from, to));
    }

    /// <summary>Things the scene makes up may not cross the sector, and none may be left cut in half.</summary>
    private static void CrossingStones(Action<string, bool, string> check)
    {
        var sector = Flat(100, (_, _) => false, new(Vector2.Zero, new(0, 1)));
        static Vertex[] Triangle(Vector3 a, Vector3 b, Vector3 c) => [.. new[] { a, b, c }.Select(p => new Vertex(Geometry.World(p.X, p.Y, p.Z), Vector3.UnitY, default))];
        // Ground, which must stay though it reaches under the sector.
        var ground = Triangle(new(-5, -5, 0), new(5, -5, 0), new(0, 5, 0));
        // Over the sector from side to side, with every corner outside it.
        var across = Triangle(new(-1, 0.01f, 0.1f), new(1, 0.01f, 0.1f), new(0, 1, 0.1f));
        // A four-sided stone beside the sector, of which one corner reaches over it.
        Vector3[] p = [new(0.04f, 0, 0), new(0.3f, 0, 0), new(0.2f, 0.2f, 0), new(0.2f, 0.1f, 0.2f)];
        Vertex[] stone = [.. Triangle(p[0], p[1], p[2]), .. Triangle(p[0], p[1], p[3]), .. Triangle(p[1], p[2], p[3]), .. Triangle(p[2], p[0], p[3])];
        var aside = stone.Select(v => v with { Position = v.Position + new Vector3(2, 0, 0) }).ToArray();
        Vertex[] Kept(params Vertex[][] things) => [.. sector.AddTo((Vertex[])[.. ground, .. things.SelectMany(t => t)], ground.Length, [], []).Vertices];
        check("a triangle across the sector with no corner in it is left out", Kept(across).Length == 3, $"{Kept(across).Length / 3 - 1} left");
        check("a stone that reaches the sector is left out whole", Kept(stone).Length == 3, $"{Kept(stone).Length / 3 - 1} of 4 sides left");
        check("a stone beside it and the ground stay", Kept(aside).SequenceEqual([.. ground, .. aside]), "5 triangles");
    }

    /// <summary>
    /// The sector is lifted by its corners. Between them the ground can only rise above a straight line by its slope
    /// times the triangle's size, twice over, so corners that are clear by more than that leave the whole triangle clear.
    /// </summary>
    private static void OverWholeArea(Action<string, bool, string> check, MeasuredSector sector, Func<float, float, float?> ground)
    {
        // The ground is flat within triangles of a metre or so, so its slopes are found by looking every 10 mm.
        var steepest = 0f;
        for (var x = -sector.Size.X / 2; x < sector.Size.X / 2; x += 0.01f)
        {
            for (var y = -sector.Size.Y / 2; y < sector.Size.Y / 2; y += 0.01f)
            {
                var at = sector.ToScene(sector.ToLocal(sector.Middle) + new Vector2(x, y));
                var (here, east, north) = (ground(at.X, at.Y)!.Value, ground(at.X + 0.005f, at.Y)!.Value, ground(at.X, at.Y + 0.005f)!.Value);
                steepest = MathF.Max(steepest, new Vector2(east - here, north - here).Length() / 0.005f);
            }
        }

        var (mesh, worst, widest) = (sector.BuildMesh(), float.MaxValue, 0f);
        for (var i = 0; i < mesh.Length; i += 3)
        {
            var (clear, size) = (float.MaxValue, 0f);
            for (var k = 0; k < 3; k++)
            {
                var (p, q) = (mesh[i + k].Position, mesh[i + ((k + 1) % 3)].Position);
                clear = MathF.Min(clear, p.Y - ground(p.X, -p.Z)!.Value);
                size = MathF.Max(size, Vector2.Distance(new(p.X, p.Z), new(q.X, q.Z)));
            }

            (worst, widest) = (MathF.Min(worst, clear - (2 * steepest * size)), MathF.Max(widest, size));
        }

        check("real sector lies above the ground over its whole area, not only at its corners", worst > 0, $"at least {worst * 1000:F1} mm; ground slope up to {steepest:F3}, triangles up to {widest * 1000:F1} mm across");
    }

    // The distance from a point to the nearest triangle, not only to its corners.
    private static float Nearest(Vector3[] surface, float[] reach, Vector3 eye)
    {
        const int parts = 64;
        var found = new float[parts];
        Parallel.For(0, parts, part =>
        {
            var best = float.MaxValue;
            for (var t = (int)((long)reach.Length * part / parts); t < (int)((long)reach.Length * (part + 1) / parts); t++)
            {
                var away = best + reach[t];
                if (Vector3.DistanceSquared(surface[3 * t], eye) < away * away)
                {
                    best = MathF.Min(best, ToTriangle(eye, surface[3 * t], surface[(3 * t) + 1], surface[(3 * t) + 2]));
                }
            }

            found[part] = best;
        });
        return found.Min();
    }

    private static float ToTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        static float ToSide(Vector3 p, Vector3 a, Vector3 b) =>
            Vector3.Distance(p, a + ((b - a) * (a == b ? 0 : Math.Clamp(Vector3.Dot(p - a, b - a) / Vector3.DistanceSquared(a, b), 0, 1))));
        var nearest = MathF.Min(ToSide(p, a, b), MathF.Min(ToSide(p, b, c), ToSide(p, c, a)));
        var normal = Vector3.Cross(b - a, c - a);
        var size = normal.Length();
        if (size == 0)
        {
            return nearest;
        }

        // Straight over the triangle, the plane is nearer than any side.
        var foot = p - (normal * (Vector3.Dot(p - a, normal) / (size * size)));
        var over = Vector3.Dot(Vector3.Cross(b - a, foot - a), normal) >= 0 && Vector3.Dot(Vector3.Cross(c - b, foot - b), normal) >= 0 && Vector3.Dot(Vector3.Cross(a - c, foot - c), normal) >= 0;
        return over ? MathF.Min(nearest, Vector3.Distance(p, foot)) : nearest;
    }

    /// <summary>The contact's height against a plain search through every triangle of the finished mesh.</summary>
    private static void AgainstTriangles(Action<string, bool, string> check, string name, MeasuredSector sector, int count)
    {
        var mesh = sector.BuildMesh().Where((_, _) => true).ToArray();
        var random = new Random(11);
        var places = Enumerable.Range(0, count).Select(_ => sector.ToScene(sector.ToLocal(sector.Middle) + (new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * sector.Size))).ToArray();
        var highest = Under(mesh, places);
        var (worst, compared, wrong) = (0f, 0, 0);
        for (var i = 0; i < count; i++)
        {
            var at = sector.At(places[i]);
            if (at.Kind is ContactKind.Measured or ContactKind.MadeUp or ContactKind.Stone)
            {
                compared++;
                worst = MathF.Max(worst, MathF.Abs(at.Height - (highest[i] ?? float.NaN)));
                wrong += highest[i] is null ? 1 : 0;
            }
        }

        check($"{name}: contact is on the drawn triangles", wrong == 0 && compared > count / 2 && worst < 0.0002f, $"worst {worst * 1000:F3} mm over {compared} places");
    }

    private static (ContactCounts Counts, float Nearest, float Corner, float Off) Walk(Action<string, bool, string> check, string name, Stage stage, MeasuredSector sector)
    {
        var camera = new WalkCamera(stage);
        var start = new Vector2(camera.Eye.X, -camera.Eye.Z);
        var route = new SectorRoute(sector, start);
        var surface = sector.BuildMesh().Select(v => v.Position).ToArray();
        // How far each triangle reaches from its first corner, to leave out the far ones quickly.
        var reach = Enumerable.Range(0, surface.Length / 3).Select(t => MathF.Max(Vector3.Distance(surface[3 * t], surface[(3 * t) + 1]), Vector3.Distance(surface[3 * t], surface[(3 * t) + 2]))).ToArray();
        var measuredFrames = 0;
        var before = sector.Counts;
        var (places, allowed, longest, nearest, off, frames, low, within) = (new List<string>(), true, 0f, float.MaxValue, 0f, 0, float.MaxValue, 0);
        while (!route.Done && frames < 60 * 120)
        {
            var from = camera.Eye;
            if (route.Step(camera, sector, 1 / 60f) is { } place) places.Add(place);
            frames++;
            var at = new Vector2(camera.Eye.X, -camera.Eye.Z);
            var kind = sector.At(at).Kind;
            allowed &= kind is ContactKind.Fallback or ContactKind.Measured or ContactKind.MadeUp;
            longest = MathF.Max(longest, MathF.Abs(camera.Eye.Y - from.Y));
            if (kind is ContactKind.Measured or ContactKind.MadeUp)
            {
                // The step up at the edge is eased over half a second, and is held to the clearance only.
                if (++within > 30) off = MathF.Max(off, MathF.Abs(camera.Eye.Y - sector.EyeAt(at)!.Value));
                low = MathF.Min(low, camera.Eye.Y - sector.At(at).Height);
            }

            if (Vector2.Distance(at, sector.Middle) < 1.5f)
            {
                measuredFrames++;
                nearest = MathF.Min(nearest, Nearest(surface, reach, camera.Eye));
            }
        }

        // The near plane is a flat 0.1 m ahead, so its corners reach farther, most in a wide window.
        var tall = MathF.Tan(stage.FieldOfView / 2);
        var corner16By9 = 0.1f * MathF.Sqrt(1 + (tall * tall * (1 + (16f / 9 * 16 / 9))));
        var counts = sector.Counts;
        check($"{name} walk goes in, meets a gap and comes back", route.Done && places.SequenceEqual(["edge", "inside", "gap", "refused", "edge-back", "return"]) && Vector2.Distance(new(camera.Eye.X, -camera.Eye.Z), start) < 0.001f, $"{string.Join(' ', places)} in {frames / 60} s");
        check($"{name} walk never stands on an unknown place or a stone", allowed && counts.RefusedUnknown > before.RefusedUnknown, $"{counts}");
        check($"{name} walk crosses the edge both ways", counts.Edges - before.Edges >= 2 && counts.Measured > before.Measured && counts.Fallback > before.Fallback, $"{counts.Edges - before.Edges} crossings");
        check($"{name} walk: in the frames of this walk, no triangle of the sector reaches the near plane", nearest > corner16By9 && measuredFrames > 100, $"nearest {nearest * 1000:F0} mm over {measuredFrames} frames, near plane corner {corner16By9 * 1000:F0} mm");
        check($"{name} eye stays within 25 mm of its height in the sector", off < 0.025f && low > 0.2f, $"{off * 1000:F0} mm half a second after the edge; all the way, lowest {low * 1000:F0} mm above the feet, most in one frame {longest * 1000:F0} mm");
        return (counts, nearest, corner16By9, off);
    }

    private static float? Under(Vertex[] mesh, float east, float north) => Under(mesh, [new(east, north)])[0];

    // Written apart from the sector's own search: signed areas in the scene's axes, with no index of its triangles.
    private static float?[] Under(Vertex[] mesh, Vector2[] places)
    {
        var result = new float?[places.Length];
        var order = Enumerable.Range(0, places.Length).OrderBy(i => places[i].X).ToArray();
        var sorted = order.Select(i => places[i].X).ToArray();
        for (var t = 0; t < mesh.Length; t += 3)
        {
            var (a, b, c) = (mesh[t].Position, mesh[t + 1].Position, mesh[t + 2].Position);
            var (low, high) = (MathF.Min(a.X, MathF.Min(b.X, c.X)), MathF.Max(a.X, MathF.Max(b.X, c.X)));
            var first = Array.BinarySearch(sorted, low);
            for (var k = first < 0 ? ~first : first; k < sorted.Length && sorted[k] <= high; k++)
            {
                var (x, z) = (places[order[k]].X, -places[order[k]].Y);
                double Area(Vector3 p, Vector3 q) => (((double)p.X - x) * ((double)q.Z - z)) - (((double)q.X - x) * ((double)p.Z - z));
                var (u, v, w) = (Area(b, c), Area(c, a), Area(a, b));
                var sum = u + v + w;
                if (sum == 0 || !((u >= 0 && v >= 0 && w >= 0) || (u <= 0 && v <= 0 && w <= 0)))
                {
                    continue;
                }

                var height = (float)(((u * a.Y) + (v * b.Y) + (w * c.Y)) / sum);
                result[order[k]] = result[order[k]] is { } old ? MathF.Max(old, height) : height;
            }
        }

        return result;
    }
}

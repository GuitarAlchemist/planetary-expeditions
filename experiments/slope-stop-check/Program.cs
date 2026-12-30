// The slope stop on made-up triangles, through the app's own walking camera, without a window.
// Usage: dotnet run --project experiments/slope-stop-check [-- TILE.json]. The tile, if any, is a real one of the app's.
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;

const float Limit = 30, Pace = 1.5f, Frame = 1 / 24f;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var (passed, failed) = (0, 0);
Ramps();
Refusals();
Constant();
Narrow();
Holes();
Scales();
Meshes();
Walls();
Every();
Tile();
if (args.Length > 0) Measured(args[0]);
Console.WriteLine($"{passed} PASS, {failed} FAIL");
return failed == 0 ? 0 : 1;

void Check(string name, bool ok, string detail)
{
    (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
}

void Ramps()
{
    // The cell in which a ramp begins is less steep than the ramp, so one may stop a cell further than 5 m.
    foreach (var (degrees, passes) in new[] { (0f, true), (12f, true), (29.9f, true), (30.1f, false), (45f, false), (80f, false) })
    {
        foreach (var bearing in new[] { 0, 37, 90, 200, 315 })
        {
            var (up, down) = (Walk(Ramp(degrees, bearing), bearing), Walk(Ramp(degrees, bearing + 180), bearing));
            Check($"a ramp of {degrees} degrees at {bearing} is {(passes ? "walked" : "refused")} both ways", passes ? up > 14.9f && down > 14.9f : up is > 3 and < 6.5f && down is > 3 and < 6.5f, $"{up:F2} m up, {down:F2} m down of 15 m asked");
        }
    }
}

// What is not a finite number is never a place, a height, a pace or an eye.
void Refusals()
{
    foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
    {
        var all = Grid(30, 1, (_, _) => bad);
        var stop = new SlopeStop(all, Limit, Pace);
        Check($"ground of {bad} everywhere is refused", !stop.Stands(default) && !stop.TryMove(default, new(0.1f, 0)) && stop.EyeAt(default) is null && !stop.Refused, "nowhere to stand, no eye, and not called steep");
        var one = Grid(30, 1, (e, n) => e == 3 && n == 0 ? bad : 0);
        var (camera, contact) = Start(one, 90);
        for (var i = 0; i < 240; i++) Step(camera, 1, true);
        Check($"one post of {bad} stops the walk and leaves the eye alone", camera.Eye.X is > 0.7f and < 1.01f && camera.Eye.Y == 2 && !contact.Refused, $"stopped at {camera.Eye.X:F2} m, eye {camera.Eye.Y} m; the post is at 3 m");
        var flat = new SlopeStop(Grid(30, 1, (_, _) => 0), Limit, Pace);
        Check($"no move from or to {bad}", !flat.TryMove(default, new(bad, 0)) && !flat.TryMove(default, new(0, bad)) && !flat.TryMove(new(bad, 0), default) && flat.EyeAt(new(bad, bad)) is null && !flat.Stands(new(0, bad)), "refused both ways");
        Throws($"a pace of {bad}", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), Limit, bad));
        Throws($"an eye {bad} up", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), Limit, Pace, bad));
        Throws($"a limit of {bad}", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), bad, Pace));
        Throws($"a margin of {bad}", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), Limit, Pace, margin: bad));
        Throws($"posts {bad} apart", () => _ = WalkGrid.FromPosts(0, 0, bad, -1, 9, 9, (_, _) => 0));
    }

    foreach (var bad in new[] { 0f, 90, -5 }) Throws($"a limit of {bad}", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), bad, Pace));
    Throws("a pace of 0", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), Limit, 0));
    Throws("a margin below 0", () => _ = new SlopeStop(Grid(9, 1, (_, _) => 0), Limit, Pace, margin: -1));

    void Throws(string name, Action make)
    {
        var refused = false;
        try { make(); }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidDataException) { refused = true; }
        Check($"{name} is refused at once", refused, "no silent stop that stops nothing");
    }
}

// The same steep slope everywhere is no slope to climb, to cross or to go down: only the stage puts one back.
void Constant()
{
    foreach (var (degrees, stands) in new[] { (45f, false), (31f, false), (29f, true) })
    {
        var tan = MathF.Tan(float.DegreesToRadians(degrees));
        var grid = Grid(40, 1, (e, _) => (float)e * tan);
        var moved = 0;
        for (var bearing = 0; bearing < 360; bearing += 10)
        {
            var (camera, _) = Start(grid, bearing);
            for (var i = 0; i < 48; i++) Step(camera, 1, i % 2 == 0);
            if (Vector2.Distance(new(camera.Eye.X, -camera.Eye.Z), default) > 1) moved++;
        }

        Check($"on {degrees} degrees everywhere, {(stands ? "every way is open" : "no way is open, up, down or across")}", moved == (stands ? 36 : 0) && new SlopeStop(grid, Limit, Pace).Stands(default) == stands, $"{moved} of 36 ways");
    }

    // A bowl: put on its steep side, one stays; the stage's own reset is the way back.
    var bowl = Grid(40, 1, (e, n) => (float)(0.05 * ((e * e) + (n * n))));
    var stop = new SlopeStop(bowl, Limit, Pace);
    var walker = new WalkCamera(Stage(bowl, stop, 180, 0, 0));
    var start = walker.Eye;
    walker.SetView(Geometry.World(0, 10, 7), Geometry.World(0, 9, 7));
    for (var i = 0; i < 48; i++) Step(walker, 1, false);
    var stuck = -walker.Eye.Z == 10 && stop.Refused;
    walker.Reset();
    for (var i = 0; i < 48; i++) Step(walker, 1, false);
    Check("put on a steep side one stays, is told, and the reset lets one walk again", stuck && walker.Eye != start && -walker.Eye.Z is < -2.9f, $"{-walker.Eye.Z:F2} m after the reset");
}

// Triangles of 3 cm, one band of which is steep: 1 cm of the way in 30 cm is enough to refuse it.
void Narrow()
{
    foreach (var wide in new[] { 0.03, 0.01 })
    {
        foreach (var bearing in new[] { 90f, 60f, 135f })
        {
            var grid = Grid(120, wide, (e, _) => e > wide * 40.5 ? (float)wide : 0);
            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(bearing));
            var stop = new SlopeStop(grid, Limit, Pace);
            var there = new Vector2(sin, cos) * (float)(wide * 50 / sin);
            Check($"a steep band {wide * 100:F0} cm wide is not leapt over at {bearing}", !stop.TryMove(default, there) && stop.Refused, $"one move of {there.Length() * 100:F0} cm over it");
            if (Math.Abs(there.Y) > wide * 110) continue;
            var flat = new SlopeStop(Grid(120, wide, (_, _) => 0), Limit, Pace);
            Check($"and the same move on level ground is allowed ({wide * 100:F0} cm, {bearing})", flat.TryMove(default, there), "the band is the reason");
        }
    }

    // The steep faces around one raised post end in a corner at (1, 1). A line may pass 10 micrometres outside it, not inside.
    var tip = new SlopeStop(Grid(10, 1, (e, n) => e == 1 && n == 0 ? 1 : 0), Limit, Pace);
    var (along, outward) = (Vector2.Normalize(new(2, -1)), Vector2.Normalize(new(1, 2)));
    foreach (var (metres, open) in new[] { (1e-5f, true), (-1e-5f, false) })
    {
        var middle = Vector2.One + (outward * metres);
        Check($"a line {MathF.Abs(metres) * 1e6f:F0} micrometres {(open ? "outside" : "inside")} the corner of a steep face is {(open ? "allowed" : "refused")}", tip.TryMove(middle - (along * 0.4f), middle + (along * 0.4f)) == open && tip.Refused != open, "80 cm in one move");
    }
}

void Holes()
{
    // One unknown post: its four cells, and every cell that touches one of them, are refused.
    var stop = new SlopeStop(Grid(12, 1, (e, n) => e == 0 && n == 0 ? null : 0), Limit, Pace);
    var (wrong, open) = (0, 0);
    for (var c = -9; c < 9; c++)
    {
        for (var r = -9; r < 9; r++)
        {
            var stands = stop.Stands(new(c + 0.3f, r + 0.6f));
            if (stands != (c is < -2 or > 1 || r is < -2 or > 1)) wrong++;
            if (stands) open++;
        }
    }

    Check("a cell with an unknown cell beside it is refused, and no other", wrong == 0 && !stop.Refused, $"{open} cells open, 16 refused around one unknown post");
    var edge = new SlopeStop(Grid(12, 1, (_, _) => 0), Limit, Pace);
    Check("beyond the last post nothing is known", edge.Stands(new(10.9f, 0)) && !edge.Stands(new(11.1f, 0)) && !edge.TryMove(new(10.9f, 0), new(500, 0)) && !edge.Refused, "the outer cell has no known cell beside it");
    var kept = new SlopeStop(Grid(12, 1, (_, _) => 0), Limit, Pace, margin: 5);
    Check("a margin keeps the walk away from the end", kept.Stands(new(6.9f, -6.9f)) && !kept.Stands(new(7.1f, 0)) && !kept.Stands(new(0, -7.1f)), "5 m of 12 m");
}

// The same answer whatever the size of a cell, down to a tenth of a millimetre; and no eye where nobody may go.
void Scales()
{
    foreach (var step in new[] { 0.0001, 0.001, 0.01, 1, 100 })
    {
        // Level, then one steep band from the post at 60 on.
        var wrong = 0;
        foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
        {
            var stop = new SlopeStop(Grid(200, step, (e, n) => (e * way.X) + (n * way.Y) > step * 60.5 ? (float)step : 0), Limit, Pace);
            var wall = (float)(step * 60); // the face begins here
            foreach (var gap in new[] { 0.0004f, 0.0009f, 0.0011f, 0.002f })
            {
                var open = wall - (double)(wall - gap) > 0.001;
                if (stop.Stands(way * (wall - gap)) != open) wrong++;
                if (stop.TryMove(way * (wall - 0.004f), way * (wall - gap)) != open) wrong++;
            }
        }

        Check($"with cells of {step * 1000} mm nobody stops within 1 mm of a steep face", wrong == 0, "0.4 and 0.9 mm refused, 1.1 and 2 mm allowed, from four sides");
    }

    var gone = new SlopeStop(Grid(12, 1, (e, n) => e == 0 && n == 0 ? null : 0), Limit, Pace);
    var (apart, eyes) = (0, 0);
    for (var x = -11.75f; x < 12; x += 0.5f)
    {
        for (var y = -11.75f; y < 12; y += 0.5f)
        {
            if (gone.Stands(new(x, y)) != gone.EyeAt(new(x, y)) is not null) apart++;
            if (gone.EyeAt(new(x, y)) is not null) eyes++;
        }
    }

    Check("on level ground there is an eye exactly where one may stand", apart == 0 && eyes > 1000, $"{eyes} places with an eye, none beside the unknown");
    Check("on known steep ground there still is one", new SlopeStop(Grid(12, 1, (e, _) => (float)e), Limit, Pace).EyeAt(new(3.5f, 0)) is { } high && MathF.Abs(high - 5.5f) < 1e-4f, "one who was put there does not sink");
    foreach (var huge in new[] { 100_001f, 1e30f, float.MaxValue })
    {
        var spike = new SlopeStop(Grid(12, 1, (e, n) => e == 0 ? huge : e == 1 ? -huge : 0), Limit, Pace);
        var bad = 0;
        for (var x = -11f; x <= 11; x += 0.13f)
        {
            if (spike.EyeAt(new(x, 0.3f)) is { } eye && !float.IsFinite(eye)) bad++;
            if (x is > -1 and < 2 && (spike.Stands(new(x, 0.3f)) || spike.EyeAt(new(x, 0.3f)) is not null)) bad++;
        }

        Check($"heights of {huge} m are unknown, not an eye out of this world", bad == 0, "finite numbers, but no ground of this app");
    }
}

// Only a mesh that is a grid, drawn the app's way, is walked on.
void Meshes()
{
    var good = Mesh(0);
    var whole = WalkGrid.FromMesh(good);
    Check("the mesh of a grid is read", whole.Columns == 7 && whole.Rows == 7 && whole.Known(5, 5) && whole.At(1.5f, 1.25f) is { } h && MathF.Abs(h - 0.5f) < 1e-6f, "7 x 7 posts");
    var holed = WalkGrid.FromMesh([.. good.Where((_, i) => i / 6 % 6 is not (2 or 3))]);
    Check("a whole column of posts gone is a hole, not one wide cell", holed.Columns == 6 && !holed.Known(2, 0) && holed.At(0, 1.5f) is null && holed.Known(1, 0) && holed.Known(3, 0), "posts at -1 and 1 are not neighbours");
    Refused("the other diagonal", m => { for (var i = 0; i < m.Length; i += 6) (m[i + 2], m[i + 3]) = (m[i + 5], m[i + 1]); });
    Refused("a corner moved sideways", m => m[8] = m[8] with { Position = m[8].Position + new Vector3(0.1f, 0, 0) });
    Refused("a corner lifted in one cell only", m => m[8] = m[10] = m[8] with { Position = m[8].Position + new Vector3(0, 0.1f, 0) });
    Refused("a height that is not a number", m => m[8] = m[10] = m[8] with { Position = m[8].Position with { Y = float.NaN } });
    Refused("a cell torn along its cut", m => m[9] = m[9] with { Position = m[9].Position + new Vector3(0, 0.1f, 0) });
    Refused("a cell as wide as two", m => { m[1] = m[7]; m[2] = m[4] = m[8]; });
    Refused("a cell drawn twice", m => Array.Copy(m, 0, m, 6, 6));

    void Refused(string name, Action<Vertex[]> spoil)
    {
        var mesh = good.ToArray();
        spoil(mesh);
        var refused = false;
        try { _ = WalkGrid.FromMesh(mesh); }
        catch (InvalidDataException) { refused = true; }
        Check($"a mesh with {name} is refused", refused, "not the mesh of a grid");
    }

    static Vertex[] Mesh(float lift)
    {
        var mesh = new List<Vertex>();
        for (var r = -3; r < 3; r++)
        {
            for (var c = -3; c < 3; c++) Geometry.AddQuad(mesh, V(c, r), V(c + 1, r), V(c + 1, r + 1), V(c, r + 1));
        }

        return [.. mesh];
        Vertex V(int c, int r) => new(new Vector3(c, (c == 2 ? 1 : 0) + lift, r), Vector3.UnitY, Vector3.One);
    }
}

void Walls()
{
    var wall = Ramp(60, 0);
    var (camera, stop) = Start(wall, 45);
    Step(camera, 1, false);
    var level = stop.Refused;
    for (var i = 0; i < 480; i++) Step(camera, 1, false);
    Check("one slides along a wall met at an angle, and is told why", camera.Eye.X > 9 && -camera.Eye.Z < 5.01f && MathF.Abs(camera.Eye.Y - 2) < 0.01f && !level && stop.Refused, $"{camera.Eye.X:F1} m along it, {-camera.Eye.Z:F2} m towards it");

    // Four hundred random walks among steep hills: nobody ends where one may not stand, and nobody is caught.
    var random = new Random(5);
    var hills = Grid(60, 1, (e, n) => (float)((3 * Math.Sin(e / 3) * Math.Cos(n / 4)) + (1.5 * Math.Sin((e + n) / 1.7))));
    var (bad, caught, walks) = (0, 0, 0);
    while (walks < 400)
    {
        var at = new Vector2((random.NextSingle() * 80) - 40, (random.NextSingle() * 80) - 40);
        var contact = new SlopeStop(hills, Limit, Pace);
        if (!contact.Stands(at)) continue;
        walks++;
        var walker = new WalkCamera(Stage(hills, contact, random.Next(360), at.X, at.Y));
        for (var i = 0; i < 200; i++)
        {
            walker.Look((random.NextSingle() - 0.5f) * 0.4f, 0);
            Step(walker, 1, i % 3 == 0);
            if (Steepest(hills, new(walker.Eye.X, -walker.Eye.Z)) > Limit) bad++;
        }

        var last = new Vector2(walker.Eye.X, -walker.Eye.Z);
        if (!contact.Stands(last) || !Enumerable.Range(0, 72).Any(k => contact.TryMove(last, last + (new Vector2(MathF.Sin(k * MathF.Tau / 72), MathF.Cos(k * MathF.Tau / 72)) * 0.0005f)))) caught++;
    }

    Check("on random walks among steep hills nobody stands too steep, or is caught", bad == 0 && caught == 0, $"{walks} walks of 200 steps");
}

void Every()
{
    var random = new Random(11);
    var all = (Open: 0, Shut: 0, Missed: 0, Invented: 0);
    for (var ground = 0; ground < 40; ground++)
    {
        var up = new float[41, 41];
        var rough = 0.4f + (random.NextSingle() * 0.6f);
        for (var i = 0; i < up.Length; i++) up[i / 41, i % 41] = random.NextSingle() * rough;
        var (open, shut, missed, invented) = Moves(Grid(20, 1, (e, n) => up[(int)n + 20, (int)e + 20]), random, 300, 15, 15);
        all = (all.Open + open, all.Shut + shut, all.Missed + missed, all.Invented + invented);
    }

    Check("no allowed move meets a steep face, no refused one is without", all is { Missed: 0, Invented: 0, Open: > 1000, Shut: > 1000 }, $"{all.Open} allowed, {all.Shut} refused, read every millimetre");
}

// Random moves, against faces read every millimetre of the way in another manner.
static (int Open, int Shut, int Missed, int Invented) Moves(WalkGrid grid, Random random, int moves, float halfEast, float halfNorth)
{
    var (open, shut, missed, invented) = (0, 0, 0, 0);
    var stop = new SlopeStop(grid, Limit, Pace);
    for (var i = 0; i < moves; i++)
    {
        var from = new Vector2(((random.NextSingle() * 2) - 1) * halfEast, ((random.NextSingle() * 2) - 1) * halfNorth);
        var to = from + (new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * (i % 10 == 0 ? 6 : 1.2f));
        var allowed = stop.TryMove(from, to);
        var looks = (int)(Vector2.Distance(from, to) * 1000) + 1;
        var (on, near) = (false, false);
        for (var k = 0; k <= looks && !(on && near); k++)
        {
            var at = Vector2.Lerp(from, to, k / (float)looks);
            on |= Steepest(grid, at) > Limit;
            for (var way = 0; way < 8 && !near && !allowed; way++) near |= Steepest(grid, at + (new Vector2(MathF.Sin(way * MathF.Tau / 8), MathF.Cos(way * MathF.Tau / 8)) * 0.002f)) > Limit;
        }

        if (allowed) open++;
        else shut++;
        if (allowed && on) missed++;
        if (!allowed && !on && !near) invented++;
    }

    return (open, shut, missed, invented);
}

void Measured(string path)
{
    var tile = TerrainTile.Load(path);
    var grid = WalkGrid.FromMesh(tile.RegionalNativeGroundMesh());
    var (east, north) = (Math.Min(-grid.East(0), grid.East(grid.Columns - 1)) - 8, Math.Min(grid.North(0), -grid.North(grid.Rows - 1)) - 8);
    var random = new Random(17);
    var different = 0;
    for (var i = 0; i < 500_000; i++)
    {
        var (e, n) = (((random.NextSingle() * 2) - 1) * (east + 20), ((random.NextSingle() * 2) - 1) * (north + 20));
        if (!Same(tile.RegionalNativeGround(e, n), grid.At(e, n))) different++;
    }

    Check("measured: the grid is the app's own ground, within a tenth of a millimetre", different == 0, "500000 places");
    var (open, shut, missed, invented) = Moves(grid, random, 60_000, east, north);
    Check("measured: no allowed move meets a steep face, no refused one is without", missed == 0 && invented == 0 && open > 1000, $"{open} allowed, {shut} refused, read every millimetre");
}

// The app's own tile gives the triangles that it draws.
void Tile()
{
    var folder = Directory.CreateTempSubdirectory("planetary-slope-stop-").FullName;
    try
    {
        const int columns = 60, rows = 50;
        const float none = -3.4e38f;
        var (random, up) = (new Random(3), new float[columns * rows]);
        for (var i = 0; i < up.Length; i++) up[i] = 900 + random.NextSingle();
        up[(20 * columns) + 30] = none;
        File.WriteAllBytes(Path.Combine(folder, "tile.f32"), MemoryMarshal.AsBytes(up.AsSpan()).ToArray());
        File.WriteAllText(Path.Combine(folder, "tile.json"), JsonSerializer.Serialize(new
        {
            sha256 = Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(up.AsSpan()))), columns, rows, noData = none,
            anchor = new { latitudeDeg = 0.0, longitudeDegEast = 0.0, elevationMeters = 900.0 },
            localFrame = new { firstPixelEast = -30.37, firstPixelNorth = 24.91, eastPerColumn = 1.0126, northPerRow = -1.0063 },
        }));
        var tile = TerrainTile.Load(Path.Combine(folder, "tile.json"));
        var grid = WalkGrid.FromMesh(tile.RegionalNativeGroundMesh());
        var (different, some) = (0, 0);
        for (var i = 0; i < 200_000; i++)
        {
            var (e, n) = ((random.NextSingle() * 64) - 32, (random.NextSingle() * 54) - 27);
            if (i % 5 == 0) (e, n) = (grid.East(random.Next(columns)), grid.North(random.Next(rows)));
            var ground = tile.RegionalNativeGround(e, n);
            // On the very edge of the hole either side may answer; the slope stop refuses both.
            var edge = i % 5 == 0 && new SlopeStop(grid, 89, Pace).EyeAt(new(e, n)) is null;
            if (!edge && !Same(ground, grid.At(e, n))) different++;
            if (ground is null) some++;
        }

        Check("the grid is the app's own ground, within a tenth of a millimetre", different == 0 && some > 1000, $"200000 places, {some} of them without ground");
        var corners = tile.RegionalNativeGroundMesh().Select(v => (v.Position.X, -v.Position.Z, v.Position.Y)).ToHashSet();
        var posts = Enumerable.Range(0, columns * rows).Where(i => up[i] != none).Select(i => (grid.East(i % columns), grid.North(i / columns), grid.Up(i % columns, i / columns))).ToHashSet();
        Check("and its posts are the drawn corners", corners.IsSubsetOf(posts) && corners.Count > columns * rows * 0.99, $"{corners.Count} corners");
    }
    finally
    {
        Directory.Delete(folder, true); // the new folder only
    }
}

// On the edge of two cells the app may reckon from one and the grid from the other.
static bool Same(float? app, float? grid) => app is null || grid is null ? app == grid : MathF.Abs(app.Value - grid.Value) < 1e-4f;

// Degrees of the face under a place, worked out here from three heights around it, not through the slope stop.
static double Steepest(WalkGrid grid, Vector2 at)
{
    var (c, r) = ((int)((at.X - grid.East(0)) / (grid.East(1) - grid.East(0))), (int)((grid.North(0) - at.Y) / (grid.North(0) - grid.North(1))));
    while (grid.East(c) > at.X) c--; // far from the origin the division is a centimetre off
    while (grid.East(c + 1) <= at.X) c++;
    while (grid.North(r) < at.Y) r--;
    while (grid.North(r + 1) >= at.Y) r++;
    var (x, y) = ((at.X - (double)grid.East(c)) / (grid.East(c + 1) - (double)grid.East(c)), (grid.North(r) - (double)at.Y) / (grid.North(r) - (double)grid.North(r + 1)));
    double a = grid.Up(c, r), b = grid.Up(c + 1, r), d = grid.Up(c + 1, r + 1), e = grid.Up(c, r + 1);
    var (east, south) = x >= y ? (b - a, d - b) : (d - e, e - a);
    (east, south) = (east / (grid.East(c + 1) - (double)grid.East(c)), south / (grid.North(r) - (double)grid.North(r + 1)));
    return double.RadiansToDegrees(Math.Atan(Math.Sqrt((east * east) + (south * south))));
}

static WalkGrid Grid(int half, double step, Func<double, double, float?> up) =>
    WalkGrid.FromPosts(-half * step, half * step, step, -step, (2 * half) + 1, (2 * half) + 1, (c, r) => up((c - half) * step, (half - r) * step));

// Level for 5 m, then a plane that climbs towards the bearing and falls away from it.
static WalkGrid Ramp(float degrees, float bearing)
{
    var (sin, cos) = Math.SinCos(double.DegreesToRadians(bearing));
    var tan = Math.Tan(double.DegreesToRadians(degrees));
    return Grid(40, 1, (e, n) =>
    {
        var along = (e * sin) + (n * cos);
        return (float)(Math.Max(0, Math.Abs(along) - 5) * tan * Math.Sign(along));
    });
}

static Stage Stage(WalkGrid ground, SlopeStop contact, float bearing, float east, float north)
{
    var (sin, cos) = MathF.SinCos(float.DegreesToRadians(bearing));
    var eye = Geometry.World(east, north, (ground.At(east, north) ?? 0) + 2);
    return new Stage("slope", eye, eye + Geometry.World(sin, cos, 0), 100, eye, 10, _ => new StageMesh([]), ground.At, WalkSpeed: Pace, Contact: contact);
}

static (WalkCamera Camera, SlopeStop Stop) Start(WalkGrid ground, float bearing)
{
    var stop = new SlopeStop(ground, Limit, Pace);
    return (new WalkCamera(Stage(ground, stop, bearing, 0, 0)), stop);
}

static void Step(WalkCamera camera, int forward, bool fast)
{
    camera.Walk(forward, 0, Frame, fast);
    camera.Settle(Frame);
}

// Metres made good towards the bearing in ten seconds.
static float Walk(WalkGrid ground, float bearing)
{
    var (camera, _) = Start(ground, bearing);
    for (var i = 0; i < 240; i++) Step(camera, 1, false);
    var (sin, cos) = MathF.SinCos(float.DegreesToRadians(bearing));
    return (camera.Eye.X * sin) - (camera.Eye.Z * cos);
}

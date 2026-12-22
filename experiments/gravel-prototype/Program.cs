// PROTOTYPE, to throw away (MARS-MC-01). Measures today's painted gravel and twelve variants on the CPU, one row per
// stone, for score.sql. Usage: GravelPrototype <output folder>
using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = args[0];
const int PerSeed = 120, Rays = 72, Stamp = 20;
var toSun = new Vector3(-.925f, .342f, -.163f); // azimuth 280, elevation 20, as in the scene

// Training: invented cells. Held out: the scene's own three gravel layers, the cells nearest the landing site.
var sets = new List<(string Split, string Seed, (int X, int Y)[] Cells)>();
foreach (var s in new[] { 1, 2, 3, 4 })
    sets.Add(("train", $"t{s}", [.. Enumerable.Range(0, PerSeed).Select(i => ((100003 * s) + (i % 12), (-70001 * s) + (i / 12)))]));
foreach (var (name, cell, x, y) in new[] { ("scene-038", .038f, 911, 377), ("scene-105", .105f, -523, 145), ("scene-240", .24f, 277, -689) })
{
    var home = (X: (int)(1.1f / cell), Y: (int)(3.7f / cell));
    var near = from dx in Enumerable.Range(-40, 81) from dy in Enumerable.Range(-40, 81)
               let id = (X: home.X + dx + x, Y: home.Y + dy + y)
               where GravelPrototype.Tone(id.X, id.Y) < .25f // a stone lies here at middling density
               orderby (dx * dx) + (dy * dy), dx, dy
               select id;
    sets.Add(("held-out", name, [.. near.Take(PerSeed)]));
}

GravelPrototype[] all = [GravelPrototype.Today, .. GravelPrototype.Variants];
File.WriteAllLines(Path.Combine(folder, "variants.csv"), all.Select(v => $"{v.Number},{v.Fewest},{v.Most},{v.Jitter:F3},{v.Stretch:F3},{v.Spread:F3},{v.Flat:F3},{v.Tilt:F3}").Prepend("variant,fewest,most,jitter,stretch,spread,flat,tilt"));

var rows = all.SelectMany(v => sets.Select(s => (v, s))).AsParallel().AsOrdered().SelectMany(job =>
{
    var stones = job.s.Cells.Select(c => job.v.Make(c.X, c.Y)).ToArray();
    var rays = stones.Select(Radial).ToArray();
    var lit = stones.Select(Lit).ToArray();
    return stones.Select((stone, i) =>
    {
        double outline = 0, look = 0;
        for (var j = 0; j < stones.Length; j++)
        {
            if (j == i) continue;
            outline += Unshared(rays[i], rays[j]);
            look += Math.Sqrt(lit[i].Zip(lit[j], (a, b) => (a - b) * (a - b)).Average());
        }

        var (corners, sharpest) = Corners(stone.Corners);
        var others = stones.Length - 1;
        return $"{job.v.Number},{job.s.Split},{job.s.Seed},{i},{corners},{sharpest:F1},{GravelPrototype.Area(stone.Corners):F4},{stone.Corners.Max(p => p.Length()):F4},{outline / others:F5},{look / others:F5}";
    });
}).ToArray();
File.WriteAllLines(Path.Combine(folder, "stones.csv"), rows.Prepend("variant,split,seed,stone,corners,sharpest_deg,area,reach,outline_diff,look_diff"));
Sheet(Path.Combine(folder, "sheet.bmp"));
Console.WriteLine($"{rows.Length} stones, {all.Length} looks");

// Distance from the middle to the outline, in every direction, for a stone of area one.
static float[] Radial(GravelPrototype.Stone stone)
{
    var unit = MathF.Sqrt(GravelPrototype.Area(stone.Corners));
    var middle = stone.Corners.Aggregate((a, b) => a + b) / stone.Corners.Length;
    return [.. Enumerable.Range(0, Rays).Select(i =>
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * i / Rays);
        var (low, high) = (0f, 9f);
        for (var step = 0; step < 14; step++)
        {
            var half = (low + high) / 2;
            if (stone.At(middle + (half * new Vector2(cos, sin))).Edge < 1) low = half; else high = half;
        }

        return low / unit;
    })];
}

// Share of area not in common, at the turn where the two match best.
static float Unshared(float[] a, float[] b)
{
    var best = 1f;
    for (var turn = 0; turn < Rays; turn += 2)
    {
        var (both, any) = (0f, 0f);
        for (var i = 0; i < Rays; i++)
        {
            var (u, v) = (a[i], b[(i + turn) % Rays]);
            both += MathF.Min(u, v) * MathF.Min(u, v);
            any += MathF.Max(u, v) * MathF.Max(u, v);
        }

        best = MathF.Min(best, 1 - (both / any));
    }

    return best;
}

// Corners one can see: sides much shorter than the stone do not count.
static (int, float) Corners(Vector2[] outline)
{
    var shortest = .16f * MathF.Sqrt(GravelPrototype.Area(outline));
    var seen = outline.Where((p, i) => Vector2.Distance(p, outline[(i + 1) % outline.Length]) >= shortest).ToArray();
    var sharpest = seen.Select((p, i) =>
    {
        var (a, b) = (seen[(i + seen.Length - 1) % seen.Length] - p, seen[(i + 1) % seen.Length] - p);
        return float.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)), -1, 1)));
    }).Min();
    return (seen.Length, sharpest);
}

float Shade(GravelPrototype.Stone stone, Vector2 q)
{
    var (edge, slope) = stone.At(q);
    if (edge > 1) slope = Vector2.Zero;
    return .15f + (1.1f * MathF.Max(0, Vector3.Dot(Vector3.Normalize(new(-slope.X, 1, -slope.Y)), toSun)));
}

float[] Lit(GravelPrototype.Stone stone) =>
    [.. Enumerable.Range(0, Stamp * Stamp).Select(i => Shade(stone, (new Vector2(i % Stamp, i / Stamp) + new Vector2(.5f)) * (3.2f / Stamp) - new Vector2(1.6f)))];

// One row per look, the same 18 training stones in each.
void Sheet(string path)
{
    const int Cell = 72, Across = 18;
    var (width, height) = (Cell * Across, Cell * all.Length);
    using var file = new BinaryWriter(File.Create(path));
    file.Write("BM"u8); file.Write(54 + (width * height * 3)); file.Write(0); file.Write(54);
    file.Write(40); file.Write(width); file.Write(-height); file.Write((short)1); file.Write((short)24); file.Write(new byte[24]);
    var made = all.Select(v => sets[0].Cells.Take(Across).Select(c => v.Make(c.X, c.Y)).ToArray()).ToArray();
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var stone = made[y / Cell][x / Cell];
            var q = (new Vector2(x % Cell, y % Cell) - new Vector2(Cell / 2f)) * (3.6f / Cell);
            var tone = Shade(stone, q) * (stone.At(q).Edge > 1 ? .8f : 1.15f);
            foreach (var part in new[] { .55f, .72f, 1f }) file.Write((byte)Math.Clamp(255 * tone * part, 0, 255));
        }
    }
}

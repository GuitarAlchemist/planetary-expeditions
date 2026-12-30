using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE, from an earlier picture study of Candor: the drawing below is that work, unchanged. Only the reading,
/// the frame and the way out are new. Dresses a native tile: boulders whose places were read in orbital photos, smaller
/// stones drawn from a published size law, and the ground's tone from the same photos. The ground's shape stays as it is.
/// Places are metres east (x) and south (z) of the visit's start, as in that work, so that the same stones come out.
/// </summary>
internal sealed partial class OrbitalDress
{
    /// <param name="RockAbundance">Share of the ground covered by stones of any size, as published for the site.</param>
    /// <param name="Sand">Optional, on the tone's grid: 0 bare rock, 255 dark sand.</param>
    /// <param name="Density">Optional, on the tone's grid: how much of the size law's stones to draw there, 255 for all.</param>
    /// <param name="BoulderTone">Optional: each boulder's sunlit face in the photos, 0 dark to 255 light.</param>
    /// <param name="Shader">This site's own surface. The app knows only one.</param>
    /// <param name="StoneHeight">Optional: below 1, invented stones are flatter, like slabs of layered rock.</param>
    /// <param name="Around">Optional: the hills just past the tile.</param>
    /// <param name="Settled">Optional: stones sunk in the sand, with a drift at their foot, and more kinds of shapes.</param>
    /// <param name="LargestInvented">Metres. Stones wider than this come from the photos only.</param>
    private sealed record Description(string Site, string Boulders, string Tone, int ToneColumns, int ToneRows, float ToneFirstX, float ToneFirstZ, float ToneStep, float RockAbundance, float LargestInvented,
        string? BoulderTone = null, string? Sand = null, string? Density = null, string? Shader = null, float RippleAzimuth = 0, float StoneHeight = 1, SiteAround.Description? Around = null, bool Settled = false);

    internal readonly record struct Stone(Vector2 Place, float Width, int Seed, bool Measured, float Light = -1, float Height = 1, float Sunk = -1);

    private const float InventedReach = 110f; // metres from the visit's start
    private const float Smallest = 0.035f;    // metres: Moore and Keller counted down to 3.5 cm
    private const float SmallestAngle = 0.005f; // width over distance below which a stone is left to the ground's texture
    private const float FinePatch = 42f;      // metres: closer, the ground carries the photo's tone every 25 to 30 cm

    private readonly Description site;
    private readonly byte[] tone;
    private readonly byte[]? sand, density;
    private readonly SiteAround? around;
    private readonly float[] sizes = new float[2048], above = new float[2048];

    private OrbitalDress(PinnedFolder held)
    {
        const string path = "site.json";
        site = JsonSerializer.Deserialize<Description>(held.Bytes(path), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException($"{path} is empty");
        if (site.RockAbundance is not (> 0 and < 0.5f)) throw new InvalidDataException($"{path}: rockAbundance must lie between 0 and 0.5");
        tone = held.Bytes(site.Tone);
        if (tone.Length != site.ToneColumns * site.ToneRows) throw new InvalidDataException($"{site.Tone} does not hold {site.ToneColumns} x {site.ToneRows} tones");
        byte[]? Optional(string? name, int length)
        {
            if (name is null) return null;
            var read = held.Bytes(name);
            return read.Length == length ? read : throw new InvalidDataException($"{name} does not hold {length} values");
        }
        (sand, density) = (Optional(site.Sand, tone.Length), Optional(site.Density, tone.Length));
        if (site.Shader != "candor-look.glsl") throw new InvalidDataException("not a surface the app knows");
        var raw = MemoryMarshal.Cast<byte, float>(held.Bytes(site.Boulders));
        if (raw.Length == 0 || raw.Length % 3 != 0) throw new InvalidDataException($"{site.Boulders} is not a list of x, z, width");
        var boulders = new Stone[raw.Length / 3];
        var light = Optional(site.BoulderTone, boulders.Length);
        for (var i = 0; i < boulders.Length; i++) boulders[i] = new(new(raw[3 * i], raw[(3 * i) + 1]), raw[(3 * i) + 2], Mix(i, 77), true, light is null ? -1 : light[i] / 255f);
        Boulders = boulders;
        around = site.Around is { } wide ? new(wide, held) : null;

        // Golombek's law: stones of width D or more cover k exp(-q D) of the ground. Divided by a stone's own area it
        // gives how many there are per square metre.
        var k = site.RockAbundance;
        var q = 1.79f + (0.152f / k);
        for (var i = 0; i < sizes.Length; i++) sizes[i] = Smallest * MathF.Pow(5f / Smallest, i / (sizes.Length - 1f));
        for (var i = sizes.Length - 2; i >= 0; i--)
        {
            var middle = (sizes[i] + sizes[i + 1]) / 2;
            above[i] = above[i + 1] + (k * q * MathF.Exp(-q * middle) / (MathF.PI / 4 * middle * middle) * (sizes[i + 1] - sizes[i]));
        }
    }

    /// <summary>The same numbers for the shader.</summary>
    private string Glsl
    {
        get
        {
            // Down the wind: x east, y south.
            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(site.RippleAzimuth));
            return FormattableString.Invariant($"\nconst float SITE_COVER = {site.RockAbundance:F4};\nconst float SITE_FALL = {1.79f + (0.152f / site.RockAbundance):F4};\nconst float SITE_SMALLEST_ANGLE = {SmallestAngle:F4};\nconst vec2 SITE_WIND = vec2({sin:F4}, {-cos:F4});\n");
        }
    }

    public IReadOnlyList<Stone> Boulders { get; }

    /// <summary>The second look, or null: then everything is drawn as in the first.</summary>
    internal FinerCandor? Finer { get; init; }

    /// <summary>Stones per square metre at least this wide.</summary>
    internal float PerSquareMetre(float width)
    {
        var at = Array.BinarySearch(sizes, width);
        if (at < 0) at = ~at;
        return at <= 0 ? above[0] : at >= sizes.Length ? 0 : float.Lerp(above[at - 1], above[at], (width - sizes[at - 1]) / (sizes[at] - sizes[at - 1]));
    }

    private float WidthAt(float perSquareMetre)
    {
        var (low, high) = (0, sizes.Length - 1);
        while (high - low > 1) { var middle = (low + high) / 2; if (above[middle] > perSquareMetre) low = middle; else high = middle; }
        return sizes[low];
    }

    /// <summary>The photo's tone, 1 where the ground is as bright as its surroundings.</summary>
    internal float Tone(float x, float z) => Read(tone, x, z, 100, 1);

    /// <summary>Share of dark sand, 0 where the site has no such map.</summary>
    internal float Sand(float x, float z) => sand is null ? 0 : Read(sand, x, z, 255, 0);

    private float Read(byte[] map, float x, float z, float unit, float outside)
    {
        var (u, v) = ((x - site.ToneFirstX) / site.ToneStep, (z - site.ToneFirstZ) / site.ToneStep);
        // The maps stop a little before the tile does: its last strip takes their last values.
        if (sand is not null && u > -9 && v > -9 && u < site.ToneColumns + 8 && v < site.ToneRows + 8) (u, v) = (Math.Clamp(u, 0, site.ToneColumns - 1.001f), Math.Clamp(v, 0, site.ToneRows - 1.001f));
        var (i, j) = ((int)MathF.Floor(u), (int)MathF.Floor(v));
        if (i < 0 || j < 0 || i + 1 >= site.ToneColumns || j + 1 >= site.ToneRows) return outside;
        float At(int c, int r) => map[(r * site.ToneColumns) + c] / unit;
        return float.Lerp(float.Lerp(At(i, j), At(i + 1, j), u - i), float.Lerp(At(i, j + 1), At(i + 1, j + 1), u - i), v - j);
    }

    /// <summary>The smaller stones. Every cell of 1 m draws for itself, so a stone never depends on where the walk began.</summary>
    internal List<Stone> Invent()
    {
        var stones = new List<Stone>();
        var near = Boulders.ToLookup(b => ((int)MathF.Floor(b.Place.X / 2), (int)MathF.Floor(b.Place.Y / 2)));
        var floor = PerSquareMetre(site.LargestInvented);
        // The second look goes on to the foot of the mountain, where the photos show a field of blocks. The nearer stones stay the same.
        var (reach, angle) = Finer is null ? (InventedReach, SmallestAngle) : (270f, .0026f);
        for (var y = -(int)reach; y < reach; y++)
            for (var x = -(int)reach; x < reach; x++)
            {
                var distance = new Vector2(x + .5f, y + .5f).Length();
                if (distance > reach) continue;
                var smallest = MathF.Max(Smallest, angle * distance);
                if (smallest >= site.LargestInvented) continue;
                var random = new Random(Mix(x, y));
                // Bright ground is a drift of dust: fewer stones show through it.
                var bare = 1.12f * float.Lerp(1f, .25f, Math.Clamp((Tone(x + .5f, y + .5f) - 1.08f) / .25f, 0, 1));
                if (density is not null) bare = Read(density, x + .5f, y + .5f, 255, 0);
                if (bare <= 0) continue;
                for (var sum = -MathF.Log(1 - random.NextSingle()); ; sum -= MathF.Log(1 - random.NextSingle()))
                {
                    // In order of size, largest first: a nearer viewpoint only adds smaller ones.
                    var rank = floor + (sum / bare);
                    if (rank >= PerSquareMetre(smallest)) break;
                    var width = WidthAt(rank);
                    var place = new Vector2(x + random.NextSingle(), y + random.NextSingle());
                    var (cx, cy) = ((int)MathF.Floor(place.X / 2), (int)MathF.Floor(place.Y / 2));
                    var free = true;
                    for (var b = -1; b <= 1; b++) for (var a = -1; a <= 1; a++) free &= !near[(cx + a, cy + b)].Any(s => Vector2.Distance(s.Place, place) < .5f * (s.Width + width));
                    if (free) stones.Add(new(place, width, random.Next(), false, sand is null ? -1 : float.Lerp(.55f, .15f, Sand(place.X, place.Y)) + (.45f * random.NextSingle()), site.StoneHeight));
                }
            }
        return stones;
    }

    private ILookup<(int, int), Stone>? tall;

    private float Open(float x, float z)
    {
        var open = 1f;
        var (cx, cz) = ((int)MathF.Floor(x / 2), (int)MathF.Floor(z / 2));
        for (var b = -1; b <= 1; b++)
            for (var a = -1; a <= 1; a++)
                foreach (var s in tall![(cx + a, cz + b)])
                    open *= 1 - (.55f * MathF.Exp(-2.6f * MathF.Max(0, (Vector2.Distance(new(x, z), s.Place) / s.Width * 2) - .85f)));
        return open;
    }

    /// <summary>Paints the ground with the photo's tone. Near the start each native cell is cut finer, in its own two
    /// planes. Red carries the tone; green, how much sky the stones around leave open.</summary>
    private void PaintGround(List<Vertex> mesh, Func<float, float, float?> ground)
    {
        var calm = Finer is null ? null : new CalmLight(ground);
        tall = Boulders.Concat(Invent()).Where(s => s.Width > .22f && s.Place.Length() < FinePatch + 3).ToLookup(s => ((int)MathF.Floor(s.Place.X / 2), (int)MathF.Floor(s.Place.Y / 2)));
        var native = CollectionsMarshal.AsSpan(mesh).ToArray();
        mesh.Clear();
        Vertex Dress(Vertex v) => v with { Normal = calm?.Normal(v.Position, v.Normal) ?? v.Normal, Color = PebbleLayout.GroundColor * new Vector3(Tone(v.Position.X, v.Position.Z), Open(v.Position.X, v.Position.Z), 1 - Sand(v.Position.X, v.Position.Z)) };
        for (var i = 0; i < native.Length; i += 3)
        {
            var (a, b, c) = (native[i], native[i + 1], native[i + 2]);
            var middle = (a.Position + b.Position + c.Position) / 3;
            var n = new Vector2(middle.X, middle.Z).Length() < 16 ? 7 : new Vector2(middle.X, middle.Z).Length() < FinePatch ? 4 : 1;
            Vertex At(int s, int t)
            {
                var (u, v) = (s / (float)n, t / (float)n);
                return Dress(new(a.Position + (u * (b.Position - a.Position)) + (v * (c.Position - a.Position)), Vector3.Normalize(a.Normal + (u * (b.Normal - a.Normal)) + (v * (c.Normal - a.Normal))), default));
            }
            for (var s = 0; s < n; s++)
                for (var t = 0; s + t < n; t++)
                {
                    mesh.AddRange([At(s, t), At(s + 1, t), At(s, t + 1)]);
                    if (s + t < n - 1) mesh.AddRange([At(s + 1, t), At(s + 1, t + 1), At(s, t + 1)]);
                }
        }
    }

    /// <summary>Ground, then stones with their drifts, then the hills around: each a mesh of its own, because only the first two cast shadows.</summary>
    private (List<Vertex> Ground, List<Vertex> Stones, List<Vertex> Hills) Dress(List<Vertex> mesh, Func<float, float, float?> ground)
    {
        PaintGround(mesh, ground);
        var (stones, hills) = (new List<Vertex>(), new List<Vertex>());
        var invented = Invent();
        AddStones(stones, Seated(invented), ground);
        if (site.Settled) AddDrifts(stones, Seated(invented), ground);
        (Finer?.Around ?? around)?.Add(hills, ground);
        Console.WriteLine($"SITE DRESS {site.Site}: {Boulders.Count} boulders placed from orbital photos, {invented.Count} smaller stones invented from the published size law, {hills.Count / 3} triangles of hills toned from orbital photos; ground shape unchanged.");
        return (mesh, stones, hills);
    }

    /// <summary>Every stone as it is drawn: the photos' boulders first, then the given invented ones.</summary>
    internal IEnumerable<Stone> Seated(IEnumerable<Stone> invented) => site.Settled ? Boulders.Concat(invented).Select(Settle) : Boulders.Concat(invented);

    // INVENTED: how deep each stone sits. Sand hides more of it than bare rock does.
    private Stone Settle(Stone stone)
    {
        var random = new Random(Mix(stone.Seed, 409));
        var sunk = float.Lerp(.12f + (.25f * random.NextSingle()), .45f + (.45f * random.NextSingle()), Sand(stone.Place.X, stone.Place.Y));
        return stone with { Sunk = sunk, Height = stone.Height * (.62f + (.62f * random.NextSingle())) };
    }

    // INVENTED: sand piled against each stone, longer down the wind, and the dark line where they meet. The walking
    // ground stays as measured: these few centimetres are only seen.
    private void AddDrifts(List<Vertex> mesh, IEnumerable<Stone> stones, Func<float, float, float?> ground)
    {
        var (east, north) = MathF.SinCos(float.DegreesToRadians(site.RippleAzimuth));
        var wind = new Vector2(east, -north);
        foreach (var stone in stones)
        {
            var away = MathF.Max(stone.Place.Length() - stone.Width, .8f);
            var sand = Sand(stone.Place.X, stone.Place.Y);
            var seen = stone.Width / away;
            if (seen < .011f || stone.Width < .07f || away > FinePatch + 20) continue;
            var random = new Random(Mix(stone.Seed, 1013));
            var piled = sand < .4f ? 0 : stone.Width * (.04f + (.06f * random.NextSingle())) * Math.Clamp((sand - .3f) / .4f, 0, 1);
            var tail = piled > 0 ? .6f + (.9f * random.NextSingle()) : 0;
            var around = seen > .06f ? 20 : seen > .025f ? 12 : 8;
            float[] rings = seen > .025f ? [.45f, .8f, 1f, 1.2f, 1.5f, 1.9f] : [.5f, 1f, 1.8f];
            var posts = new Vertex[rings.Length, around];
            var whole = true;
            float High(Vector2 at)
            {
                var from = at - stone.Place;
                var lee = MathF.Max(0, Vector2.Dot(from, wind)) / (.5f * stone.Width);
                var across = from - (Vector2.Dot(from, wind) * wind);
                var r = lee > 0 ? new Vector2(lee / (1 + tail), across.Length() / (.5f * stone.Width)).Length() : from.Length() / (.5f * stone.Width);
                var t = Math.Clamp((1.85f - r) / .95f, 0, 1);
                if (ground(at.X, -at.Y) is not { } up) { whole = false; return 0; }
                return up + (piled * t * t * (3 - (2 * t))) + (r > 1.7f ? -.012f : .004f);
            }
            Vector3 Ground(Vector2 at) { float G(float x, float y) => ground(at.X + x, -(at.Y + y)) ?? 0; return Vector3.Normalize(new(G(-.5f, 0) - G(.5f, 0), 1, G(0, -.5f) - G(0, .5f))); }
            for (var i = 0; i < rings.Length && whole; i++)
                for (var k = 0; k < around && whole; k++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * k / around);
                    var way = new Vector2(cos, sin);
                    var lee = MathF.Max(0, Vector2.Dot(way, wind));
                    var at = stone.Place + (way * rings[i] * .5f * stone.Width * (1 + (tail * lee * lee)));
                    var e = MathF.Max(.02f, .06f * stone.Width);
                    var normal = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(new(High(at - new Vector2(e, 0)) - High(at + new Vector2(e, 0)), 2 * e, High(at - new Vector2(0, e)) - High(at + new Vector2(0, e)))), Ground(at), i == rings.Length - 1 || piled <= 0 ? 1 : .4f)); // soft: sand has no edge
                    var end = MathF.Pow(i / (rings.Length - 1f), 2);
                    var open = Open(at.X, at.Y) * float.Lerp(.55f, 1f, Math.Clamp((rings[i] - .8f) / .65f, 0, 1));
                    var own = Sand(at.X, at.Y);
                    posts[i, k] = new(new(at.X, High(at), at.Y), normal, PebbleLayout.GroundColor * new Vector3(Tone(at.X, at.Y), open, 1 - (piled > 0 ? float.Lerp(MathF.Max(own, .95f), own, end) : own)));
                }
            if (!whole) continue;
            for (var i = 0; i + 1 < rings.Length; i++)
                for (var k = 0; k < around; k++)
                {
                    var (a, b, c, d) = (posts[i, k], posts[i, (k + 1) % around], posts[i + 1, k], posts[i + 1, (k + 1) % around]);
                    mesh.AddRange([a, b, d, a, d, c]);
                }
        }
    }

    private void AddStones(List<Vertex> mesh, IEnumerable<Stone> stones, Func<float, float, float?> ground)
    {
        var index = 0;
        foreach (var stone in stones)
        {
            var seen = stone.Width / MathF.Max(stone.Place.Length() - stone.Width, .8f);
            if (Finer is { } finer)
            {
                FinerStones.Add(mesh, stone, seen, index < finer.BoulderHeights.Count ? finer.BoulderHeights[index] : null, ground);
                index++;
                continue;
            }

            StoneShapes.Add(mesh, stone, seen > .11f ? 3 : seen > .035f ? 2 : seen > .012f ? 1 : 0, ground);
        }
    }

    private SitePicture Shade(FinerCandor finer, Vector3 toSun, Func<float, float, float?> ground) =>
        FarShade.Paint(Seated(Invent()).Select((s, i) => (s.Place, s.Width, FinerStones.Tall(s, i < finer.BoulderHeights.Count ? finer.BoulderHeights[i] : null))), finer.ShadeFirst, toSun, ground);

    internal static int Mix(int x, int y) => unchecked((int)(((uint)x * 0x9e3779b9u) ^ (((uint)y * 0x85ebca6bu) + 0x7feb352du)) * 16777619) & int.MaxValue;
}

/// <summary>
/// The hills just past the native tile, out to about 900 m, in the picture pass only: nothing walks or drives there and
/// they cast no shadow. Heights are the terrain lot's 4 m posts, with small rock relief deduced from the photo's shading;
/// tones are the photo's, every metre. The renderer's own distant terrain stays behind them.
/// </summary>
internal sealed class SiteAround
{
    /// <param name="Relief">Centimetres, 16 bits, one post per metre, rows going south.</param>
    /// <param name="Tone">1 % steps, 100 for the tile's median brightness.</param>
    /// <param name="Matter">High four bits: dark sand. Low four: how rough the photo is.</param>
    /// <param name="Reach">Metres from the visit's start.</param>
    /// <param name="Seen">1 for each block of 32 m that a walker on the tile could see.</param>
    internal sealed record Description(string Relief, string Tone, string Matter, string Seen, int Side, float FirstX, float FirstZ, float Reach = 900);

    private const int Block = 32;      // metres
    private readonly Description file;
    private readonly short[] relief;
    private readonly byte[] tone, matter, seen;
    private readonly int blocks;

    public SiteAround(Description file, PinnedFolder held)
    {
        this.file = file;
        byte[] Read(string name, long length) => held.Bytes(name) is var bytes && bytes.Length == length ? bytes : throw new InvalidDataException($"{name} does not hold {length} bytes");
        var posts = (long)file.Side * file.Side;
        blocks = (file.Side + Block - 1) / Block;
        relief = MemoryMarshal.Cast<byte, short>(Read(file.Relief, 2 * posts)).ToArray();
        (tone, matter, seen) = (Read(file.Tone, posts), Read(file.Matter, posts), Read(file.Seen, (long)blocks * blocks));
    }

    private int At(int column, int row) => (Math.Clamp(row, 0, file.Side - 1) * file.Side) + Math.Clamp(column, 0, file.Side - 1);

    public void Add(List<Vertex> mesh, Func<float, float, float?> ground)
    {
        var (startColumn, startRow) = ((int)MathF.Round(-file.FirstX), (int)MathF.Round(-file.FirstZ));
        var lift = ground(startColumn + file.FirstX, -(startRow + file.FirstZ))!.Value - (relief[At(startColumn, startRow)] / 100f);
        for (var row = 0; row < blocks; row++)
            for (var column = 0; column < blocks; column++)
            {
                if (seen[(row * blocks) + column] == 0) continue;
                var (c0, r0) = (column * Block, row * Block);
                var near = new Vector2(Math.Clamp(-file.FirstX, c0, c0 + Block) + file.FirstX, Math.Clamp(-file.FirstZ, r0, r0 + Block) + file.FirstZ).Length();
                if (near > file.Reach) continue;
                var step = near < 300 ? 1 : near < 420 ? 2 : near < 900 ? 4 : 8;
                if (step == 2 && Rough(c0, r0) > .12f) step = 1;
                if (step == 4 && Rough(c0, r0) > .12f && near < 700) step = 2;
                AddBlock(mesh, ground, lift, c0, r0, step);
            }
    }

    private float Rough(int c0, int r0)
    {
        var sum = 0f;
        for (var r = 2; r < Block; r += 4) for (var c = 2; c < Block; c += 4) sum += (matter[At(c0 + c, r0 + r)] & 15) / 15f;
        return sum / (Block / 4 * Block / 4);
    }

    private void AddBlock(List<Vertex> mesh, Func<float, float, float?> ground, float lift, int c0, int r0, int step)
    {
        var count = Block / step;
        var posts = new Vertex[(count + 1) * (count + 1)];
        for (var r = 0; r <= count; r++)
            for (var c = 0; c <= count; c++)
            {
                var (column, row) = (Math.Min(c0 + (c * step), file.Side - 1), Math.Min(r0 + (r * step), file.Side - 1));
                float High(int x, int y) => relief[At(x, y)] / 100f;
                var normal = Vector3.Normalize(new Vector3(High(column - step, row) - High(column + step, row), 2 * step, High(column, row - step) - High(column, row + step)));
                // A coarser post takes the mean around it, so that nothing beats against the picture's own grid.
                float light = 0, sand = 0, rough = 0;
                for (var y = 0; y < step; y++) for (var x = 0; x < step; x++) { var at = At(column + x - (step / 2), row + y - (step / 2)); light += tone[at]; sand += matter[at] >> 4; rough += matter[at] & 15; }
                var share = 1f / (step * step);
                posts[(r * (count + 1)) + c] = new(new(column + file.FirstX, High(column, row) + lift, row + file.FirstZ), normal,
                    PebbleLayout.GroundColor * new Vector3(light * share / 100, -.05f - (rough * share / 15), 1 - (sand * share / 15)));
            }
        for (var r = 0; r < count; r++)
            for (var c = 0; c < count; c++)
            {
                var (a, b, d, e) = (posts[(r * (count + 1)) + c], posts[(r * (count + 1)) + c + 1], posts[((r + 1) * (count + 1)) + c], posts[((r + 1) * (count + 1)) + c + 1]);
                // The tile carries its own ground.
                if (ground(a.Position.X, -a.Position.Z) is not null && ground(e.Position.X, -e.Position.Z) is not null && ground(b.Position.X, -b.Position.Z) is not null && ground(d.Position.X, -d.Position.Z) is not null) continue;
                mesh.AddRange([a, d, e, a, e, b]);
            }
    }
}

/// <summary>Invented stones: a ball cut by random planes, then roughened. No two seeds give the same one.</summary>
internal static class StoneShapes
{
    private static readonly Lazy<(Vector3[] Points, int[] Faces)[]> Balls = new(() => [.. Enumerable.Range(0, 4).Select(Ball)]);
    private static readonly ConcurrentDictionary<(int Shape, int Level), Vertex[]> Cache = new();
    private const int Shapes = 48;
    private const int Kinds = 1000; // shapes from here on: blocks, slabs, wedges and worn stones, for settled sites

    /// <summary>
    /// A vertex's colour carries what the shader needs: x a tone from 0 to 1, y the height from the ground (0) to the
    /// top (1), z 2 for a dense stone and 3 for a pitted one. No ground vertex has a blue above its red.
    /// </summary>
    public static void Add(List<Vertex> mesh, OrbitalDress.Stone stone, int level, Func<float, float, float?> ground)
    {
        var random = new Random(stone.Seed);
        var shape = Cache.GetOrAdd((random.Next(Shapes) + (stone.Sunk >= 0 ? Kinds : 0), level), key => key.Shape >= Kinds ? MakeKind(key.Shape, key.Level) : Make(key.Shape, key.Level));
        var tall = stone.Width * stone.Height * (.36f + (.34f * random.NextSingle()));  // what stands above the ground, about half the width
        var deep = tall * (.15f + (.45f * random.NextSingle()));         // and what is buried
        if (stone.Sunk >= 0) deep = tall * stone.Sunk / (1 - (.5f * stone.Sunk));
        if (ground(stone.Place.X, -stone.Place.Y) is not { } up) return;
        var frame = Matrix4x4.CreateRotationY(MathF.Tau * random.NextSingle()) * Matrix4x4.CreateFromAxisAngle(Vector3.UnitX, .24f * (random.NextSingle() - .5f));
        var scale = new Vector3(stone.Width, tall + deep, stone.Width);
        var tone = random.NextSingle();
        if (stone.Light >= 0) tone = stone.Light;
        var family = random.NextSingle() < .4f ? 3f : 2f; // porous and dense blocks lie side by side in the lander's photos
        var middle = new Vector3(stone.Place.X, up + tall - ((tall + deep) / 2), stone.Place.Y);
        foreach (var v in shape)
        {
            var at = middle + Vector3.Transform(v.Position * scale, frame);
            mesh.Add(new(at, Vector3.Normalize(Vector3.TransformNormal(v.Normal / scale, frame)), new(tone, Math.Clamp((at.Y - up) / tall, 0, 1), family)));
        }
    }

    private static Vertex[] MakeKind(int seed, int level) => Make(seed, level, (seed % 48) switch { < 20 => 1, < 32 => 2, < 40 => 3, _ => 4 });

    // kind 0: the first sites' stones. 1: broken blocks. 2: slabs with stepped beds. 3: wedges. 4: worn round.
    private static Vertex[] Make(int seed, int level, int kind = 0)
    {
        var random = new Random(4001 + seed);
        float Next(float a, float b) => float.Lerp(a, b, random.NextSingle());
        Vector3 Direction() { var y = Next(-1, 1); var (s, c) = MathF.SinCos(Next(0, MathF.Tau)); var r = MathF.Sqrt(1 - (y * y)); return new(r * c, y, r * s); }
        var planes = Enumerable.Range(0, random.Next(9, 17)).Select(_ => (Normal: Direction(), Reach: Next(.58f, .95f))).ToArray();
        var sharp = Next(9, 26);
        var squash = new Vector3(1, 1, Next(.62f, .95f));
        if (kind is 1 or 2 or 3)
        {
            // Rock breaks along a few joints: three pairs of nearly square faces, then a few corners knocked off.
            var turn = Matrix4x4.CreateFromYawPitchRoll(Next(0, MathF.Tau), kind == 3 ? Next(.35f, .8f) : Next(-.12f, .12f), Next(-.15f, .15f));
            (Vector3, float) Face(Vector3 n, float reach) => (Vector3.Normalize(Vector3.TransformNormal(n + (.22f * Direction()), turn)), reach);
            planes = [Face(Vector3.UnitX, Next(.55f, .8f)), Face(-Vector3.UnitX, Next(.55f, .8f)), Face(Vector3.UnitZ, Next(.45f, .75f)), Face(-Vector3.UnitZ, Next(.45f, .75f)), Face(Vector3.UnitY, Next(.45f, .65f)), Face(-Vector3.UnitY, .7f),
                .. Enumerable.Range(0, random.Next(3, 8)).Select(_ => (Direction(), Next(.68f, .95f)))];
            sharp = Next(26, 60);
            squash = new(1, 1, Next(.55f, .95f));
        }
        var shift = 10 * Direction();
        var (points, faces) = Balls.Value[level];
        var places = points.Select(d =>
        {
            // A soft minimum over the planes: edges worn round, not knife sharp.
            var sum = 1f;
            foreach (var (normal, reach) in planes) { var facing = Vector3.Dot(d, normal); if (facing > .05f) sum += MathF.Pow(facing / reach, sharp); }
            var radius = MathF.Pow(sum, -1 / sharp) * (1 + (.16f * Noise((d * 1.7f) + shift)) + (.09f * Noise((d * 4.1f) - shift)) + (level > 1 ? .045f * Noise((d * 9.3f) + shift) : 0));
            if (kind is 1 or 2 or 3) radius = MathF.Pow(sum, -1 / sharp) * (1 + (.07f * Noise((d * 2.3f) + shift)) + (.05f * Noise((d * 5.3f) - shift)) + (level > 1 ? .04f * Noise((d * 11f) + shift) : 0));
            var place = d * radius * squash;
            if (kind is 1 or 2 or 3 && d.Y < .1f) place *= new Vector3(1 + (.42f * MathF.Min(.1f - d.Y, .7f)), 1, 1 + (.42f * MathF.Min(.1f - d.Y, .7f))); // broad at the foot
            // Beds: some stick out, some are eaten back.
            if (kind == 2 && level > 0) { var bed = Noise(new(shift.X, (place.Y * 6.5f) + shift.Y + (.5f * Noise(d * 1.9f)), shift.Z)); place *= new Vector3(1 + (.13f * bed), 1, 1 + (.13f * bed)); }
            return place;
        }).ToArray();
        var low = places.Aggregate(Vector3.Min);
        var high = places.Aggregate(Vector3.Max);
        var wide = MathF.Max(high.X - low.X, high.Z - low.Z);
        for (var i = 0; i < places.Length; i++) places[i] = (places[i] - ((low + high) / 2)) / new Vector3(wide, high.Y - low.Y, wide);
        var smooth = new Vector3[places.Length];
        for (var i = 0; i < faces.Length; i += 3)
        {
            var n = Vector3.Cross(places[faces[i + 1]] - places[faces[i]], places[faces[i + 2]] - places[faces[i]]);
            for (var c = 0; c < 3; c++) smooth[faces[i + c]] += n;
        }
        var mesh = new Vertex[faces.Length];
        for (var i = 0; i < faces.Length; i += 3)
        {
            var flat = Vector3.Normalize(Vector3.Cross(places[faces[i + 1]] - places[faces[i]], places[faces[i + 2]] - places[faces[i]]));
            for (var c = 0; c < 3; c++) mesh[i + c] = new(places[faces[i + c]], Vector3.Normalize(Vector3.Lerp(flat, Vector3.Normalize(smooth[faces[i + c]]), level == 0 ? 1f : level == 1 ? .8f : kind is 1 or 2 or 3 ? .35f : .6f)), default);
        }
        return mesh;
    }

    // An icosahedron, each face cut in four once per level: 20, 80, 320, 1280 triangles.
    private static (Vector3[], int[]) Ball(int level)
    {
        var g = (1 + MathF.Sqrt(5)) / 2;
        List<Vector3> points = [.. new Vector3[] { new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1) }.Select(Vector3.Normalize)];
        int[] faces = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        for (var l = 0; l < level; l++)
        {
            var middles = new Dictionary<(int, int), int>();
            int Middle(int a, int b)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!middles.TryGetValue(key, out var at)) { at = points.Count; points.Add(Vector3.Normalize(points[a] + points[b])); middles[key] = at; }
                return at;
            }
            var finer = new List<int>(faces.Length * 4);
            for (var i = 0; i < faces.Length; i += 3)
            {
                var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
                var (ab, bc, ca) = (Middle(a, b), Middle(b, c), Middle(c, a));
                finer.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            faces = [.. finer];
        }
        return ([.. points], faces);
    }

    internal static float Noise(Vector3 p)
    {
        var (x, y, z) = ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
        var f = p - new Vector3(x, y, z);
        f = f * f * (new Vector3(3) - (2 * f));
        float At(int a, int b, int c) => (OrbitalDress.Mix(OrbitalDress.Mix(x + a, y + b), z + c) % 65536 / 32768f) - 1;
        float Row(int b, int c) => float.Lerp(At(0, b, c), At(1, b, c), f.X);
        return float.Lerp(float.Lerp(Row(0, 0), Row(1, 0), f.Y), float.Lerp(Row(0, 1), Row(1, 1), f.Y), f.Z);
    }
}

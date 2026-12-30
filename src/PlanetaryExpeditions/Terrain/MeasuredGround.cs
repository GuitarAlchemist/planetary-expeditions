using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE. A square of ground measured in a rover's stereo photos, every 2 cm, that takes the place of the 1 m tile there. It is
/// not laid over the tile: the tile's own cells are left out, because the measured ground sometimes lies below them.
/// It is ground, never a rock: it says how high the soil is, for a camera, a wheel or a foot. What was measured, deduced,
/// filled and invented stays told apart, post by post.
/// </summary>
internal sealed class MeasuredGround
{
    public const string Schema = "planetary-measured-ground/1";
    /// <summary>1 paints each part of the square by where it comes from.</summary>
    public const string StatesVariable = "PLANETARY_MEASURED_GROUND_STATES";
    public const byte Tile = 0, Measured = 1, Filled = 2, Joined = 3, Sown = 4;
    private const byte Common = 8; // invented sand near the border, drawn by the ground's common look so that no line shows
    private const int Block = 16; // posts on a side of a block, which is drawn with one step
    private const float SeenSlack = .003f, FarSlack = .008f; // metres a coarser step may be off: where the photos see slab from sand, and elsewhere
    private const float Skirt = .06f;

    private readonly float[] _up;
    private readonly byte[] _state, _slabs, _tone, _sky;
    private readonly int _size;
    private readonly double _east, _north, _step;
    private readonly Func<float, float, float?> _tile;
    private readonly float _west, _eastEnd, _northEnd, _south;

    private MeasuredGround(float[] up, byte[] state, byte[] slabs, byte[] tone, byte[] sky, int size, double east, double north, double step, Func<float, float, float?> tile, (float West, float East, float South, float North) edges, string glsl) =>
        (_up, _state, _slabs, _tone, _sky, _size, _east, _north, _step, _tile, (_west, _eastEnd, _south, _northEnd), Glsl) = (up, state, slabs, tone, sky, size, east, north, step, tile, edges, glsl);

    /// <summary>The sharp slabs and the gravel seen in the photo, for the eye only: off unless 1, until a real card has timed them.</summary>
    public const string DetailVariable = "PLANETARY_MEASURED_GROUND_DETAIL";

    /// <summary>The files of that detail, over the place's own, which stay as they are.</summary>
    public const string DetailFolder = "affine";

    // The light shared by every place, a lot of its own. Where it is on, this place gives up the brightness it chose for itself: never both.
    private const string SharedLightVariable = "PLANETARY_CLEAR_LIGHT";

    public static bool Detailed => Environment.GetEnvironmentVariable(DetailVariable) switch
    {
        null or "" or "0" => false, "1" => true,
        var other => throw new InvalidDataException($"{DetailVariable}='{other}': use 0 or 1."),
    };

    /// <summary>One of the two maps of what the photos show: RGBA, every mip, the layers of a level side by side. For the picture only: Height never reads them.</summary>
    internal sealed record Map(string Name, int Size, int Layers, byte[] Texels);

    /// <summary>Every 4 mm where the photo is close enough, then every 2 cm for all it saw. Empty for a place without them.</summary>
    public IReadOnlyList<Map> Maps { get; private init; } = [];

    /// <summary>What the drawn sky's colour is multiplied by here, as GLSL; empty where the place says nothing. The light on the ground does not change.</summary>
    public string SkyHue { get; private init; } = "";

    /// <summary>This place's own exposure, CHOSEN beside the photo; 1 where it asks for none, or where the shared light is on.</summary>
    public float Exposure { get; private init; } = 1;

    /// <summary>Settings of its look, for s5-sol-mesure.glsl, or s5-sol-detail.glsl with <see cref="Maps"/>.</summary>
    public string Glsl { get; }

    public required LightingSettings Sun { get; init; }

    public required (Vector3 Eye, Vector3 Axis, float FieldOfView) Photo { get; init; }

    public required Vector2 Rover { get; init; } // east, north: the middle of the rover at that stop

    public (float West, float East, float South, float North) Edges => (_west, _eastEnd, _south, _northEnd);

    /// <exception cref="InvalidDataException">The folder is not whole, or was not made for this very tile.</exception>
    public static MeasuredGround Load(PinnedFolder held, TerrainTile tile, string tileSamples)
    {
        using var file = JsonDocument.Parse(held.Bytes("ground.json"));
        var root = file.RootElement;
        InvalidDataException No(string why) => new($"measured ground: {why}");
        string Text(string name) => root.GetProperty(name).GetString() ?? throw No($"{name} is missing");
        if (Text("schema") != Schema) throw No("unknown schema");
        if (Text("units") != "metre" || Text("frame") != "east-up-south-from-anchor") throw No("units or frame do not match the engine's");
        if (Text("tileSha256") != tileSamples || tile.SamplesSha256 != tileSamples) throw No("made for another terrain tile");
        var (size, step) = (root.GetProperty("size").GetInt32(), root.GetProperty("step").GetDouble());
        if (size is < 64 or > 4096 || step is not (>= .005 and <= .1)) throw No("the size or the step is out of range");
        var files = root.GetProperty("files");
        byte[] Bytes(string name, int each)
        {
            var bytes = held.Bytes(name);
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != files.GetProperty(name).GetProperty("sha256").GetString()) throw No($"{name} is not the file the place was made with");
            return bytes.Length == size * size * each ? bytes : throw No($"{name} has another size");
        }

        var up = MemoryMarshal.Cast<byte, float>(Bytes("ground.f32", sizeof(float))).ToArray();
        var (state, slabs, tone, sky) = (Bytes("ground-state.u8", 1), Bytes("ground-slabs.u8", 1), Bytes("ground-tone.u8", 1), Bytes("ground-sky.u8", 1));
        if (!up.All(float.IsFinite)) throw No("a height is not a number");
        if (state.Any(s => s > Sown) || slabs.Any(s => s > Common)) throw No("a post has an unknown state");
        if (state.Count(s => s == Measured) != root.GetProperty("measuredCells").GetInt32()) throw No("the measured posts are not all there");
        for (var i = 0; i < state.Length; i++) if (slabs[i] is >= 1 and <= 4 != (state[i] == Measured)) throw No("a post says it was seen where nothing was measured, or the other way round");

        var cells = root.GetProperty("tileCells");
        int Cell(string name) => cells.GetProperty(name).GetInt32();
        var (low, high) = (tile.Post(Cell("firstColumn"), Cell("lastRow")), tile.Post(Cell("lastColumn"), Cell("firstRow")));
        var (east, north) = (root.GetProperty("firstEast").GetDouble(), root.GetProperty("firstNorth").GetDouble());
        if (!(low.X >= east && high.X <= east + ((size - 1) * step) && high.Y <= north && low.Y >= north - ((size - 1) * step) && low.X < high.X && low.Y < high.Y)) throw No("the square is not inside its own grid");

        float[] Three(JsonElement e, string name) => e.GetProperty(name).EnumerateArray().Select(v => v.GetSingle()).ToArray() is { Length: 3 } v && v.All(float.IsFinite) ? v : throw No($"{name} is not three numbers");
        string Color(string name) => Three(root, name) is var c && c.All(v => v is > 0 and < 1) ? $"vec3({string.Join(", ", c.Select(v => v.ToString("0.0####", CultureInfo.InvariantCulture)))})" : throw No($"{name} is not a colour");
        var share = root.GetProperty("slabShare").GetSingle();
        if (share is not (> 0 and < 1)) throw No("the share of slabs is out of range");
        var states = Environment.GetEnvironmentVariable(StatesVariable) == "1" ? 1 : 0;
        var glsl = string.Create(CultureInfo.InvariantCulture, $"const vec3 SOL_SLAB = {Color("slabColor")};\nconst vec3 SOL_SAND = {Color("sandColor")};\nconst float SOL_SHARE = {share:0.0###};\nconst int SOL_STATES = {states};\n");
        // The detail for the eye. A folder without it keeps the picture it had, by the shader it had.
        var maps = new List<Map>();
        if (root.TryGetProperty("detail", out var detail))
        {
            void Detail(string part, string name, int layers, string constant)
            {
                var map = detail.GetProperty(part);
                var (texels, texel, west, top) = (map.GetProperty("size").GetInt32(), map.GetProperty("step").GetSingle(), map.GetProperty("west").GetSingle(), map.GetProperty("north").GetSingle());
                if (texels is < 64 or > 4096 || map.GetProperty("layers").GetInt32() != layers || !(texel is >= .001f and <= .1f)) throw No($"{name} has a size, a step or layers out of range");
                var width = texels * texel;
                if (!(west >= east - step && west + width <= east + (size * step) + texel && top <= north + step && top - width >= north - (size * step) - texel)) throw No($"{name} lies outside the square");
                var bytes = held.Bytes(name);
                if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != files.GetProperty(name).GetProperty("sha256").GetString()) throw No($"{name} is not the file the place was made with");
                var whole = 0L;
                for (var edge = texels; ; edge /= 2)
                {
                    whole += (long)edge * edge * layers * 4;
                    if (edge == 1) break;
                }

                if (bytes.Length != whole) throw No($"{name} has another size");
                glsl += string.Create(CultureInfo.InvariantCulture, $"const vec4 {constant} = vec4({west:0.0#####}, {-top:0.0#####}, {width:0.0#####}, {texel:0.0#####});\n");
                maps.Add(new(name, texels, layers, bytes));
            }

            Detail("fine", "ground-fine.rgba8", 2, "SOL_FINE");
            Detail("seen", "ground-seen.rgba8", 1, "SOL_SEEN");
            glsl += $"const float SOL_SOWN = {(detail.GetProperty("inventedPebbles").GetBoolean() ? "1.0" : "0.0")};\n";
        }

        string Hue()
        {
            if (!root.TryGetProperty("skyHue", out _)) return "";
            var hue = Three(root, "skyHue");
            return hue.All(v => v is >= .5f and <= 2) ? string.Create(CultureInfo.InvariantCulture, $" * vec3({hue[0]:0.0###}, {hue[1]:0.0###}, {hue[2]:0.0###})") : throw No("the sky's hue is out of range");
        }

        float Own()
        {
            if (!root.TryGetProperty("exposure", out var asked)) return 1;
            var own = asked.GetSingle();
            if (own is not (>= .5f and <= 4)) throw No("its exposure is out of range");
            return Environment.GetEnvironmentVariable(SharedLightVariable) is null or "" or "0" or "off" ? own : 1;
        }

        var (sun, camera, rover) = (root.GetProperty("sun"), root.GetProperty("camera"), root.GetProperty("rover"));
        var (eye, axis) = (Three(camera, "enu"), Three(camera, "axis"));
        var ground = new MeasuredGround(up, state, slabs, tone, sky, size, east, north, step, tile.DrawnHeight, (low.X, high.X, low.Y, high.Y), glsl)
        {
            Sun = new(sun.GetProperty("azimuth").GetDouble(), sun.GetProperty("elevation").GetDouble()),
            Photo = (Geometry.World(eye[0], eye[1], eye[2]), Vector3.Normalize(Geometry.World(axis[0], axis[1], axis[2])), float.DegreesToRadians(camera.GetProperty("fieldOfView")[1].GetSingle())),
            Maps = maps, SkyHue = Hue(), Exposure = Own(),
            Rover = new(rover.GetProperty("east").GetSingle(), rover.GetProperty("north").GetSingle()),
        };
        var worst = ground.EdgeGap();
        return worst <= .02f ? ground : throw No(FormattableString.Invariant($"its edge is {worst * 100:F0} cm off the tile's"));
    }

    /// <summary>The soil's height: the 2 cm grid inside the square, the drawn tile outside.</summary>
    public float? Height(float east, float north)
    {
        if (!Inside(east, north)) return _tile(east, north);
        var (x, y) = ((east - _east) / _step, (_north - north) / _step);
        var (c, r) = (Math.Clamp((int)x, 0, _size - 2), Math.Clamp((int)y, 0, _size - 2));
        var (u, v) = ((float)(x - c), (float)(y - r));
        return float.Lerp(float.Lerp(_up[At(c, r)], _up[At(c + 1, r)], u), float.Lerp(_up[At(c, r + 1)], _up[At(c + 1, r + 1)], u), v);
    }

    /// <summary>Where the nearest post comes from, or null outside the square.</summary>
    public byte? State(float east, float north) => Inside(east, north) ? _state[At((int)Math.Round((east - _east) / _step), (int)Math.Round((_north - north) / _step))] : null;

    public bool Inside(float east, float north) => east >= _west && east <= _eastEnd && north >= _south && north <= _northEnd;

    /// <summary>The tile's own triangles without the ones the square takes the place of.</summary>
    public Vertex[] Cut(Vertex[] tile)
    {
        var kept = new List<Vertex>(tile.Length);
        for (var i = 0; i < tile.Length; i += 3)
        {
            var middle = (tile[i].Position + tile[i + 1].Position + tile[i + 2].Position) / 3;
            if (!Inside(middle.X, -middle.Z)) kept.AddRange(tile.AsSpan(i, 3));
        }

        return [.. kept];
    }

    /// <summary>Largest difference between the grid and the drawn tile along the edge, in metres.</summary>
    public float EdgeGap()
    {
        float worst = 0;
        for (var i = 0; i <= 1000; i++)
        {
            var (e, n) = (float.Lerp(_west, _eastEnd, i / 1000f), float.Lerp(_south, _northEnd, i / 1000f));
            foreach (var (a, b) in new[] { (e, _south), (e, _northEnd), (_west, n), (_eastEnd, n) })
                worst = MathF.Max(worst, MathF.Abs(Height(a, b)!.Value - (_tile(a, b) ?? float.NaN)) is var gap && float.IsFinite(gap) ? gap : float.MaxValue);
        }

        return worst;
    }

    /// <summary>
    /// The square's triangles: every 2 cm where the relief asks for it, up to 16 cm where it is even. The posts on the border lie on the
    /// tile's own edge; a short skirt and a floor hide what rounding leaves open. Red, green, blue and the normal's length are not what they seem: see s5-sol-mesure.glsl.
    /// </summary>
    /// <returns>All the triangles; the last <c>Common</c> of their corners wear the common ground's look.</returns>
    public (Vertex[] Corners, int Common) Mesh()
    {
        var (xs, ys) = (Posts(_east, _step, _west, _eastEnd), Posts(-_north, _step, -_northEnd, -_south));
        var (wide, tall) = ((xs.Length - 2) / Block + 1, (ys.Length - 2) / Block + 1);
        var grid = new Vertex[xs.Length * ys.Length];
        Parallel.For(0, ys.Length, y =>
        {
            for (var x = 0; x < xs.Length; x++) grid[(y * xs.Length) + x] = Post(xs, ys, x, y);
        });
        var steps = new int[wide * tall];
        Parallel.For(0, steps.Length, b => steps[b] = Step(grid, xs, ys, (b % wide) * Block, (b / wide) * Block));
        var (mesh, common) = (new List<Vertex>(6_000_000), new List<Vertex>(1_000_000));
        for (var by = 0; by < tall; by++)
            for (var bx = 0; bx < wide; bx++)
            {
                var step = steps[(by * wide) + bx];
                AddFloor(common, grid, xs.Length, ys.Length, bx * Block, by * Block);
                var (x0, y0) = (bx * Block, by * Block);
                var (x1, y1) = (Math.Min(x0 + Block, xs.Length - 1), Math.Min(y0 + Block, ys.Length - 1));
                int Beside(int dx, int dy) => bx + dx >= 0 && bx + dx < wide && by + dy >= 0 && by + dy < tall ? Math.Max(step, steps[((by + dy) * wide) + bx + dx]) : step;
                var (west, east, north, south) = (Beside(-1, 0), Beside(1, 0), Beside(0, -1), Beside(0, 1));
                Vertex Take(int x, int y)
                {
                    // On a side shared with a coarser block the post lies on that block's own line, so no crack opens.
                    if (x == x0 && west > step && y != y0 && y != y1) return Along(true, x, y, y0, y1, west);
                    if (x == x1 && east > step && y != y0 && y != y1) return Along(true, x, y, y0, y1, east);
                    if (y == y0 && north > step && x != x0 && x != x1) return Along(false, x, y, x0, x1, north);
                    if (y == y1 && south > step && x != x0 && x != x1) return Along(false, x, y, x0, x1, south);
                    return grid[(y * xs.Length) + x];
                }

                Vertex Along(bool down, int x, int y, int from, int to, int coarse)
                {
                    var at = down ? y : x;
                    var (a, b) = (from + ((at - from) / coarse * coarse), Math.Min(from + (((at - from) / coarse) + 1) * coarse, to));
                    var own = grid[(y * xs.Length) + x];
                    if (a == at) return own;
                    var (p, q) = down ? (grid[(a * xs.Length) + x], grid[(b * xs.Length) + x]) : (grid[(y * xs.Length) + a], grid[(y * xs.Length) + b]);
                    var part = down ? (own.Position.Z - p.Position.Z) / (q.Position.Z - p.Position.Z) : (own.Position.X - p.Position.X) / (q.Position.X - p.Position.X);
                    return own with { Position = own.Position with { Y = float.Lerp(p.Position.Y, q.Position.Y, part) } };
                }

                for (var y = y0; y < y1; y += step)
                    for (var x = x0; x < x1; x += step)
                    {
                        var (right, below) = (Math.Min(x + step, x1), Math.Min(y + step, y1));
                        var (a, b, c, d) = (Take(x, y), Take(right, y), Take(right, below), Take(x, below));
                        Add(a, b, c);
                        Add(a, c, d);
                    }
            }

        AddSkirt(common, grid, xs.Length, ys.Length);
        return ([.. mesh, .. common], common.Count);

        void Add(Vertex a, Vertex b, Vertex c)
        {
            if (a.Color.Y == 1 && b.Color.Y == 1 && c.Color.Y == 1) common.AddRange([Bare(a), Bare(b), Bare(c)]);
            else mesh.AddRange([a, b, c]);
        }
    }

    // The grid's own posts strictly inside, with the tile's line at both ends.
    private static double[] Posts(double first, double step, double low, double high)
    {
        var from = (int)Math.Floor(((low - first) / step) + .25) + 1;
        var to = (int)Math.Ceiling(((high - first) / step) - .25) - 1;
        return [low, .. Enumerable.Range(from, to - from + 1).Select(i => first + (i * step)), high];
    }

    private Vertex Post(double[] xs, double[] ys, int x, int y)
    {
        var (east, north) = (Math.Clamp((float)xs[x], _west, _eastEnd), Math.Clamp((float)-ys[y], _south, _northEnd));
        var edge = x == 0 || y == 0 || x == xs.Length - 1 || y == ys.Length - 1;
        var up = edge ? _tile(Math.Clamp(east, _west + 1e-4f, _eastEnd - 1e-4f), Math.Clamp(north, _south + 1e-4f, _northEnd - 1e-4f)) ?? Height(east, north)!.Value : Height(east, north)!.Value;
        var h = (float)_step;
        float Near(float e, float n) => Height(Math.Clamp(e, _west, _eastEnd), Math.Clamp(n, _south, _northEnd))!.Value;
        var normal = edge ? new Vector3(-Slope(east, north, .5f, 0), 1, Slope(east, north, 0, .5f)) : new Vector3(-(Near(east + h, north) - Near(east - h, north)) / (2 * h), 1, (Near(east, north + h) - Near(east, north - h)) / (2 * h));
        var at = At((int)Math.Clamp(Math.Round((east - _east) / _step), 0, _size - 1), (int)Math.Clamp(Math.Round((_north - north) / _step), 0, _size - 1));
        return new(Geometry.World(east, north, up), Vector3.Normalize(normal) * MathF.Max(.2f, _sky[at] / 255f), new(_slabs[at] is 2 or 4 or 6 ? 1 : 0, _slabs[at] / 8f, _tone[at] / 255f));

        float Slope(float e, float n, float de, float dn) => ((_tile(e + de, n + dn) ?? up) - (_tile(e - de, n - dn) ?? up)) / (2 * (de + dn));
    }

    // The widest step that stays within the slack of the relief and does not blur an edge of a slab.
    private int Step(Vertex[] grid, double[] xs, double[] ys, int x0, int y0)
    {
        var (x1, y1) = (Math.Min(x0 + Block, xs.Length - 1), Math.Min(y0 + Block, ys.Length - 1));
        var width = xs.Length;
        bool edge = false, seen = false;
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var v = grid[(y * width) + x];
                edge |= v.Color.X > 0 != grid[(y0 * width) + x0].Color.X > 0 || v.Color.Y == 1 != (grid[(y0 * width) + x0].Color.Y == 1);
                seen |= v.Color.Y is > 0 and < .3f;
            }

        foreach (var step in edge ? [2] : (int[])[8, 4, 2])
        {
            if (Fits(step, seen ? SeenSlack : FarSlack)) return step;
        }

        return 1;

        bool Fits(int step, float slack)
        {
            for (var y = y0; y < y1; y += step)
                for (var x = x0; x < x1; x += step)
                {
                    var (right, below) = (Math.Min(x + step, x1), Math.Min(y + step, y1));
                    var (a, b, c, d) = (Up(x, y), Up(right, y), Up(right, below), Up(x, below));
                    for (var v = y; v <= below; v++)
                        for (var u = x; u <= right; u++)
                        {
                            var (s, t) = ((u - x) / (float)(right - x), (v - y) / (float)(below - y));
                            var drawn = s >= t ? a + ((b - a) * s) + ((c - b) * t) : a + ((c - d) * s) + ((d - a) * t);
                            if (MathF.Abs(drawn - Up(u, v)) > slack) return false;
                        }
                }

            return true;
        }

        float Up(int x, int y) => grid[(y * width) + x].Position.Y;
    }

    private static Vertex Bare(Vertex v) => v with { Color = PebbleLayout.GroundColor, Normal = Vector3.Normalize(v.Normal) };

    // One flat piece under each block, just below its lowest post: rounding can leave a pixel open between two blocks, and the sky showed through.
    private static void AddFloor(List<Vertex> mesh, Vertex[] grid, int wide, int tall, int x0, int y0)
    {
        var (x1, y1, low) = (Math.Min(x0 + Block, wide - 1), Math.Min(y0 + Block, tall - 1), float.MaxValue);
        for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) low = MathF.Min(low, grid[(y * wide) + x].Position.Y);
        Vertex At(int x, int y) => Bare(grid[(y * wide) + x]) with { Position = grid[(y * wide) + x].Position with { Y = low - .01f }, Normal = Vector3.UnitY };
        Geometry.AddQuad(mesh, At(x0, y0), At(x1, y0), At(x1, y1), At(x0, y1));
    }

    private static void AddSkirt(List<Vertex> mesh, Vertex[] grid, int wide, int tall)
    {
        void Hang(Vertex a, Vertex b) => Geometry.AddQuad(mesh, Bare(a), Bare(b), Bare(b) with { Position = b.Position - new Vector3(0, Skirt, 0) }, Bare(a) with { Position = a.Position - new Vector3(0, Skirt, 0) });
        for (var x = 0; x + 1 < wide; x++)
        {
            Hang(grid[x + 1], grid[x]);
            Hang(grid[((tall - 1) * wide) + x], grid[((tall - 1) * wide) + x + 1]);
        }

        for (var y = 0; y + 1 < tall; y++)
        {
            Hang(grid[y * wide], grid[(y + 1) * wide]);
            Hang(grid[((y + 1) * wide) + wide - 1], grid[(y * wide) + wide - 1]);
        }
    }

    private int At(int column, int row) => (row * _size) + column;
}

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE, off unless PLANETARY_SITE_BRICKS names a folder. What the bricks read in the photos of one site: ground
/// tone, share of rock, height of the large ripples, and standing stones. For the light only. The terrain's own mesh,
/// what feet and wheels touch and every other place stay as they are.
/// </summary>
internal sealed class SiteBricks
{
    public const string Variable = "PLANETARY_SITE_BRICKS";
    public const string Schema = "planetary-site-bricks/2";
    private const int ShapeFloats = 7;
    private const int PlaceFloats = 13;
    private const int MostStoneVertices = 6_000_000;
    private const int DuneFloats = 6;
    private const int LedgeFloats = 9;
    private const int MostDuneVertices = 1_500_000;
    // The only constants a site may set. A name outside this list is refused, so a site file never carries code.
    internal static readonly string[] Numbers = ["SITE_ROCK_TONE", "SITE_GAIN", "SITE_HALF", "SITE_FAR_HALF", "SITE_RIPPLE_SCALE", "SITE_SLAB_SCALE",
        "SITE_SAND_LEVEL", "SITE_SLAB_LIFT", "SITE_DUST", "SITE_TINT", "SITE_SMALL_RIPPLES", "SITE_SLAB_CONTRAST", "SITE_STONE_HALF", "SITE_HOLLOW", "SITE_RIPPLE_REACH", "SITE_SHARP_FAR",
        "SITE_STONE_SLOTS", "SITE_STONE_FORM", "SITE_STONE_SKY", "SITE_FINE", "SITE_STONE_FADE",
        "SITE_SKY_LIGHT", "SITE_ROUGH", "SITE_SHEEN", "SITE_PEBBLES", "SITE_PEBBLE_SHARE", "SITE_PEBBLE_FROM"];
    // Newer settings. A folder that does not name them keeps the picture it had.
    internal static readonly string[] Newer = ["SITE_STONE_GRAIN", "SITE_STONE_FLUTES", "SITE_FLUTES_TOWARDS", "SITE_STONE_SKIRT", "SITE_STONE_TAIL", "SITE_TAIL_TOWARDS",
        "SITE_BEDS", "SITE_BED_DIP", "SITE_BED_TOWARDS", "SITE_GRAVEL", "SITE_CHIPS", "SITE_BOUNCE", "SITE_CLEAN_SAND", "SITE_FOOT_SKY", "SITE_SKY_SIDE", "SITE_RIPPLE_FAR", "SITE_STONE_SUNK", "SITE_GRAVEL_CALM", "SITE_KEEP_MEAN", "SITE_SHADE_CALM", "SITE_PEBBLE_PLANE", "SITE_PEBBLED", "SITE_SOIL_RELIEF", "SITE_COBBLES", "SITE_POLYGONS"];
    internal static readonly string[] Colors = ["SITE_SAND", "SITE_ROCK", "SITE_BARE", "SITE_DUSTY"];
    private static readonly string[] Steps = ["soil-color", "large-ripples", "slabs", "small-ripples", "stones", "far-soil"];

    // Tied to the maps: they say what the files cover, so they only change with the files.
    private static readonly string[] Fixed = ["SITE_HALF", "SITE_FAR_HALF", "SITE_STONE_HALF", "SITE_STONE_SLOTS", "SITE_PEBBLE_FROM", "SITE_START"];

    public required string Id { get; init; }
    /// <summary>Everything a live change leaves alone: tile, files, shapes and the constants tied to them.</summary>
    public required string Kept { get; init; }
    public required string Glsl { get; init; }
    /// <summary>What the place asks its SITE_GAIN to be multiplied by, live changes included. 1: the brightness read from orbit, as everywhere.</summary>
    public float Exposure { get; private init; } = 1;
    public required Map Near { get; init; }
    public required Map Far { get; init; }
    public required Map StoneCells { get; init; }
    public required Vertex[] Stones { get; init; }
    /// <summary>Small dunes, drawn over the terrain and never part of it: for the eye only. Empty for a folder without them.</summary>
    public Vertex[] Dunes { get; private init; } = [];
    /// <summary>Ledges of bedrock, broken in blocks: drawn with the stones' own look, for the eye only, and never among the stones. Empty for a folder without them.</summary>
    public Vertex[] Ledges { get; private init; } = [];

    internal sealed record Map(int Size, byte[] Texels, int Layers = 1);

    /// <exception cref="InvalidDataException">The folder is not whole, or was not made for this very tile.</exception>
    public static SiteBricks Load(string folder, string tileSha256)
    {
        using var held = SitePins.OpenBricks(folder);
        return Load(held, tileSha256);
    }

    /// <summary>From files that are held open and known to the byte, the description among them. None is read again from the disk.</summary>
    public static SiteBricks Load(PinnedFolder held, string tileSha256, float exposure = 1) => Load(held, held.Bytes(SitePins.SiteFile), tileSha256, exposure);

    /// <summary>The same with the description apart, so that a check can hand over one that is wrong about files that are right.</summary>
    internal static SiteBricks Load(PinnedFolder held, byte[] description, string tileSha256, float exposure = 1)
    {
        using var file = JsonDocument.Parse(description);
        var root = file.RootElement;
        string Text(string name) => root.GetProperty(name).GetString() ?? throw new InvalidDataException($"site bricks: {name} is missing");
        if (Text("schema") != Schema) throw new InvalidDataException("site bricks: unknown schema");
        if (Text("units") != "metre" || Text("frame") != "east-up-south-from-anchor") throw new InvalidDataException("site bricks: units or frame do not match the engine's");
        if (Text("tileSha256") != tileSha256) throw new InvalidDataException("site bricks: made for another terrain tile");
        var files = root.GetProperty("files");
        byte[] Bytes(string name) => files.TryGetProperty(name, out _) ? held.Bytes(name) : throw new InvalidDataException($"site bricks: {name} is not listed");
        Map Texture(string name)
        {
            var size = files.GetProperty(name).GetProperty("size").GetInt32();
            if (size is < 16 or > 4096) throw new InvalidDataException($"site bricks: {name} has an unexpected size");
            var layers = files.GetProperty(name).TryGetProperty("layers", out var several) ? several.GetInt32() : 1;
            var texels = Bytes(name);
            // One layer: every mip follows. Several: the full size only.
            if (layers is < 1 or > 64 || (layers > 1 && texels.Length != (long)size * size * layers * 8)) throw new InvalidDataException($"site bricks: {name} does not hold the layers it names");
            return new Map(size, texels, layers);
        }

        var (glsl, constants) = (Settings(root, out var last), root.GetProperty("constants"));
        var stones = last < Array.IndexOf(Steps, "stones") ? [] : Stand(
            Floats(Bytes("stone-shapes.f32"), ShapeFloats), [.. root.GetProperty("shapes").EnumerateArray().Select(e => e.GetInt32())],
            Floats(Bytes("stones.f32"), PlaceFloats), root.GetProperty("soil").EnumerateArray().Select(Number).ToArray());
        // The shaders look for three stones a cell at most, in the first six layers, and for a stone's shape in a square of 48 texels after them.
        var (cells, shapes) = (Texture("stones.rgba16f"), root.GetProperty("shapes").GetArrayLength() - 1);
        if (constants.GetProperty("SITE_STONE_SLOTS").GetSingle() is not (1 or 2 or 3) || cells.Size / 48 is var across && cells.Layers < 6 + ((shapes + (across * across) - 1) / (across * across)))
            throw new InvalidDataException("site bricks: the map of stones does not hold the shapes it names");
        var made = new SiteBricks { Id = Text("id"), Kept = Keep(root), Glsl = Exposed(glsl, exposure), Exposure = exposure, Near = Texture("near.rgba16f"), Far = Texture("far.rgba16f"), StoneCells = cells, Stones = stones,
            Dunes = files.TryGetProperty("dunes.f32", out _) && stones.Length > 0 ? Heap(Floats(Bytes("dunes.f32"), DuneFloats), null) : [],
            Ledges = files.TryGetProperty("ledges.f32", out _) && stones.Length > 0 ? Heap(Floats(Bytes("ledges.f32"), LedgeFloats), 6) : [] };
        if (stones.Length == 0) return made; // stopped before the stones: nothing of them was read
        // Triangles as they are drawn: for the two files of the stones, once every stone is set down.
        Counted("stones.f32", stones);
        Counted("stone-shapes.f32", stones);
        if (made.Dunes.Length > 0) Counted("dunes.f32", made.Dunes);
        if (made.Ledges.Length > 0) Counted("ledges.f32", made.Ledges);
        return made;

        // The picture never depended on these numbers. Whoever reads them without the app does.
        void Counted(string name, Vertex[] drawn)
        {
            if (!files.TryGetProperty(name, out var named) || !named.TryGetProperty("triangles", out var said) || said.ValueKind != JsonValueKind.Number || !said.TryGetInt32(out var count) || count != drawn.Length / 3)
                throw new InvalidDataException($"site bricks: {name} makes {drawn.Length / 3} triangles, and its description says otherwise");
        }
    }

    /// <summary>
    /// Reads the settings again while the scene runs: the same checks as at the start, and nothing else may have changed. The maps and
    /// the stones stay the ones on the card.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not whole, or asks for more than settings.</exception>
    public string Retune(string text)
    {
        using var file = JsonDocument.Parse(text);
        if (Keep(file.RootElement) != Kept) throw new InvalidDataException("site bricks: only settings change while the scene runs; start again for new files");
        return Exposed(Settings(file.RootElement, out _), Exposure);
    }

    // One number of the settings, multiplied where the shaders read it. At 1 not a letter changes.
    private static string Exposed(string glsl, float exposure)
    {
        if (exposure == 1) return glsl;
        const string gain = "const float SITE_GAIN = ";
        var from = glsl.IndexOf(gain, StringComparison.Ordinal) + gain.Length;
        var to = glsl.IndexOf(';', from);
        return glsl[..from] + (float.Parse(glsl[from..to], CultureInfo.InvariantCulture) * exposure).ToString("0.0#####", CultureInfo.InvariantCulture) + glsl[to..];
    }

    private static string Keep(JsonElement root) => string.Join('\n', new[] { "schema", "id", "units", "frame", "tileSha256", "files", "shapes", "soil" }
        .Select(name => Plain(root.GetProperty(name))).Concat(Fixed.Select(name => root.GetProperty("constants").TryGetProperty(name, out var value) ? Plain(value) : "")));

    // The same values in the same order, whatever the spaces and line ends.
    private static string Plain(JsonElement value) => JsonSerializer.Serialize(value);

    private static float Number(JsonElement e)
    {
        var value = e.GetSingle();
        return float.IsFinite(value) && Math.Abs(value) < 1e5f ? value : throw new InvalidDataException("site bricks: a constant is out of range");
    }

    /// <summary>The settings of a place as the shaders read them. The constants alone are looked at, so a check can make some up.</summary>
    internal static string Settings(JsonElement root, out int last)
    {
        var constants = root.GetProperty("constants");
        var allowed = Numbers.Concat(Newer).Concat(Colors).Append("SITE_WIND").Append("SITE_START").ToHashSet(StringComparer.Ordinal);
        if (constants.EnumerateObject().FirstOrDefault(p => !allowed.Contains(p.Name)) is { Value.ValueKind: not JsonValueKind.Undefined } odd)
            throw new InvalidDataException($"site bricks: unknown constant {odd.Name}");
        string Literal(float v) => v.ToString("0.0#######", CultureInfo.InvariantCulture);
        string Vector(string name, int parts)
        {
            var values = constants.GetProperty(name).EnumerateArray().Select(Number).ToArray();
            if (values.Length != parts) throw new InvalidDataException($"site bricks: {name} needs {parts} numbers");
            return $"vec{parts}({string.Join(", ", values.Select(Literal))})";
        }
        var glsl = new StringBuilder("#define SITE_IN_ENGINE\n#define SAND_RIPPLES\n");
        foreach (var name in Colors) glsl.Append(CultureInfo.InvariantCulture, $"const vec3 {name} = {Vector(name, 3)};\n");
        foreach (var name in Numbers) glsl.Append(CultureInfo.InvariantCulture, $"const float {name} = {Literal(Number(constants.GetProperty(name)))};\n");
        foreach (var name in Newer) glsl.Append(CultureInfo.InvariantCulture, $"const float {name} = {(constants.TryGetProperty(name, out var value) ? Literal(Number(value)) : "0.0")};\n");
        // Where one arrives. Absent, as in the first folders: the anchor.
        var start = constants.TryGetProperty("SITE_START", out _) ? Vector("SITE_START", 2) : "vec2(0.0, 0.0)";
        glsl.Append(CultureInfo.InvariantCulture, $"#define SITE_WIND {Vector("SITE_WIND", 2)}\nconst vec2 SITE_START = {start};\n");
        // One brick more at a time, for the board. Absent: all of them.
        var step = Environment.GetEnvironmentVariable("PLANETARY_SITE_BRICKS_STEP");
        last = string.IsNullOrEmpty(step) ? Steps.Length - 1 : Array.IndexOf(Steps, step);
        if (last < 0) throw new InvalidDataException($"site bricks: unknown step; use one of {string.Join(", ", Steps)}");
        glsl.Append(CultureInfo.InvariantCulture, $"#define SITE_STEP {last}\n");
        return glsl.ToString();
    }

    /// <summary>
    /// Small dunes: whole triangles, each corner its east, north and height, then the way it faces (east, up, north). They wear the ground's own color,
    /// so the ground's shader draws them. Ledges bring their own, with the width of the block in the red as the stones have it. Kept apart from the stones: what reads the stones to touch them never meets a dune.
    /// </summary>
    private static Vertex[] Heap(float[] corners, int? colorAt)
    {
        var each = colorAt is { } end ? end + 3 : DuneFloats;
        var mesh = new Vertex[corners.Length / each];
        if (mesh.Length % 3 != 0) throw new InvalidDataException("site bricks: the dunes are not whole triangles");
        if (mesh.Length > MostDuneVertices) throw new InvalidDataException("site bricks: too many dunes");
        for (var v = 0; v < mesh.Length; v++)
        {
            var c = corners.AsSpan(v * each, each);
            if (c[4] <= 0f) throw new InvalidDataException("site bricks: a dune faces down");
            mesh[v] = new Vertex(Geometry.World(c[0], c[1], c[2]), Vector3.Normalize(new Vector3(c[3], c[4], -c[5])), colorAt is { } at ? new Vector3(c[at], c[at + 1], c[at + 2]) : PebbleLayout.GroundColor);
        }
        return mesh;
    }

    private static float[] Floats(byte[] bytes, int each)
    {
        var values = MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        if (bytes.Length % (each * sizeof(float)) != 0) throw new InvalidDataException("site bricks: a stones file is cut short");
        return values.All(float.IsFinite) ? values : throw new InvalidDataException("site bricks: a stones file holds something that is not a number");
    }

    /// <summary>
    /// Sets every stone down: a shape one metre wide, turned, scaled, and leaning with the ground it was placed on. A place holds
    /// shape, east, north, ground height, slope east and north, width, cosine, sine, color, and how much soil climbs its foot.
    /// Red also carries the width, 2 for each centimetre: the same over the whole stone, so it comes through interpolation whole.
    /// The shader needs it to let a stone go before it is too small to draw.
    /// </summary>
    private static Vertex[] Stand(float[] shapes, int[] starts, float[] places, float[] soil)
    {
        if (starts.Length == 0 || starts[0] != 0 || starts[^1] != shapes.Length / ShapeFloats || soil.Length != 3
            || starts.Zip(starts.Skip(1)).Any(p => p.Second <= p.First || (p.Second - p.First) % 3 != 0))
            throw new InvalidDataException("site bricks: the stones' shapes are not whole triangles");
        var earth = new Vector3(soil[0], soil[1], soil[2]);
        var count = 0L;
        for (var p = 0; p < places.Length; p += PlaceFloats)
        {
            var shape = places[p];
            if (shape < 0 || shape >= starts.Length - 1 || shape != MathF.Floor(shape)) throw new InvalidDataException("site bricks: a stone has no shape");
            count += starts[(int)shape + 1] - starts[(int)shape];
        }
        if (count > MostStoneVertices) throw new InvalidDataException("site bricks: too many stones");
        var mesh = new Vertex[count];
        var next = 0;
        for (var p = 0; p < places.Length; p += PlaceFloats)
        {
            var s = places.AsSpan(p, PlaceFloats);
            var (size, cos, sin, color) = (s[6], s[7], s[8], new Vector3(s[9], s[10], s[11]));
            for (var v = starts[(int)s[0]]; v < starts[(int)s[0] + 1]; v++)
            {
                var a = shapes.AsSpan(v * ShapeFloats, ShapeFloats);
                var (east, north) = (size * ((a[0] * cos) - (a[1] * sin)), size * ((a[0] * sin) + (a[1] * cos)));
                var normal = Vector3.Normalize(new Vector3((a[3] * cos) - (a[4] * sin), a[5], -((a[3] * sin) + (a[4] * cos))));
                mesh[next++] = new Vertex(Geometry.World(s[1] + east, s[2] + north, s[3] + (size * a[2]) + (s[4] * east) + (s[5] * north)), normal, Vector3.Lerp(color, earth, a[6] * s[12]) + new Vector3(2f * MathF.Ceiling(size * 100f), 0f, 0f));
            }
        }
        return mesh;
    }
}

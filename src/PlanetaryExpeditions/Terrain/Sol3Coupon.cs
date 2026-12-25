using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>What the coupon's colours stand for. None of them moves a height or a normal.</summary>
internal enum CouponPaint { Plain, Provenance, Mask, Material }

/// <summary>
/// Diagnostic only: under one square metre of ground beside the rover on Sol 3, at true size, on a 1 mm grid. Some
/// heights were seen by the cameras and some were made up to close gaps, and this keeps the two apart. It is not a
/// <see cref="TerrainTile"/>: it has no place on the map, no north, and nothing to walk on.
/// </summary>
internal sealed partial class Sol3Coupon
{
    public const string SourceId = "mars2020-sol3-lego-seed-garden-dense/1";

    // proto-sol3-lego-seeds.py --dense wrote both files.
    private const string TileSha256 = "c57aeaebd127870f9e1dc0b06bdefd5893c5746c63449e609b6e3d2c49d11515";
    private const string ReceiptSha256 = "2443bea3f17ce8e97828e73326dcb50cad1cf22e35f70f5282175630d258df0d";

    /// <summary>
    /// Every level draws the same blocks of this many samples a side, and only blocks whose samples all exist. So the
    /// levels cover the same ground exactly, and none reaches over a hole or past the edge.
    /// </summary>
    public const int Block = 4;

    private readonly Vector3[] _points; // east, north, up in metres; the names are the axes only, north is not known
    private readonly bool[] _inside;
    private readonly bool[] _observed;
    private Sol3ShapeMask? _mask;

    internal Sol3Coupon(int columns, int rows, Vector3[] points, bool[] inside, bool[] observed)
    {
        if (columns <= Block || rows <= Block || points.Length != columns * rows || inside.Length != points.Length || observed.Length != points.Length)
        {
            throw new InvalidDataException("the coupon's arrays do not have one size");
        }

        for (var i = 0; i < points.Length; i++)
        {
            if (observed[i] && !inside[i])
            {
                throw new InvalidDataException("a height is marked observed outside the coupon");
            }

            if (inside[i] && !(float.IsFinite(points[i].X) && float.IsFinite(points[i].Y) && float.IsFinite(points[i].Z)))
            {
                throw new InvalidDataException("some heights are not numbers");
            }
        }

        (Columns, Rows, _points, _inside, _observed) = (columns, rows, points, inside, observed);
    }

    public int Columns { get; }

    public int Rows { get; }

    public int ObservedCount => _observed.Count(o => o);

    internal (Vector3 Place, bool Observed) Sample(int i) => (_points[i], _observed[i]);

    /// <summary>Raised and level places. Worked out on the 1 mm grid only, so every level shows the same mask.</summary>
    public Sol3ShapeMask Mask => _mask ??= Sol3ShapeMask.From(Columns, Rows, _points, _inside, _observed);

    public int InferredCount => _inside.Count(i => i) - ObservedCount;

    /// <summary>Reads the tile, which must be the pinned one. Nothing is repaired and there is no fallback.</summary>
    public static Sol3Coupon Load(string folder)
    {
        Pinned(Path.Combine(folder, "receipt.json"), ReceiptSha256);
        using var zip = new ZipArchive(new MemoryStream(Pinned(Path.Combine(folder, "terrain-tile.npz"), TileSha256)));
        var (shape, bytes) = Array(zip, "vertices.npy", "<f4");
        var (insideShape, inside) = Array(zip, "inside.npy", "|b1");
        var (observedShape, observed) = Array(zip, "observed.npy", "|b1");
        if (shape is not [var rows, var columns, 3] || !insideShape.SequenceEqual([rows, columns]) || !observedShape.SequenceEqual([rows, columns]))
        {
            throw new InvalidDataException("the coupon's arrays do not have one size");
        }

        return new Sol3Coupon(columns, rows, MemoryMarshal.Cast<byte, Vector3>(bytes).ToArray(),
            [.. inside.Select(b => b != 0)], [.. observed.Select(b => b != 0)]);
    }

    private static byte[] Pinned(string path, string sha256)
    {
        var bytes = File.ReadAllBytes(path);
        return Convert.ToHexStringLower(SHA256.HashData(bytes)) == sha256
            ? bytes
            : throw new InvalidDataException($"{Path.GetFileName(path)} is not the pinned coupon source");
    }

    /// <summary>One array in NumPy's own file format: a short text header, then the values row by row.</summary>
    private static (int[] Shape, byte[] Values) Array(ZipArchive zip, string name, string type)
    {
        using var stream = (zip.GetEntry(name) ?? throw new InvalidDataException($"{name} is missing")).Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        var file = copy.ToArray();
        if (file.Length < 10 || file[0] != 0x93 || !file.AsSpan(1, 6).SequenceEqual("NUMPY\u0001"u8))
        {
            throw new InvalidDataException($"{name} is not a NumPy 1.0 array");
        }

        var start = 10 + BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(8));
        var header = Encoding.ASCII.GetString(file, 10, start - 10);
        var shape = Regex.Match(header, @"'shape': \(([\d, ]+)\)").Groups[1].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        var size = shape.Aggregate(type == "<f4" ? 4L : 1L, (a, b) => a * b);
        if (!header.Contains($"'descr': '{type}'", StringComparison.Ordinal) || !header.Contains("'fortran_order': False", StringComparison.Ordinal) || file.Length - start != size)
        {
            throw new InvalidDataException($"{name} does not hold the expected values");
        }

        return (shape, file[start..]);
    }

    /// <summary>
    /// The ground with one sample in <paramref name="step"/> each way. Coarser levels keep some of the 1 mm samples as
    /// they are; they average nothing, so no height appears that the source does not hold.
    /// </summary>
    public Vertex[] BuildGround(int step, CouponPaint paint)
    {
        if (step is not (1 or 2 or 4))
        {
            throw new InvalidDataException("the coupon has levels of 1, 2 and 4 mm");
        }

        var mesh = new List<Vertex>();
        for (var row = 0; row + Block < Rows; row += Block)
        {
            for (var column = 0; column + Block < Columns; column += Block)
            {
                if (!All(_inside, column, row, Block))
                {
                    continue;
                }

                for (var r = row; r < row + Block; r += step)
                {
                    for (var c = column; c < column + Block; c += step)
                    {
                        // Green where every 1 mm sample under the cell was observed, amber where any was made up.
                        var observed = All(_observed, c, r, step);
                        var cell = observed ? new Vector3(0.05f, 0.44f, 0.28f) : MadeUp;
                        // Rows run north here and south in TerrainTile, so the far row comes first to face up.
                        AddQuad(mesh, Corner(c, r + step), Corner(c + step, r + step), Corner(c + step, r), Corner(c, r));
                        Vertex Corner(int x, int y) => new(At(x, y), Normal(x, y, step), paint switch
                        {
                            CouponPaint.Provenance => cell,
                            CouponPaint.Mask => MaskColor((y * Columns) + x, observed),
                            CouponPaint.Material => MaterialColor(x, y),
                            _ => Plain,
                        });
                    }
                }
            }
        }

        return mesh.Count > 0 ? [.. mesh] : throw new InvalidDataException("the coupon has no whole block to draw");
    }

    private static readonly Vector3 Plain = new(0.42f, 0.22f, 0.13f); // the terrain's assumed colour
    private static readonly Vector3 MadeUp = new(0.90f, 0.42f, 0.06f);

    // Blue raised and brown level where observed, amber where the height was made up, grey where the shape is unknown.
    private Vector3 MaskColor(int sample, bool observed) => Mask.At(sample) switch
    {
        CouponShape.Unknown => new(0.35f),
        _ when !observed => MadeUp,
        CouponShape.Raised => new(0.10f, 0.30f, 0.75f),
        _ => new(0.30f, 0.16f, 0.08f),
    };

    /// <summary>
    /// An illustration, not a measured material: lighter stone with dust kept on its flatter tops, darker soil between.
    /// Colours, dust and grain are all assumed. The stone is not greyer, since the photo does not suggest it.
    /// A place of unknown shape keeps the plain colour.
    /// </summary>
    private static Vector3 Material(CouponShape shape, float dust, float noise)
    {
        var (color, grain) = shape switch
        {
            CouponShape.Raised => (Vector3.Lerp(new(0.54f, 0.35f, 0.22f), new(0.46f, 0.25f, 0.15f), 0.6f * dust), 0.16f),
            CouponShape.Level => (new Vector3(0.35f, 0.18f, 0.105f), 0.10f),
            _ => (Plain, 0f),
        };
        return color * (1 + (grain * noise));
    }

    // Grain sits on the ground in millimetres, so the levels agree wherever they share a sample.
    private Vector3 MaterialColor(int column, int row) => Material(
        Mask.At((row * Columns) + column), Mask.DustHold((row * Columns) + column),
        (0.5f * Noise(column, row, 2)) + (0.3f * Noise(column, row, 5)) + (0.2f * Noise(column, row, 13)));

    /// <summary>Smooth noise from -1 to 1 with one random value every <paramref name="size"/> mm. The same on every run.</summary>
    private static float Noise(int column, int row, int size) =>
        Lattice(column / size, row / size, size, column % size / (float)size, row % size / (float)size);

    private static float Lattice(int c, int r, int seed, float x, float y)
    {
        float Value(int c, int r)
        {
            var h = ((uint)c * 0x9E3779B1u) ^ ((uint)r * 0x85EBCA77u) ^ ((uint)seed * 0xC2B2AE3Du);
            h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
            h = (h ^ (h >> 12)) * 0x297A2D39u;
            return ((h ^ (h >> 15)) / (float)uint.MaxValue * 2) - 1;
        }

        return float.Lerp(float.Lerp(Value(c, r), Value(c + 1, r), x), float.Lerp(Value(c, r + 1), Value(c + 1, r + 1), x), y);
    }

    /// <summary>The mask beside its places, for the photo check: two counts, then x, y, z, shape and observed per sample.</summary>
    public void WriteMask(string path)
    {
        using var file = new BinaryWriter(new FileStream(path, FileMode.CreateNew));
        file.Write(Columns);
        file.Write(Rows);
        for (var i = 0; i < _points.Length; i++)
        {
            file.Write(_points[i].X);
            file.Write(_points[i].Y);
            file.Write(_points[i].Z);
            file.Write((byte)Mask.At(i));
            file.Write(_observed[i]);
        }
    }

    private bool All(bool[] marks, int column, int row, int size)
    {
        for (var r = row; r <= row + size; r++)
        {
            for (var c = column; c <= column + size; c++)
            {
                if (!marks[(r * Columns) + c])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private Vector3 At(int column, int row)
    {
        var p = _points[(row * Columns) + column];
        return World(p.X, p.Y, p.Z);
    }

    // The slope between a level's own neighbours, taken from one side at an edge.
    private Vector3 Normal(int column, int row, int step)
    {
        Vector3 Near(int c, int r) => c >= 0 && c < Columns && r >= 0 && r < Rows && _inside[(r * Columns) + c] ? At(c, r) : At(column, row);
        return Vector3.Normalize(Vector3.Cross(
            Near(column + step, row) - Near(column - step, row),
            Near(column, row + step) - Near(column, row - step)));
    }

    /// <summary>A fixed view. Leaving out the ground is what keeps the camera from walking and hopping.</summary>
    public Stage Stage(int step, string view, CouponPaint paint)
    {
        // The rover's own camera, as the source receipt gives it, or a closer look from low over the near edge.
        var (eye, target, fieldOfView) = view switch
        {
            "rover" => (World(-0.0389f, -1.6215f, 1.9205f), World(0.0165f, 0.03f, 0), 20f),
            "close" => (World(0.02f, -0.52f, 0.30f), World(0.02f, -0.02f, 0), 40f),
            // Across the rover's line of sight, where the sides it could not see come into view.
            "side" => (World(0.72f, -0.02f, 0.30f), World(0.10f, -0.02f, 0), 40f),
            _ => throw new InvalidDataException("the coupon is seen from rover, close or side"),
        };
        return new Stage(
            "Planetary Expeditions - Sol 3 ground coupon, diagnostic",
            eye, target, ViewDistance: 10, ShadowCenter: World(0.0165f, 0.058f, 0), ShadowRadius: 0.75f,
            BuildMesh: _ =>
            {
                var stereo = default(StereoCount);
                var ground = _stereo is null ? BuildGround(step, paint)
                    : step == 1 ? BuildStereoGround(paint, out stereo) : throw new InvalidDataException("the stereo surface has no coarser levels");
                var mesh = new List<Vertex>(ground);
                AddLabel(mesh, "MARS GROUND COUPON", row: 0);
                AddLabel(mesh, "NOT ALL HEIGHTS MEASURED", row: 1);
                AddLabel(mesh, "COLOR SKY SUN ASSUMED", row: 2);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"COUPON source={SourceId} status=HOLD step_mm={step} view={view} paint={paint} observed={ObservedCount} inferred={InferredCount} ground_triangles={ground.Length / 3}"));
                if (_stereo is not null)
                {
                    Console.WriteLine($"COUPON STEREO seen_triangles={stereo.Seen} closing_triangles={stereo.Closed} open_cells={stereo.OpenCells}; closing triangles are made up, open cells are not drawn");
                }

                if (paint is CouponPaint.Mask or CouponPaint.Material)
                {
                    Console.WriteLine($"COUPON MASK raised={Mask.Count(CouponShape.Raised)} level={Mask.Count(CouponShape.Level)} unknown={ObservedCount + InferredCount - Mask.Count(CouponShape.Raised) - Mask.Count(CouponShape.Level)}; shape only, colours assumed");
                }

                return new([.. mesh]);
            },
            FieldOfView: float.DegreesToRadians(fieldOfView));
    }

    public const int ArcFrames = 96;

    /// <summary>
    /// A camera swing for a short film: 35 degrees either side of the rover's line of sight, and closer in the middle.
    /// It eases at both ends, so that the film can run forward and back.
    /// </summary>
    public static (Vector3 Eye, Vector3 Target) Arc(int frame)
    {
        var (side, up) = MathF.SinCos(MathF.PI * ((frame / (ArcFrames - 1f)) - 0.5f));
        var (x, y) = MathF.SinCos(float.DegreesToRadians(35 * side));
        var reach = 0.78f - (0.20f * up);
        return (World(0.02f + (reach * x), 0.02f - (reach * y), 0.62f * reach), World(0.02f, 0.02f, 0));
    }

    /// <summary>
    /// What the coupon may not be combined with, or null. Any app variable could add robots, a moon or a filter to a
    /// diagnostic picture, so only the timing one is let through. Only a walk may open a visible window.
    /// </summary>
    public static string? Conflict(bool hidden, bool captures, bool otherGround, IEnumerable<string> variables, bool walk = false) =>
        !walk && (!hidden || !captures) ? "it needs --hidden and --capture-dir"
        : otherGround ? "it cannot be combined with other terrain, a neighbor, distant terrain or --view"
        : variables.FirstOrDefault(v => v.StartsWith("PLANETARY_", StringComparison.OrdinalIgnoreCase) && !v.Equals("PLANETARY_GPU_TIMES", StringComparison.OrdinalIgnoreCase)) is { } extra
            ? $"{extra} is set" : null;
}

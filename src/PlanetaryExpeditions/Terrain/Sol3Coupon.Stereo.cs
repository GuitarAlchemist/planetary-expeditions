using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>
/// The points a stereo pair gave, still in the order of the picture's pixels: neighbours there are neighbours on the
/// surface. Positions are in the coupon's own axes, in metres.
/// </summary>
internal sealed record StereoPoints(int Columns, int Rows, Vector3[] Places, bool[] Valid)
{
    private const int WidestHole = 48; // pixels, about 28 mm
    private const float LongestStep = 0.0033f; // metres: pixels are 0.58 mm apart, so a longer step is seen under 10 degrees from edge-on

    /// <summary>
    /// The same points with small holes closed by a smooth sheet hung from the points around them. The new points are
    /// made up, and Valid still says so. A hole that is wide or reaches the picture's edge stays open. So does one whose
    /// rim holds a jump in distance: it lies across the edge of a stone, and closing it would invent the stone's back.
    /// </summary>
    public (Vector3[] Places, bool[] Usable) WithSmallHolesClosed()
    {
        var (places, usable, seen) = (Places.ToArray(), Valid.ToArray(), Valid.ToArray());
        var hole = new List<int>();
        for (var start = 0; start < seen.Length; start++)
        {
            if (seen[start])
            {
                continue;
            }

            hole.Clear();
            hole.Add(start);
            seen[start] = true;
            var (left, right, top, bottom) = (Columns, -1, Rows, -1);
            var (rim, rimCount) = (Vector3.Zero, 0);
            for (var next = 0; next < hole.Count; next++)
            {
                var (i, u, v) = (hole[next], hole[next] % Columns, hole[next] / Columns);
                (left, right, top, bottom) = (Math.Min(left, u), Math.Max(right, u), Math.Min(top, v), Math.Max(bottom, v));
                if (u > 0) Visit(i - 1);
                if (u < Columns - 1) Visit(i + 1);
                if (v > 0) Visit(i - Columns);
                if (v < Rows - 1) Visit(i + Columns);
                void Visit(int j)
                {
                    if (Valid[j])
                    {
                        (rim, rimCount) = (rim + Places[j], rimCount + 1);
                    }
                    else if (!seen[j])
                    {
                        seen[j] = true;
                        hole.Add(j);
                    }
                }
            }

            if (left == 0 || top == 0 || right == Columns - 1 || bottom == Rows - 1 || right - left >= WidestHole || bottom - top >= WidestHole)
            {
                continue;
            }

            if (hole.Exists(i => JumpBeside(i)))
            {
                continue;
            }

            hole.ForEach(i => (places[i], usable[i]) = (rim / rimCount, true));
            // Each point settles at the mean of its four neighbours. The rim never moves.
            for (var round = 0; round < 4 * WidestHole; round++)
            {
                hole.ForEach(i => places[i] = (places[i - 1] + places[i + 1] + places[i - Columns] + places[i + Columns]) / 4);
            }
        }

        return (places, usable);

        // The rim is a closed loop, so an edge that crosses the hole must cut the rim between two neighbours.
        bool JumpBeside(int i)
        {
            for (var k = 0; k < 9; k++)
            {
                var a = i + (k % 3) - 1 + (((k / 3) - 1) * Columns);
                foreach (var b in (ReadOnlySpan<int>)[a + 1, a - 1, a + Columns, a - Columns])
                {
                    if (b >= 0 && b < Valid.Length && Valid[a] && Valid[b] && Vector3.Distance(Places[a], Places[b]) > LongestStep)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}

/// <summary>
/// How the stereo surface was put together: triangles the camera saw, triangles that close a small gap, and 1 mm cells
/// left open because the camera saw nothing there, mostly behind stones.
/// </summary>
internal readonly record struct StereoCount(int Seen, int Closed, int OpenCells);

/// <summary>
/// The coupon drawn from the stereo points themselves. The 1 mm grid keeps one height per place, the highest, so a
/// steep side of a stone shrinks to a few heights with long triangles between them. In the picture's own order that
/// side has as many points as any other ground facing the camera.
/// </summary>
internal sealed partial class Sol3Coupon
{
    private const string PointsSha256 = "9afd46758947046b88314872a9cff94dbdc0f523466ac18441515ad777166312"; // xyr.IMG

    // Below this the camera saw a surface under 10 degrees from edge-on: a guess across a gap, not a surface it saw.
    private const float LeastFacing = 0.1736f; // cos 80 degrees

    // The left camera, metres in the rover frame (PDS label), and the turn into the camera frame that the tile was
    // built in. Rows are the rover axes. Both are from the tile's source; the check against the grid would fail if not.
    private static readonly double[] Camera = [0.934931, 0.501151, -1.94014];
    private static readonly double[][] Turn =
    [
        [-0.6050006091017721, 0.593258862378455, -0.5310538439705582],
        [0.7958143587525252, 0.4291290757384441, -0.42723265647557407],
        [-0.025568914521190735, -0.6810962916983839, -0.7317472733430018],
    ];

    private StereoPoints? _stereo;
    private (Vector3[] Places, bool[] Usable) _closed; // the points with small holes closed
    private Vector3 _eye; // the camera, in the coupon's axes

    /// <summary>The coupon with the points it was made from, which must be the pinned ones.</summary>
    public static Sol3Coupon Load(string folder, string? pointsFolder)
    {
        var coupon = Load(folder);
        if (pointsFolder is not null)
        {
            using var receipt = JsonDocument.Parse(Pinned(Path.Combine(folder, "receipt.json"), ReceiptSha256));
            var tile = receipt.RootElement.GetProperty("tile");
            double[] Numbers(JsonElement e) => [.. e.EnumerateArray().Select(n => n.GetDouble())];
            var origin = Numbers(tile.GetProperty("origin_camera"));
            double[][] basis = [.. tile.GetProperty("basis").EnumerateArray().Select(Numbers)];
            Vector3 Place(double x, double y, double z)
            {
                double[] d = [x - Camera[0], y - Camera[1], z - Camera[2]];
                double[] p = [.. Enumerable.Range(0, 3).Select(k => (d[0] * Turn[0][k]) + (d[1] * Turn[1][k]) + (d[2] * Turn[2][k]) - origin[k])];
                float Axis(int k) => (float)((p[0] * basis[0][k]) + (p[1] * basis[1][k]) + (p[2] * basis[2][k]));
                return new(Axis(0), Axis(1), Axis(2));
            }

            coupon.SetStereo(ReadPoints(Pinned(Path.Combine(pointsFolder, "xyr.IMG"), PointsSha256), Place), Place(Camera[0], Camera[1], Camera[2]));
        }

        return coupon;
    }

    internal void SetStereo(StereoPoints points, Vector3 eye) => (_stereo, _closed, _eye) = (points, points.WithSmallHolesClosed(), eye);

    internal StereoPoints Stereo => _stereo ?? throw new InvalidDataException("the coupon was loaded without its stereo points");

    // Three planes of big-endian floats: every x, then every y, then every z, row by row. All zero means no point.
    private static StereoPoints ReadPoints(byte[] file, Func<double, double, double, Vector3> place)
    {
        const int header = 39552, columns = 1648, rows = 1200, count = columns * rows;
        var (places, valid) = (new Vector3[count], new bool[count]);
        Parallel.For(0, count, i =>
        {
            float Read(int band) => BinaryPrimitives.ReadSingleBigEndian(file.AsSpan(header + (4 * ((band * count) + i))));
            var (x, y, z) = (Read(0), Read(1), Read(2));
            valid[i] = float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z) && (x != 0 || y != 0 || z != 0);
            places[i] = valid[i] ? place(x, y, z) : default;
        });
        return new(columns, rows, places, valid);
    }

    /// <summary>
    /// The seen surface from the points, with small gaps closed. What the camera could not see stays open: the backs of
    /// stones are not drawn. It stays within the same blocks as <see cref="BuildGround"/>.
    /// </summary>
    /// <param name="wasSeen">Filled with one mark per triangle, if given: seen, or closing a small gap.</param>
    public Vertex[] BuildStereoGround(CouponPaint paint, out StereoCount count, List<bool>? wasSeen = null)
    {
        var (points, blocks, covered) = (Stereo, WholeBlocks(), new bool[Columns * Rows]);

        // The grid's own corner, from any sample: only the coupon's edge may lack a height.
        var origin = _points[0];
        (float C, float R) Grid(Vector3 p) => ((p.X - origin.X) / 0.001f, (p.Y - origin.Y) / 0.001f);

        var (places, usable) = _closed;
        var normals = new Vector3?[places.Length]; // most points serve six triangles
        var mesh = new List<Vertex>(places.Length * 5);
        var (seen, closed) = (0, 0);
        void Triangle(int a, int b, int c)
        {
            if (!usable[a] || !usable[b] || !usable[c])
            {
                return;
            }

            if (!Faces(places[a], places[b], places[c]))
            {
                return;
            }

            var real = points.Valid[a] && points.Valid[b] && points.Valid[c];

            var middle = Grid((places[a] + places[b] + places[c]) / 3);
            var (column, row) = ((int)MathF.Floor(middle.C), (int)MathF.Floor(middle.R));
            if (column < 0 || row < 0 || column >= Columns || row >= Rows || !blocks[(row * Columns) + column])
            {
                return;
            }

            _ = real ? seen++ : closed++;
            wasSeen?.Add(real);
            mesh.AddRange([Corner(a, real), Corner(b, real), Corner(c, real)]);
            Cover(covered, Grid(places[a]), Grid(places[b]), Grid(places[c]));
        }

        Vertex Corner(int i, bool wasSeen)
        {
            var normal = normals[i] ??= StereoNormal(i);
            var (c, r) = Grid(places[i]);
            var sample = (Math.Clamp((int)MathF.Round(r), 0, Rows - 1) * Columns) + Math.Clamp((int)MathF.Round(c), 0, Columns - 1);
            return Painted(places[i], normal, sample, wasSeen, paint);
        }

        for (var v = 0; v + 1 < points.Rows; v++)
        {
            for (var u = 0; u + 1 < points.Columns; u++)
            {
                // The picture's top is the far side, so this winds like TerrainTile: clockwise from above.
                var (a, b, c, d) = ((v * points.Columns) + u, (v * points.Columns) + u + 1, ((v + 1) * points.Columns) + u + 1, ((v + 1) * points.Columns) + u);
                // The shorter diagonal follows an edge of the stone instead of cutting across it.
                if (Vector3.DistanceSquared(places[a], places[c]) <= Vector3.DistanceSquared(places[b], places[d]))
                {
                    Triangle(a, b, c);
                    Triangle(a, c, d);
                }
                else
                {
                    Triangle(a, b, d);
                    Triangle(b, c, d);
                }
            }
        }

        count = new(seen, closed, blocks.Zip(covered).Count(b => b.First && !b.Second));
        return mesh.Count > 0 ? [.. mesh] : throw new InvalidDataException("the coupon has no stereo surface to draw");
    }

    // The 1 mm cells of every whole 4 mm block: the part of the grid that is drawn.
    private bool[] WholeBlocks()
    {
        var blocks = new bool[Columns * Rows];
        for (var row = 0; row + Block < Rows; row += Block)
        {
            for (var column = 0; column + Block < Columns; column += Block)
            {
                var whole = All(_inside, column, row, Block);
                for (var i = 0; i < Block * Block; i++)
                {
                    blocks[((row + (i / Block)) * Columns) + column + (i % Block)] = whole;
                }
            }
        }

        return blocks;
    }

    internal static float Longest(Vector3 a, Vector3 b, Vector3 c) =>
        MathF.Sqrt(MathF.Max(Vector3.DistanceSquared(a, b), MathF.Max(Vector3.DistanceSquared(b, c), Vector3.DistanceSquared(c, a))));

    /// <summary>Whether the camera could have seen this triangle as a surface, not across a jump in distance.</summary>
    private bool Faces(Vector3 a, Vector3 b, Vector3 c)
    {
        var across = Vector3.Cross(b - a, c - a);
        var sight = _eye - a;
        return MathF.Abs(Vector3.Dot(across, sight)) >= LeastFacing * across.Length() * sight.Length() && across.LengthSquared() > 0;
    }

    /// <summary>
    /// The way the surface faces, from points two pixels either way: about 2.5 mm, enough to calm the noise between
    /// single points. A neighbour across a jump in distance is left out.
    /// </summary>
    private Vector3 StereoNormal(int i)
    {
        var (points, u, v) = (Stereo, i % Stereo.Columns, i / Stereo.Columns);
        var (places, usable) = _closed;
        var here = places[i];
        var sight = Vector3.Normalize(_eye - here);
        Vector3 Near(int du, int dv)
        {
            for (var k = 2; k > 0; k--)
            {
                var (x, y) = (u + (du * k), v + (dv * k));
                if (x >= 0 && y >= 0 && x < points.Columns && y < points.Rows && usable[(y * points.Columns) + x])
                {
                    var step = places[(y * points.Columns) + x] - here;
                    if (MathF.Abs(Vector3.Dot(step, sight)) <= 0.985f * step.Length()) // sin 80 degrees
                    {
                        return step;
                    }
                }
            }

            return default;
        }

        var normal = Vector3.Cross(Near(0, 1) - Near(0, -1), Near(1, 0) - Near(-1, 0));
        return normal.LengthSquared() == 0 ? sight : Vector3.Normalize(Vector3.Dot(normal, sight) < 0 ? -normal : normal);
    }

    // Marks the 1 mm cells whose centre lies under a triangle, seen from above.
    private void Cover(bool[] covered, (float C, float R) a, (float C, float R) b, (float C, float R) c)
    {
        static float Side((float C, float R) p, (float C, float R) q, float x, float y) => ((q.C - p.C) * (y - p.R)) - ((q.R - p.R) * (x - p.C));
        var (left, right) = (Math.Max(0, (int)MathF.Floor(Math.Min(a.C, Math.Min(b.C, c.C)) - 0.5f)), Math.Min(Columns - 1, (int)MathF.Ceiling(Math.Max(a.C, Math.Max(b.C, c.C)))));
        var (near, far) = (Math.Max(0, (int)MathF.Floor(Math.Min(a.R, Math.Min(b.R, c.R)) - 0.5f)), Math.Min(Rows - 1, (int)MathF.Ceiling(Math.Max(a.R, Math.Max(b.R, c.R)))));
        for (var row = near; row <= far; row++)
        {
            for (var column = left; column <= right; column++)
            {
                var (x, y) = (column + 0.5f, row + 0.5f);
                var (s, t, w) = (Side(a, b, x, y), Side(b, c, x, y), Side(c, a, x, y));
                if ((s >= 0 && t >= 0 && w >= 0) || (s <= 0 && t <= 0 && w <= 0))
                {
                    covered[(row * Columns) + column] = true;
                }
            }
        }
    }

    // Place and normal in the coupon's axes. A cell that was not seen as a surface is amber in both diagnostic paints.
    private Vertex Painted(Vector3 place, Vector3 normal, int sample, bool seen, CouponPaint paint) => new(
        World(place.X, place.Y, place.Z), World(normal.X, normal.Y, normal.Z), paint switch
        {
            CouponPaint.Provenance => seen ? new(0.05f, 0.44f, 0.28f) : MadeUp,
            CouponPaint.Mask => MaskColor(sample, seen),
            CouponPaint.Material => StereoMaterial(place * 1000, normal, sample),
            _ => Plain,
        });

    // The illustrative material with dust by the surface's own tilt and grain through the stone, not down from above:
    // grain laid on a map would draw the streaks again on every steep side.
    private Vector3 StereoMaterial(Vector3 mm, Vector3 normal, int sample) => Material(
        Mask.At(sample),
        Sol3ShapeMask.DustOn(float.RadiansToDegrees(MathF.Acos(Math.Clamp(normal.Z, -1, 1)))),
        (0.5f * Noise(mm / 2, 2)) + (0.3f * Noise(mm / 5, 5)) + (0.2f * Noise(mm / 13, 13)));

    private static float Noise(Vector3 at, int seed)
    {
        var (x, y, z) = (MathF.Floor(at.X), MathF.Floor(at.Y), MathF.Floor(at.Z));
        // One flat noise per layer, blended between the two layers around the point.
        float Layer(float layer) => Lattice((int)x, (int)y, seed + (31 * (int)layer), at.X - x, at.Y - y);
        return float.Lerp(Layer(z), Layer(z + 1), at.Z - z);
    }
}

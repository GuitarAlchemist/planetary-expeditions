using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>What a place on the coupon looks like from its shape alone. It says nothing about minerals.</summary>
internal enum CouponShape : byte { Unknown, Level, Raised }

/// <summary>
/// Parts the coupon into what stands out of the local ground and what lies level with it. It reads heights and
/// changes none. Between the limits a place stays Unknown. All limits were set before any comparison with the photo
/// but one: the steep side was asked for after the photo showed gentle swells of soil passing for stones.
/// </summary>
internal sealed class Sol3ShapeMask
{
    private const int Cell = 8; // samples (mm) a side: averages out the 1 mm noise
    private const int Reach = 12; // cells each way: a 200 mm window, wider than the coupon's largest stones
    private const int EnoughCells = 120; // of 625, or there is no local ground to compare with
    private const float RaisedSeed = 0.010f; // metres above the local ground
    private const float SteepSeed = 0.005f; // enough on a steep side
    private const float RaisedEdge = 0.003f; // a stone reaches down to here
    private const int SideReach = 10; // mm each way in which a stone must show a steep side
    private const double SideShare = 0.10; // of the places there
    private const int SmallestStone = 50; // mm2
    private const float SteepDegrees = 35;
    private const float LevelDegrees = 30;

    private readonly CouponShape[] _shapes;
    private readonly float[] _slopes; // degrees over 8 mm; not a number where too few heights were observed

    private Sol3ShapeMask(CouponShape[] shapes, float[] slopes) => (_shapes, _slopes) = (shapes, slopes);

    public CouponShape At(int sample) => _shapes[sample];

    public int Count(CouponShape shape) => _shapes.Count(s => s == shape);

    /// <summary>How much settled dust a stone's place could hold, from 0 on steep sides to 1 on flat tops. Assumed.</summary>
    public float DustHold(int sample) => float.IsNaN(_slopes[sample]) ? 0 : DustOn(_slopes[sample]);

    public static float DustOn(float degrees) => 1 - Smooth((degrees - 15) / 25);

    public static Sol3ShapeMask From(int columns, int rows, Vector3[] points, bool[] inside, bool[] observed)
    {
        // Made-up heights may be given a shape below, but they never help decide where the ground or a stone is.
        var (sums, counts) = (Table(i => observed[i] ? points[i].Z : 0), Table(i => observed[i] ? 1 : 0));
        double[] Table(Func<int, double> value)
        {
            var t = new double[(columns + 1) * (rows + 1)];
            for (var r = 0; r < rows; r++)
            {
                var line = 0.0;
                for (var c = 0; c < columns; c++)
                {
                    line += value((r * columns) + c);
                    t[((r + 1) * (columns + 1)) + c + 1] = t[(r * (columns + 1)) + c + 1] + line;
                }
            }

            return t;
        }

        // The mean observed height of a box, or not a number if under a quarter of it was observed.
        double Mean(int c0, int r0, int c1, int r1)
        {
            (c0, r0, c1, r1) = (Math.Max(c0, 0), Math.Max(r0, 0), Math.Min(c1, columns), Math.Min(r1, rows));
            return c1 > c0 && r1 > r0 && Box(counts, c0, r0, c1, r1) * 4 >= (c1 - c0) * (r1 - r0) ? Box(sums, c0, r0, c1, r1) / Box(counts, c0, r0, c1, r1) : double.NaN;
        }

        double Box(double[] t, int c0, int r0, int c1, int r1) =>
            t[(r1 * (columns + 1)) + c1] - t[(r0 * (columns + 1)) + c1] - t[(r1 * (columns + 1)) + c0] + t[(r0 * (columns + 1)) + c0];

        var (across, along) = ((columns + Cell - 1) / Cell, (rows + Cell - 1) / Cell);
        var means = new double[across * along];
        for (var i = 0; i < means.Length; i++)
        {
            var (c, r) = (i % across * Cell, i / across * Cell);
            means[i] = Mean(c, r, c + Cell, r + Cell);
        }

        var ground = new (double Up, double PerColumn, double PerRow)?[means.Length];
        for (var i = 0; i < means.Length; i++)
        {
            ground[i] = LocalGround(means, across, along, i % across, i / across);
        }

        var above = new float[points.Length];
        var slopes = new float[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var (c, r) = (i % columns, i / columns);
            var plane = ground[(r / Cell * across) + (c / Cell)];
            above[i] = !inside[i] || plane is not { } p ? float.NaN
                : (float)(points[i].Z - p.Up - (p.PerColumn * ((c % Cell) - ((Cell - 1) / 2.0)) / Cell) - (p.PerRow * ((r % Cell) - ((Cell - 1) / 2.0)) / Cell));
            // Means of 5 x 5 mm, 8 mm apart.
            var (x, y) = ((Mean(c + 2, r - 2, c + 7, r + 3) - Mean(c - 6, r - 2, c - 1, r + 3)) / 0.008, (Mean(c - 2, r + 2, c + 3, r + 7) - Mean(c - 2, r - 6, c + 3, r - 1)) / 0.008);
            slopes[i] = inside[i] ? float.RadiansToDegrees((float)Math.Atan(Math.Sqrt((x * x) + (y * y)))) : float.NaN;
        }

        // A swell of soil can stand as high as a stone, but it has no steep side near.
        var steep = Table(i => observed[i] && slopes[i] >= SteepDegrees ? 1 : 0);
        var standsOut = new bool[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var (c0, r0) = (Math.Max(0, (i % columns) - SideReach), Math.Max(0, (i / columns) - SideReach));
            var (c1, r1) = (Math.Min(columns, (i % columns) + SideReach + 1), Math.Min(rows, (i / columns) + SideReach + 1));
            standsOut[i] = above[i] >= RaisedEdge && Box(steep, c0, r0, c1, r1) >= SideShare * (c1 - c0) * (r1 - r0);
        }

        var shapes = new CouponShape[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            // Comparisons with "not a number" are false, so a place without evidence stays Unknown.
            if (above[i] < RaisedEdge && slopes[i] < LevelDegrees)
            {
                shapes[i] = CouponShape.Level;
            }
        }

        var seen = new bool[points.Length];
        var stone = new List<int>();
        for (var start = 0; start < points.Length; start++)
        {
            if (seen[start] || !standsOut[start])
            {
                continue;
            }

            stone.Clear();
            var seeds = 0;
            seen[start] = true;
            stone.Add(start);
            for (var next = 0; next < stone.Count; next++)
            {
                var i = stone[next];
                seeds += observed[i] && (above[i] >= RaisedSeed || (above[i] >= SteepSeed && slopes[i] >= SteepDegrees)) ? 1 : 0;
                foreach (var j in (ReadOnlySpan<int>)[i % columns > 0 ? i - 1 : i, i % columns < columns - 1 ? i + 1 : i, Math.Max(i - columns, i % columns), i + columns < points.Length ? i + columns : i])
                {
                    if (!seen[j] && standsOut[j])
                    {
                        seen[j] = true;
                        stone.Add(j);
                    }
                }
            }

            if (seeds > 0 && stone.Count >= SmallestStone)
            {
                stone.ForEach(i => shapes[i] = CouponShape.Raised);
            }
        }

        return new Sol3ShapeMask(shapes, slopes);
    }

    /// <summary>
    /// A tilted plane through a window's ordinary ground: fit, keep what lies near the middle of the misfits, fit again.
    /// Stones and dips both drop out while they cover less than half. The tilt matters, or the high side of any gentle
    /// slope would pass for a stone.
    /// </summary>
    private static (double Up, double PerColumn, double PerRow)? LocalGround(double[] means, int across, int along, int column, int row)
    {
        var cells = new List<(double X, double Y, double Z)>();
        for (var r = Math.Max(0, row - Reach); r <= Math.Min(along - 1, row + Reach); r++)
        {
            for (var c = Math.Max(0, column - Reach); c <= Math.Min(across - 1, column + Reach); c++)
            {
                if (means[(r * across) + c] is var z && !double.IsNaN(z))
                {
                    cells.Add((c - column, r - row, z));
                }
            }
        }

        if (cells.Count < EnoughCells)
        {
            return null;
        }

        var kept = cells;
        (double Up, double A, double B)? plane = null;
        for (var round = 0; round < 12; round++)
        {
            double n = kept.Count, x = 0, y = 0, z = 0;
            kept.ForEach(p => (x, y, z) = (x + (p.X / n), y + (p.Y / n), z + (p.Z / n)));
            double xx = 0, xy = 0, yy = 0, xz = 0, yz = 0;
            foreach (var p in kept)
            {
                var (dx, dy, dz) = (p.X - x, p.Y - y, p.Z - z);
                (xx, xy, yy, xz, yz) = (xx + (dx * dx), xy + (dx * dy), yy + (dy * dy), xz + (dx * dz), yz + (dy * dz));
            }

            var det = (xx * yy) - (xy * xy);
            if (det <= 1e-9 * xx * yy)
            {
                return plane; // one line of cells has no tilt across it
            }

            var (a, b) = (((xz * yy) - (yz * xy)) / det, ((yz * xx) - (xz * xy)) / det);
            var up = z - (a * x) - (b * y);
            plane = (up, a, b);
            double Misfit((double X, double Y, double Z) p) => p.Z - up - (a * p.X) - (b * p.Y);
            var middle = cells.Select(Misfit).Order().ElementAt(cells.Count / 2);
            var next = cells.FindAll(p => Misfit(p) - middle is > -0.004 and < 0.002);
            if (next.Count < cells.Count * 3 / 10 || next.SequenceEqual(kept))
            {
                break;
            }

            kept = next;
        }

        return plane;
    }

    private static float Smooth(float t) => (t = Math.Clamp(t, 0, 1)) * t * (3 - (2 * t));
}

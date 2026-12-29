using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The drawn triangles of a square-celled ground: each cell is cut from its north-west corner to its south-east one.
/// The posts are kept as the floats that are drawn, whatever their distance. A cell that is not drawn is unknown.
/// </summary>
internal sealed class WalkGrid
{
    /// <summary>Metres: no ground of this app lies further from its origin or higher above it. What does is unknown.</summary>
    public const float Farthest = 100_000;

    private readonly float[] _east, _south; // ascending: from west to east, and from north to south
    private readonly float[] _up; // row by row from the north-west; NaN where unknown
    private readonly bool[] _drawn; // per cell

    private WalkGrid(float[] east, float[] south, float[] up, bool[] drawn)
    {
        (_east, _south, _up, _drawn) = (east, south, up, drawn);
        if (east.Length < 2 || south.Length < 2 || !Ascending(east) || !Ascending(south)) throw new InvalidDataException("a grid needs two columns and two rows or more, each at a place of its own");

        static bool Ascending(float[] posts) => posts[0] >= -Farthest && posts[^1] <= Farthest && posts.Zip(posts.Skip(1)).All(p => p.First < p.Second);
    }

    public int Columns => _east.Length;

    public int Rows => _south.Length;

    /// <summary>A grid from its posts. A cell is drawn where its four corners have a height.</summary>
    /// <param name="up">Metres up at a column and a row, counted from the north-west.</param>
    public static WalkGrid FromPosts(double firstEast, double firstNorth, double eastPerColumn, double northPerRow, int columns, int rows, Func<int, int, float?> up)
    {
        if (columns < 2 || rows < 2) throw new InvalidDataException("a grid needs two columns and two rows or more");
        var east = Enumerable.Range(0, columns).Select(c => (float)(firstEast + (c * eastPerColumn))).ToArray();
        var south = Enumerable.Range(0, rows).Select(r => -(float)(firstNorth + (r * northPerRow))).ToArray();
        var heights = new float[columns * rows];
        for (var i = 0; i < heights.Length; i++) heights[i] = up(i % columns, i / columns) is { } h && Math.Abs(h) <= Farthest ? h : float.NaN;
        var drawn = new bool[(columns - 1) * (rows - 1)];
        for (var i = 0; i < drawn.Length; i++)
        {
            var post = (i / (columns - 1) * columns) + (i % (columns - 1));
            drawn[i] = float.IsFinite(heights[post] + heights[post + 1] + heights[post + columns] + heights[post + columns + 1]);
        }

        return new WalkGrid(east, south, heights, drawn);
    }

    /// <summary>
    /// The grid behind a drawn ground: two triangles to a cell, as <see cref="Geometry.AddQuad(List{Vertex}, Vertex, Vertex, Vertex, Vertex)"/>
    /// writes them. A mesh of any other make is refused, so that nobody walks on something else than what is drawn.
    /// </summary>
    public static WalkGrid FromMesh(Vertex[] mesh)
    {
        if (mesh.Length == 0 || mesh.Length % 6 != 0 || !mesh.All(v => float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z))) throw new InvalidDataException("not the mesh of a grid");
        var (east, south) = (Places(v => v.X), Places(v => v.Z));
        var up = new float[east.Length * south.Length];
        Array.Fill(up, float.NaN);
        var drawn = new bool[Math.Max(0, (east.Length - 1) * (south.Length - 1))];
        for (var i = 0; i < mesh.Length; i += 6)
        {
            Vector3 nw = mesh[i].Position, ne = mesh[i + 1].Position, se = mesh[i + 2].Position, sw = mesh[i + 5].Position;
            var (column, row) = (Array.BinarySearch(east, nw.X), Array.BinarySearch(south, nw.Z));
            var cut = mesh[i + 3].Position == nw && mesh[i + 4].Position == se && ne.Z == nw.Z && sw.X == nw.X && se.X == ne.X && se.Z == sw.Z;
            if (!cut || column + 1 >= east.Length || row + 1 >= south.Length || se.X != east[column + 1] || se.Z != south[row + 1] || drawn[(row * (east.Length - 1)) + column]) throw new InvalidDataException("not the mesh of a grid");
            drawn[(row * (east.Length - 1)) + column] = true;
            Post(column, row, nw);
            Post(column + 1, row, ne);
            Post(column + 1, row + 1, se);
            Post(column, row + 1, sw);
        }

        return new WalkGrid(east, south, up, drawn);

        float[] Places(Func<Vector3, float> of) => [.. mesh.Select(v => of(v.Position)).Distinct().Order()];

        void Post(int column, int row, Vector3 at)
        {
            ref var known = ref up[(row * east.Length) + column];
            if (Math.Abs(at.Y) > Farthest || (float.IsFinite(known) && known != at.Y)) throw new InvalidDataException("not the mesh of a grid");
            known = at.Y;
        }
    }

    public float East(int column) => _east[column];

    public float North(int row) => -_south[row];

    /// <summary>The height of a corner of a known cell.</summary>
    public float Up(int column, int row) => _up[(row * Columns) + column];

    /// <summary>The cell a place is in; the nearest one for a place outside.</summary>
    public (int Column, int Row) Cell(double east, double north)
    {
        return (Last(_east, east), Last(_south, -north));

        static int Last(float[] posts, double at)
        {
            var (low, high) = (0, posts.Length - 2);
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (posts[middle] <= at) low = middle;
                else high = middle - 1;
            }

            return low;
        }
    }

    /// <summary>Which post is nearest to a place, row by row from the north-west.</summary>
    public int Post(double east, double north)
    {
        var (column, row) = Cell(east, north);
        if (_east[column + 1] - east < east - _east[column]) column++;
        if (_south[row + 1] + north < -north - _south[row]) row++;
        return (row * Columns) + column;
    }

    public bool Known(int column, int row) => column >= 0 && row >= 0 && column < Columns - 1 && row < Rows - 1 && _drawn[(row * (Columns - 1)) + column];

    /// <summary>Whether a place is this far inside the outer posts. False for a place that is not a number.</summary>
    public bool Inside(Vector2 at, float metres) =>
        at.X >= _east[0] + metres && at.X <= _east[^1] - metres && -at.Y >= _south[0] + metres && -at.Y <= _south[^1] - metres;

    /// <summary>The height of the drawn ground, or null outside it.</summary>
    public float? At(float east, float north)
    {
        if (!Inside(new(east, north), 0)) return null;
        var (c, r) = Cell(east, north);
        if (!Known(c, r)) return null;
        float a = Up(c, r), b = Up(c + 1, r), d = Up(c + 1, r + 1), e = Up(c, r + 1);
        var (x, y) = ((east - East(c)) / (East(c + 1) - East(c)), (north - North(r)) / (North(r + 1) - North(r)));
        return x >= y ? a + ((b - a) * x) + ((d - b) * y) : a + ((d - e) * x) + ((e - a) * y);
    }
}

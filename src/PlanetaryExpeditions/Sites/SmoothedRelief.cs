using System.Numerics;
using System.Runtime.InteropServices;

namespace PlanetaryExpeditions;

/// <summary>
/// For the eye only: the metres to add to each post of a tile when it is drawn, where the bumps of its survey are the survey's own noise.
/// No file of heights changes. The camera keeps clear of the higher of the two grounds, the measured one and the drawn one.
/// </summary>
internal sealed class SmoothedRelief
{
    private readonly float[] _added;
    private readonly int _columns, _rows;

    /// <param name="most">No post may move farther than this, in metres.</param>
    /// <param name="bytes">The file as it was read and checked. See <see cref="SitePins"/>.</param>
    /// <exception cref="InvalidDataException">It breaks a rule.</exception>
    public SmoothedRelief(byte[] bytes, int columns, int rows, float most)
    {
        (_added, _columns, _rows) = (MemoryMarshal.Cast<byte, float>(bytes).ToArray(), columns, rows);
        Guard(_added, columns, rows, most);
    }

    /// <summary>Whatever the bytes say of themselves: nothing moves too far, and nothing at all on the two outer rows, where the tile meets the next grid.</summary>
    internal static void Guard(float[] added, int columns, int rows, float most)
    {
        if (added.Length != columns * rows) throw new InvalidDataException("the smoothed relief has another size than its tile");
        for (var i = 0; i < added.Length; i++)
        {
            if (!(MathF.Abs(added[i]) <= most)) throw new InvalidDataException("the smoothed relief moves a post too far");
            var (row, column) = (i / columns, i % columns);
            if (added[i] != 0 && (Math.Min(row, column) < 2 || row > rows - 3 || column > columns - 3)) throw new InvalidDataException("the smoothed relief moves the edge of the tile");
        }
    }

    /// <summary>The tile's own triangles with their corners moved, lit by the slopes between the new corners.</summary>
    public Vertex[] Draw(Vertex[] mesh)
    {
        var (low, high) = Ends(mesh);
        var (stepEast, stepSouth) = ((high.X - low.X) / (_columns - 1), (high.Y - low.Y) / (_rows - 1));
        int Post(Vector3 at) => ((int)MathF.Round((at.Z - low.Y) / stepSouth) * _columns) + (int)MathF.Round((at.X - low.X) / stepEast);
        var up = new float[_columns * _rows];
        Array.Fill(up, float.NaN);
        foreach (var v in mesh) up[Post(v.Position)] = v.Position.Y + _added[Post(v.Position)];
        if (up.Any(float.IsNaN)) throw new InvalidDataException("the smoothed relief was made for a tile without holes");
        var drawn = new Vertex[mesh.Length];
        for (var i = 0; i < mesh.Length; i++)
        {
            var (v, at) = (mesh[i], Post(mesh[i].Position));
            var (row, column) = (at / _columns, at % _columns);
            drawn[i] = row is 0 || column is 0 || row == _rows - 1 || column == _columns - 1 ? v : v with
            {
                Position = v.Position with { Y = up[at] },
                Normal = Vector3.Normalize(new((up[at - 1] - up[at + 1]) / (2 * stepEast), 1, (up[at - _columns] - up[at + _columns]) / (2 * stepSouth))),
            };
        }

        return drawn;
    }

    /// <summary>The higher of the measured and the drawn ground, by east and north, for a camera to keep clear of.</summary>
    public Func<float, float, float?> Higher(Func<float, float, float?> measured, Vertex[] mesh)
    {
        var (low, high) = Ends(mesh);
        return (east, north) =>
        {
            if (measured(east, north) is not { } ground) return null;
            var (x, y) = ((east - low.X) / (high.X - low.X) * (_columns - 1), (-north - low.Y) / (high.Y - low.Y) * (_rows - 1));
            var (column, row) = (Math.Clamp((int)x, 0, _columns - 2), Math.Clamp((int)y, 0, _rows - 2));
            var at = (row * _columns) + column;
            var most = MathF.Max(MathF.Max(_added[at], _added[at + 1]), MathF.Max(_added[at + _columns], _added[at + _columns + 1]));
            return ground + MathF.Max(most, 0);
        };
    }

    private static (Vector2 Low, Vector2 High) Ends(Vertex[] mesh)
    {
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var v in mesh) (low, high) = (Vector2.Min(low, new(v.Position.X, v.Position.Z)), Vector2.Max(high, new(v.Position.X, v.Position.Z)));
        return (low, high);
    }
}

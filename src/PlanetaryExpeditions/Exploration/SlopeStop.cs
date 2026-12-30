using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Ground that a walker leaves alone where it is too steep, in any direction: up, down or across. It goes through every
/// drawn triangle that a step touches, so no face is too narrow to count. What is unknown is refused: ground that is not
/// drawn, and a cell with an unknown cell beside it. It changes no height.
/// </summary>
/// <remarks>
/// There is no way to walk on ground that is too steep, not even off it. Whoever is put there stays until the stage
/// puts them back, as <see cref="WalkCamera.Reset"/> does; so a stage must open where <see cref="Stands"/> is true.
/// </remarks>
internal sealed class SlopeStop : IWalkContact
{
    private const double Rounding = 1e-6; // metres: a step this close to a triangle touches it
    private const double Clearance = 1e-3; // metres: nobody stops nearer than this, so the next step does not start on the edge

    private readonly WalkGrid _ground;
    private readonly double _steepest; // rise over run, squared
    private readonly float _speed, _eyeHeight, _margin;

    /// <param name="steepestDegrees">The steepest ground to stand on.</param>
    /// <param name="margin">Metres to keep from the end of the ground.</param>
    public SlopeStop(WalkGrid ground, float steepestDegrees, float walkSpeed, float eyeHeight = WalkCamera.EyeHeight, float margin = 0)
    {
        if (!(steepestDegrees is > 0 and < 90)) throw new ArgumentOutOfRangeException(nameof(steepestDegrees), "a slope between 0 and 90 degrees is needed");
        if (!(walkSpeed > 0) || !float.IsFinite(walkSpeed)) throw new ArgumentOutOfRangeException(nameof(walkSpeed), "a finite pace is needed");
        if (!(eyeHeight > 0) || !float.IsFinite(eyeHeight)) throw new ArgumentOutOfRangeException(nameof(eyeHeight), "an eye above the ground is needed");
        if (!(margin >= 0) || !float.IsFinite(margin)) throw new ArgumentOutOfRangeException(nameof(margin), "a finite margin is needed");
        (_ground, _speed, _eyeHeight, _margin) = (ground, walkSpeed, eyeHeight, margin);
        _steepest = Math.Pow(Math.Tan(double.DegreesToRadians(steepestDegrees)), 2);
    }

    private enum Found
    {
        Clear,
        Steep,
        Unknown,
    }

    /// <summary>Whether a move was refused because of the slope since this was last set to false. The end of the known ground does not count.</summary>
    public bool Refused { get; set; }

    /// <summary>Whether somebody can stand at a place, and so walk from it.</summary>
    public bool Stands(Vector2 at) => Look(at) == Found.Clear;

    public bool TryMove(Vector2 from, Vector2 to)
    {
        var found = Look(from);
        if (found == Found.Clear) found = Look(to);
        if (found == Found.Clear) found = Sweep(from, to, Rounding);
        Refused |= found == Found.Steep;
        return found == Found.Clear;
    }

    public float Speed(Vector2 at) => _speed;

    /// <summary>The eye's height over known ground, however steep; null wherever a move is refused because something is unknown.</summary>
    public float? EyeAt(Vector2 at) => Look(at) == Found.Unknown ? null : _ground.At(at.X, at.Y) + _eyeHeight;

    private Found Look(Vector2 at) => _ground.Inside(at, _margin) ? Sweep(at, at, Clearance) : Found.Unknown;

    /// <summary>What the triangles nearer than some metres to a line hold. Both ends must be on the grid.</summary>
    private Found Sweep(Vector2 from, Vector2 to, double reach)
    {
        var steep = false;
        Point a = new(from.X, from.Y), b = new(to.X, to.Y);
        var (first, last) = (_ground.Cell(0, Math.Max(a.North, b.North) + reach).Row, _ground.Cell(0, Math.Min(a.North, b.North) - reach).Row);
        for (var row = first; row <= last; row++)
        {
            // The part of the line that comes this near to the row, and every column as near to that part.
            var (enter, leave) = (0.0, 1.0);
            if (a.North != b.North)
            {
                var (s, t) = ((_ground.North(row) + reach - a.North) / (b.North - a.North), (_ground.North(row + 1) - reach - a.North) / (b.North - a.North));
                (enter, leave) = (Math.Clamp(Math.Min(s, t), 0, 1), Math.Clamp(Math.Max(s, t), 0, 1));
            }

            var (one, other) = (a.East + ((b.East - a.East) * enter), a.East + ((b.East - a.East) * leave));
            var (west, east) = (_ground.Cell(Math.Min(one, other) - reach, 0).Column, _ground.Cell(Math.Max(one, other) + reach, 0).Column);
            for (var column = west; column <= east; column++)
            {
                Point nw = new(_ground.East(column), _ground.North(row)), se = new(_ground.East(column + 1), _ground.North(row + 1));
                Point ne = new(se.East, nw.North), sw = new(nw.East, se.North);
                var (upper, lower) = (Near(a, b, nw, ne, se, reach), Near(a, b, nw, se, sw, reach));
                if (!upper && !lower) continue;
                for (var r = row - 1; r <= row + 1; r++)
                {
                    for (var c = column - 1; c <= column + 1; c++)
                    {
                        if (!_ground.Known(c, r)) return Found.Unknown;
                    }
                }

                double upNw = _ground.Up(column, row), upNe = _ground.Up(column + 1, row), upSe = _ground.Up(column + 1, row + 1), upSw = _ground.Up(column, row + 1);
                var (width, height) = (se.East - nw.East, nw.North - se.North);
                steep |= upper && Slope((upNe - upNw) / width, (upNe - upSe) / height) > _steepest;
                steep |= lower && Slope((upSe - upSw) / width, (upNw - upSw) / height) > _steepest;
            }
        }

        return steep ? Found.Steep : Found.Clear;

        static double Slope(double east, double north) => (east * east) + (north * north);
    }

    /// <summary>Whether a line comes this near to a triangle, seen from above.</summary>
    private static bool Near(Point a, Point b, Point p, Point q, Point r, double reach)
    {
        return Holds(a) || Close(p, q) || Close(q, r) || Close(r, p);

        bool Holds(Point at)
        {
            var (x, y, z) = (Side(p, q, at), Side(q, r, at), Side(r, p, at));
            return (x >= 0 && y >= 0 && z >= 0) || (x <= 0 && y <= 0 && z <= 0);
        }

        bool Close(Point c, Point d) =>
            (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0) ||
            Math.Min(Math.Min(Away(a, c, d), Away(b, c, d)), Math.Min(Away(c, a, b), Away(d, a, b))) <= reach * reach;
    }

    private static double Side(Point a, Point b, Point at) => ((b.East - a.East) * (at.North - a.North)) - ((b.North - a.North) * (at.East - a.East));

    /// <summary>Square metres from a point to a line's nearest place.</summary>
    private static double Away(Point at, Point a, Point b)
    {
        var (east, north) = (b.East - a.East, b.North - a.North);
        var length = (east * east) + (north * north);
        var t = length == 0 ? 0 : Math.Clamp((((at.East - a.East) * east) + ((at.North - a.North) * north)) / length, 0, 1);
        var (x, y) = (at.East - a.East - (t * east), at.North - a.North - (t * north));
        return (x * x) + (y * y);
    }

    private readonly record struct Point(double East, double North);
}

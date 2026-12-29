using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The rocks of one drawn mesh, for robots to stop at. A rock is a group of triangles that share corners, read from the
/// ordinary mesh that is uploaded. There is no second list of rocks to keep in step, and the finer levels of detail,
/// which stay inside the ordinary stones, change nothing. Relief is not in here: that is the ground's business.
/// A robot that touches a rock is refused the step. Nothing is pushed, climbed or simulated.
/// </summary>
internal sealed class SolidRocks
{
    public const string Variable = "PLANETARY_ROCK_CONTACT";

    /// <summary>Lower stones are scenery: gravel and chips. They are counted, but no robot can ask about them.</summary>
    public const float LowestKept = .03f;

    /// <summary>How deep a robot may touch, in metres, before it counts: rounding, not a permission to sink in.</summary>
    public const float Touch = .005f;

    private const float Bin = 1; // metres

    /// <param name="Height">From the ground under it to its top, in metres.</param>
    /// <param name="Name">Of an obstacle that was added; a rock of the mesh has none.</param>
    internal readonly record struct Rock(int Id, Vector3 Low, Vector3 High, float Height, int First, int Count, string? Name = null)
    {
        /// <summary>The longer side of its box, seen from above.</summary>
        public float Width => MathF.Max(High.X - Low.X, High.Z - Low.Z);
    }

    /// <summary>Which rocks stop a robot: all from <paramref name="Always"/> up, and from <paramref name="Low"/> up those at least so wide. An added obstacle always does.</summary>
    internal readonly record struct Limit(float Low, float Wide, float Always)
    {
        public bool Stops(Rock rock) => rock.Name is not null || rock.Height >= Always || (rock.Height >= Low && rock.Width >= Wide);
    }

    /// <param name="Depth">How far the rock's top reaches into the robot, at the deepest place.</param>
    internal readonly record struct Hit(Rock Rock, int Part, Vector3 Place, float Depth);

    private readonly Vector3[] _corners;
    private readonly Dictionary<(int, int), int[]> _bins;
    private readonly Func<float, float, float?> _inspected;
    private readonly int[] _seen; // the last question in which a rock came up, so that no rock is tested twice
    private int _question;
    private Vector3[] _local = new Vector3[256];

    private SolidRocks(Rock[] rocks, Vector3[] corners, int scenery, Func<float, float, float?> inspected)
    {
        (Rocks, _corners, _bins, Scenery, _inspected) = (rocks, corners, Binned(rocks), scenery, inspected);
        _seen = new int[rocks.Length];
    }

    /// <summary>On, unless "0": then the rover drives as before, through every rock. That is for comparisons.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable) != "0";

    public IReadOnlyList<Rock> Rocks { get; }

    /// <summary>How many stones are too low to be kept.</summary>
    public int Scenery { get; }

    /// <param name="stones">Three corners for each triangle, and nothing but stones: no ground, no label.</param>
    /// <param name="ground">The ground they stand on, by east and north. Where it is unknown, so are the rocks.</param>
    public static SolidRocks From(IReadOnlyList<Vector3> stones, Func<float, float, float?> ground)
    {
        if (stones.Count % 3 != 0) throw new ArgumentException("The stones are not made of whole triangles.");
        var points = new Dictionary<Vector3, int>();
        var parent = new List<int>();
        var ends = new int[stones.Count / 3];
        for (var i = 0; i < stones.Count; i += 3)
        {
            var a = Point(stones[i]);
            parent[Root(Point(stones[i + 1]))] = Root(a);
            parent[Root(Point(stones[i + 2]))] = Root(a);
            ends[i / 3] = a;
        }

        var (rocks, corners, scenery) = (new List<Rock>(), new List<Vector3>(), 0);
        // Numbered in the order of the mesh, so the same mesh always gives the same numbers.
        foreach (var stone in Enumerable.Range(0, ends.Length).GroupBy(t => Root(ends[t])))
        {
            var start = corners.Count;
            var (low, high, height) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0f);
            foreach (var t in stone)
                for (var k = 0; k < 3; k++)
                {
                    var p = stones[(t * 3) + k];
                    corners.Add(p);
                    (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
                    if (ground(p.X, -p.Z) is { } g) height = MathF.Max(height, p.Y - g);
                }

            if (!float.IsFinite(low.X + low.Y + low.Z + high.X + high.Y + high.Z)) throw new InvalidDataException("A stone has a corner that is not a number.");
            if (height >= LowestKept)
            {
                rocks.Add(new(rocks.Count, low, high, height, start, corners.Count - start));
                continue;
            }

            corners.RemoveRange(start, corners.Count - start);
            scenery++;
        }

        return new([.. rocks], [.. corners], scenery, ground);

        int Point(Vector3 p)
        {
            if (points.TryGetValue(p, out var index)) return index;
            points[p] = index = parent.Count;
            parent.Add(index);
            return index;
        }

        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
    }

    private static Dictionary<(int, int), int[]> Binned(Rock[] rocks)
    {
        var bins = new Dictionary<(int, int), List<int>>();
        foreach (var rock in rocks)
            for (var x = ToBin(rock.Low.X); x <= ToBin(rock.High.X); x++)
                for (var z = ToBin(rock.Low.Z); z <= ToBin(rock.High.Z); z++)
                {
                    if (!bins.TryGetValue((x, z), out var bin)) bins[(x, z)] = bin = [];
                    bin.Add(rock.Id);
                }

        return bins.ToDictionary(b => b.Key, b => b.Value.ToArray());
    }

    /// <summary>These rocks and those of another mesh drawn over the same ground, numbered after them.</summary>
    public SolidRocks And(SolidRocks more) => new(
        [.. Rocks, .. more.Rocks.Select(r => r with { Id = r.Id + Rocks.Count, First = r.First + _corners.Length })], [.. _corners, .. more._corners], Scenery + more.Scenery, _inspected);

    /// <summary>The same rocks over more ground, whose own mesh is known to hold no stone. A joined tile's is such.</summary>
    public SolidRocks Over(Func<float, float, float?> ground) => new([.. Rocks], _corners, Scenery, ground);

    /// <summary>
    /// These rocks and one obstacle that the mesh does not hold, such as a mission's rock or its patch of soft sand. It
    /// stops every robot, whatever its height. For sand, give a low block over the patch: 5 cm is enough for a wheel.
    /// </summary>
    /// <param name="shape">Three corners for each triangle, in the scene's own axes.</param>
    public SolidRocks With(string name, IReadOnlyList<Vector3> shape)
    {
        if (string.IsNullOrWhiteSpace(name) || shape.Count == 0 || shape.Count % 3 != 0) throw new ArgumentException("An obstacle needs a name and whole triangles.");
        var (low, high) = (shape.Aggregate(Vector3.Min), shape.Aggregate(Vector3.Max));
        if (!float.IsFinite((high - low).LengthSquared())) throw new InvalidDataException("An obstacle has a corner that is not a number.");
        var height = shape.Max(p => _inspected(p.X, -p.Z) is { } g ? p.Y - g : 0);
        return new([.. Rocks, new(Rocks.Count, low, high, height, _corners.Length, shape.Count, name)], [.. _corners, .. shape], Scenery, _inspected);
    }

    /// <summary>Whether the mesh that was read covers a place, by east and north. Elsewhere "no rock" would be a guess.</summary>
    public bool Covers(float east, float north) => _inspected(east, north) is { } height && float.IsFinite(height);

    /// <summary>The rock that reaches deepest into a robot standing like this, or null if it stands clear of all of them.</summary>
    /// <param name="stand">From the robot's own axes to the scene. It turns and moves, and does not stretch.</param>
    /// <param name="limit">Which rocks stop this robot.</param>
    /// <param name="leaving">Rocks it already stood in, which it may leave.</param>
    public Hit? Deepest(RobotUnderside robot, Matrix4x4 stand, Limit limit, IReadOnlySet<int>? leaving = null)
    {
        if (limit.Low < LowestKept || limit.Always < limit.Low) throw new ArgumentOutOfRangeException(nameof(limit), "Stones this low are not in the list.");
        var (low, high) = robot.Bounds(stand);
        _question++;
        Hit? deepest = null;
        for (var x = ToBin(low.X); x <= ToBin(high.X); x++)
            for (var z = ToBin(low.Y); z <= ToBin(high.Y); z++)
            {
                if (!_bins.TryGetValue((x, z), out var bin)) continue;
                foreach (var id in bin)
                {
                    if (_seen[id] == _question) continue;
                    _seen[id] = _question;
                    var rock = Rocks[id];
                    if (!limit.Stops(rock) || rock.High.X < low.X || rock.Low.X > high.X || rock.High.Z < low.Y || rock.Low.Z > high.Y
                        || leaving?.Contains(id) == true) continue;
                    if (Into(robot, stand, rock) is { } hit && !(hit.Depth <= deepest?.Depth)) deepest = hit;
                }
            }

        return deepest;
    }

    // Both the robot from below and the stone from above are seen along the robot's own upright, so a tilt is exact.
    private Hit? Into(RobotUnderside robot, Matrix4x4 stand, Rock rock)
    {
        if (_local.Length < rock.Count) _local = new Vector3[rock.Count];
        Vector3 right = new(stand.M11, stand.M12, stand.M13), up = new(stand.M21, stand.M22, stand.M23), fore = new(stand.M31, stand.M32, stand.M33);
        var highest = float.MinValue;
        for (var i = 0; i < rock.Count; i++)
        {
            var d = _corners[rock.First + i] - stand.Translation;
            _local[i] = new(Vector3.Dot(d, right), Vector3.Dot(d, up), Vector3.Dot(d, fore));
            highest = MathF.Max(highest, _local[i].Y);
        }

        var (depth, place, part) = (Touch, default(Vector3), 0);
        if (highest <= robot.Lowest + Touch) return null;
        for (var i = 0; i < rock.Count; i += 3) robot.Under(_local[i], _local[i + 1], _local[i + 2], ref depth, ref place, ref part);
        return depth > Touch ? new(rock, part, Vector3.Transform(place, stand), depth) : null;
    }

    private static int ToBin(float metres) => (int)MathF.Floor(metres / Bin);
}

/// <summary>
/// A robot seen from below, in its own axes: how high its lowest triangle is over each small square. Wheels, arms and
/// belly come from the mesh that is drawn, so a low rock can pass between the wheels and a high one cannot.
/// </summary>
internal sealed class RobotUnderside
{
    public const float Square = .025f; // metres

    private readonly float[] _height;
    private readonly byte[] _part;
    private readonly int _columns, _rows;
    private readonly Vector2 _corner;

    /// <param name="parts">Triangles of each part, three corners each, x to the left, y up and z ahead.</param>
    public RobotUnderside(params IReadOnlyList<Vector3>[] parts)
    {
        if (parts.Length is 0 or > byte.MaxValue || parts.Any(p => p.Count == 0 || p.Count % 3 != 0)) throw new InvalidDataException("A robot's underside needs whole triangles.");
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var p in parts.SelectMany(p => p)) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        if (!float.IsFinite((high - low).LengthSquared()) || MathF.Max(high.X - low.X, high.Z - low.Z) > 20) throw new InvalidDataException("A robot's underside has no usable size.");
        (_corner, Lowest) = (new(low.X, low.Z), low.Y);
        (_columns, _rows) = ((int)((high.X - low.X) / Square) + 1, (int)((high.Z - low.Z) / Square) + 1);
        _height = new float[_columns * _rows];
        _part = new byte[_height.Length];
        Array.Fill(_height, float.PositiveInfinity);
        for (var part = 0; part < parts.Length; part++)
            for (var i = 0; i < parts[part].Count; i += 3)
            {
                Vector3 a = parts[part][i], ab = parts[part][i + 1] - a, ac = parts[part][i + 2] - a;
                // Points no more than half a square apart, corners included.
                var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(ab.Length(), MathF.Max(ac.Length(), (ac - ab).Length())) * 2 / Square));
                for (var u = 0; u <= steps; u++)
                    for (var v = 0; v <= steps - u; v++)
                    {
                        var p = a + (ab * ((float)u / steps)) + (ac * ((float)v / steps));
                        var at = Index(p.X, p.Z);
                        if (at < 0 || p.Y >= _height[at]) continue;
                        (_height[at], _part[at]) = (p.Y, (byte)part);
                    }
            }

        Reach = new[] { low.X, high.X }.Max(x => new[] { low.Z, high.Z }.Max(z => new Vector2(x, z).Length()));
    }

    public float Lowest { get; }

    /// <summary>The farthest corner from the robot's middle: what a turn moves most.</summary>
    public float Reach { get; }

    /// <summary>The scene's x and z that this robot can cover, standing like this.</summary>
    public (Vector2 Low, Vector2 High) Bounds(Matrix4x4 stand)
    {
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var corner in Outline(stand)) (low, high) = (Vector2.Min(low, corner), Vector2.Max(high, corner));
        return (low - new Vector2(Square), high + new Vector2(Square));
    }

    /// <summary>The corners and edge middles of the rectangle around the robot, at the ground and one metre up it.</summary>
    public IEnumerable<Vector2> Outline(Matrix4x4 stand)
    {
        for (var up = 0; up <= 1; up++)
            for (var x = 0; x <= 2; x++)
                for (var z = 0; z <= 2; z++)
                {
                    if (x == 1 && z == 1) continue;
                    var p = Vector3.Transform(new(_corner.X + (_columns * Square * x / 2), up, _corner.Y + (_rows * Square * z / 2)), stand);
                    yield return new(p.X, p.Z);
                }
    }

    /// <summary>Lowers the robot onto one triangle of a stone and keeps the place where the triangle reaches in deepest.</summary>
    internal void Under(Vector3 a, Vector3 b, Vector3 c, ref float depth, ref Vector3 place, ref int part)
    {
        // Its corners, so that a triangle smaller than a square is not missed; then every square whose middle it covers.
        Test(a, ref depth, ref place, ref part);
        Test(b, ref depth, ref place, ref part);
        Test(c, ref depth, ref place, ref part);
        var area = ((b.X - a.X) * (c.Z - a.Z)) - ((b.Z - a.Z) * (c.X - a.X));
        if (MathF.Abs(area) < 1e-9f) return; // upright: the triangles beside it hold its edges
        var x0 = Math.Max(0, (int)MathF.Floor((MathF.Min(a.X, MathF.Min(b.X, c.X)) - _corner.X) / Square));
        var x1 = Math.Min(_columns - 1, (int)MathF.Floor((MathF.Max(a.X, MathF.Max(b.X, c.X)) - _corner.X) / Square));
        var z0 = Math.Max(0, (int)MathF.Floor((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - _corner.Y) / Square));
        var z1 = Math.Min(_rows - 1, (int)MathF.Floor((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - _corner.Y) / Square));
        var top = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
        for (var row = z0; row <= z1; row++)
            for (var column = x0; column <= x1; column++)
            {
                if (top - _height[(row * _columns) + column] <= depth) continue;
                var (x, z) = (_corner.X + ((column + .5f) * Square), _corner.Y + ((row + .5f) * Square));
                var u = (((x - a.X) * (c.Z - a.Z)) - ((z - a.Z) * (c.X - a.X))) / area;
                var v = (((b.X - a.X) * (z - a.Z)) - ((b.Z - a.Z) * (x - a.X))) / area;
                if (u < 0 || v < 0 || u + v > 1) continue;
                Test(new(x, a.Y + (u * (b.Y - a.Y)) + (v * (c.Y - a.Y)), z), ref depth, ref place, ref part);
            }
    }

    private void Test(Vector3 p, ref float depth, ref Vector3 place, ref int part)
    {
        var at = Index(p.X, p.Z);
        if (at < 0 || p.Y - _height[at] <= depth) return;
        (depth, place, part) = (p.Y - _height[at], p, _part[at]);
    }

    private int Index(float x, float z)
    {
        var (column, row) = ((int)MathF.Floor((x - _corner.X) / Square), (int)MathF.Floor((z - _corner.Y) / Square));
        return column < 0 || row < 0 || column >= _columns || row >= _rows ? -1 : (row * _columns) + column;
    }
}

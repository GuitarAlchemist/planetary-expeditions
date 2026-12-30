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
    /// <param name="Sand">A piece of a small dune: a robot goes over it or lands beside it, a walker walks on it.</param>
    internal readonly record struct Rock(int Id, Vector3 Low, Vector3 High, float Height, int First, int Count, string? Name = null, bool Sand = false)
    {
        /// <summary>The longer side of its box, seen from above.</summary>
        public float Width => MathF.Max(High.X - Low.X, High.Z - Low.Z);

        /// <summary>What it is and how high, to read on screen.</summary>
        public string Label(bool french) => Name ?? $"{(Sand ? "dune" : french ? "roche" : "rock")} {MathF.Round(Height * 100)} cm";
    }

    /// <summary>Which rocks stop a robot: all from <paramref name="Always"/> up, and from <paramref name="Low"/> up those at least so wide. An added obstacle always does.</summary>
    /// <param name="Sand">From this height up a piece of a dune counts too, however narrow. A piece has no height of its own to compare with a stone's.</param>
    internal readonly record struct Limit(float Low, float Wide, float Always, float Sand = 0)
    {
        public bool Stops(Rock rock) => rock.Sand ? rock.Height >= Sand : rock.Name is not null || rock.Height >= Always || (rock.Height >= Low && rock.Width >= Wide);
    }

    /// <param name="Depth">How far the rock's top reaches into the robot, at the deepest place.</param>
    internal readonly record struct Hit(Rock Rock, int Part, Vector3 Place, float Depth);

    /// <param name="Place">Its nearest point that is in the way, by the scene's x and z.</param>
    internal readonly record struct Near(Rock Rock, Vector2 Place, float Distance);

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

    /// <summary>Whether anybody asks for the rocks of a mesh. Off, no list is made and everybody goes through them, as before.</summary>
    public static bool Enabled => ForRover || ForDrone || ForWalker;

    /// <summary>Whether they stop the rover. Its other switches do nothing for rocks without this one.</summary>
    public static bool ForRover => RobotSwitches.On(Variable);

    /// <summary>Whether the drone keeps out of them, in the air and when it lands.</summary>
    public static bool ForDrone => RobotSwitches.On(RobotSwitches.Drone);

    /// <summary>Whether they stop the walking camera.</summary>
    public static bool ForWalker => RobotSwitches.On(RobotSwitches.Walker);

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

    /// <summary>
    /// Small dunes, by the square metre: no outline of theirs matters, only the surface that is drawn. Nothing sinks into them and
    /// nothing slides: that is not simulated.
    /// </summary>
    /// <param name="surface">Three corners for each triangle, as drawn. What lies under the ground all over is left out.</param>
    public static SolidRocks Dunes(IReadOnlyList<Vector3> surface, Func<float, float, float?> ground)
    {
        if (surface.Count % 3 != 0) throw new ArgumentException("The dunes are not made of whole triangles.");
        var (pieces, corners) = (new List<Rock>(), new List<Vector3>());
        foreach (var piece in Enumerable.Range(0, surface.Count / 3).GroupBy(t => (surface[t * 3] + surface[(t * 3) + 1] + surface[(t * 3) + 2]) / 3 is var m ? (ToBin(m.X), ToBin(m.Z)) : default).OrderBy(p => p.Key))
        {
            var start = corners.Count;
            var (low, high, height) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0f);
            foreach (var t in piece)
                for (var k = 0; k < 3; k++)
                {
                    var p = surface[(t * 3) + k];
                    corners.Add(p);
                    (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
                    if (ground(p.X, -p.Z) is { } g) height = MathF.Max(height, p.Y - g);
                }

            if (!float.IsFinite(low.X + low.Y + low.Z + high.X + high.Y + high.Z)) throw new InvalidDataException("A dune has a corner that is not a number.");
            if (height > 0) pieces.Add(new(pieces.Count, low, high, height, start, corners.Count - start, Sand: true));
            else corners.RemoveRange(start, corners.Count - start);
        }

        return new([.. pieces], [.. corners], 0, ground);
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

    /// <summary>The rock with a part higher than <paramref name="above"/> over the feet nearest to them, if that is nearer than <paramref name="radius"/>.</summary>
    /// <param name="inside">Rocks it already stood in, which it may leave.</param>
    public Near? Nearest(Vector3 feet, float radius, float above, IReadOnlySet<int>? inside = null)
    {
        Vector2 at = new(feet.X, feet.Z);
        var level = feet.Y + above;
        Near? nearest = null;
        for (var x = ToBin(at.X - radius); x <= ToBin(at.X + radius); x++)
            for (var z = ToBin(at.Y - radius); z <= ToBin(at.Y + radius); z++)
            {
                if (!_bins.TryGetValue((x, z), out var bin)) continue;
                foreach (var id in bin)
                {
                    var rock = Rocks[id];
                    if (rock.High.Y <= level || rock.Height < above || rock.High.X < at.X - radius || rock.Low.X > at.X + radius || rock.High.Z < at.Y - radius || rock.Low.Z > at.Y + radius
                        || inside?.Contains(id) == true) continue;
                    for (var i = 0; i < rock.Count; i += 3)
                    {
                        var place = Above(_corners.AsSpan(rock.First + i, 3), level, at);
                        var distance = Vector2.Distance(place, at);
                        if (distance < (nearest?.Distance ?? radius)) nearest = new(rock, place, distance);
                    }
                }
            }

        return nearest;
    }

    /// <summary>The highest point of any rock right over or under a place, by the scene's x and z, or null if there is no rock.</summary>
    /// <param name="sand">Only the dunes: what a walker stands on.</param>
    public float? Top(float x, float z, bool sand = false)
    {
        float? top = null;
        if (!_bins.TryGetValue((ToBin(x), ToBin(z)), out var bin)) return null;
        foreach (var id in bin)
        {
            var rock = Rocks[id];
            if ((sand && !rock.Sand) || x < rock.Low.X || x > rock.High.X || z < rock.Low.Z || z > rock.High.Z || rock.High.Y <= top) continue;
            for (var i = rock.First; i < rock.First + rock.Count; i += 3)
            {
                Vector3 a = _corners[i], ab = _corners[i + 1] - a, ac = _corners[i + 2] - a;
                var area = (ab.X * ac.Z) - (ab.Z * ac.X);
                if (MathF.Abs(area) < 1e-9f) continue;
                var (u, v) = ((((x - a.X) * ac.Z) - ((z - a.Z) * ac.X)) / area, ((ab.X * (z - a.Z)) - (ab.Z * (x - a.X))) / area);
                if (u >= 0 && v >= 0 && u + v <= 1) top = MathF.Max(top ?? float.MinValue, a.Y + (u * ab.Y) + (v * ac.Y));
            }
        }

        return top;
    }

    /// <summary>
    /// How deep the rocks reach into a wheel, or how far they stay below it: negative then. That is how far the wheel has
    /// to rise to roll over them. Null if there is none under or before it.
    /// </summary>
    /// <param name="wheel">From the wheel to the scene: its axle along x, its middle at 0.</param>
    public Hit? Roll(Matrix4x4 wheel, float radius, float halfWidth, Limit limit, IReadOnlySet<int>? leaving = null)
    {
        Vector3 axle = new(wheel.M11, wheel.M12, wheel.M13), up = new(wheel.M21, wheel.M22, wheel.M23), fore = new(wheel.M31, wheel.M32, wheel.M33);
        var middle = wheel.Translation;
        var reach = radius + halfWidth; // more than any part of the wheel, however it leans
        _question++;
        Hit? deepest = null;
        for (var x = ToBin(middle.X - reach); x <= ToBin(middle.X + reach); x++)
            for (var z = ToBin(middle.Z - reach); z <= ToBin(middle.Z + reach); z++)
            {
                if (!_bins.TryGetValue((x, z), out var bin)) continue;
                foreach (var id in bin)
                {
                    if (_seen[id] == _question) continue;
                    _seen[id] = _question;
                    var rock = Rocks[id];
                    if (!limit.Stops(rock) || rock.High.X < middle.X - reach || rock.Low.X > middle.X + reach || rock.High.Z < middle.Z - reach || rock.Low.Z > middle.Z + reach
                        || leaving?.Contains(id) == true) continue;
                    if (_local.Length < rock.Count) _local = new Vector3[rock.Count];
                    for (var i = 0; i < rock.Count; i++)
                    {
                        var d = _corners[rock.First + i] - middle;
                        _local[i] = new(Vector3.Dot(d, axle), Vector3.Dot(d, up), Vector3.Dot(d, fore));
                    }

                    for (var i = 0; i < rock.Count; i += 3)
                        if (Under(_local.AsSpan(i, 3), radius, halfWidth) is { } at && !(at.Depth <= deepest?.Depth))
                            deepest = new(rock, 0, Vector3.Transform(at.Place, wheel), at.Depth);
                }
            }

        return deepest;
    }

    // Where one triangle reaches highest over the wheel's lower rim. Along a straight edge that height is concave, and over
    // a flat triangle its highest place lies on an edge, so the edges of the part in front of the tread are enough.
    private static (Vector3 Place, float Depth)? Under(ReadOnlySpan<Vector3> triangle, float radius, float halfWidth)
    {
        Span<Vector3> part = stackalloc Vector3[9], next = stackalloc Vector3[9];
        triangle.CopyTo(part);
        var count = 3;
        for (var side = 0; side < 4 && count > 0; side++)
        {
            var kept = 0;
            for (var i = 0; i < count; i++)
            {
                Vector3 a = part[i], b = part[(i + 1) % count];
                float inA = Inside(a, side), inB = Inside(b, side);
                if (inA >= 0) next[kept++] = a;
                if (inA >= 0 != inB >= 0) next[kept++] = Vector3.Lerp(a, b, inA / (inA - inB));
            }

            next[..kept].CopyTo(part);
            count = kept;
        }

        (Vector3 Place, float Depth)? best = null;
        for (var i = 0; i < count; i++)
        {
            Vector3 a = part[i], ab = part[(i + 1) % count] - a;
            Try(a, ref best);
            if (MathF.Abs(ab.Z) < 1e-6f) continue;
            var rise = ab.Y / ab.Z;
            var top = radius * rise / MathF.Sqrt(1 + (rise * rise));
            Try(a + (ab * Math.Clamp((top - a.Z) / ab.Z, 0, 1)), ref best);
        }

        return best;

        float Inside(Vector3 p, int side) => side switch { 0 => p.X + halfWidth, 1 => halfWidth - p.X, 2 => p.Z + radius, _ => radius - p.Z };

        void Try(Vector3 p, ref (Vector3 Place, float Depth)? best)
        {
            var depth = p.Y + MathF.Sqrt(MathF.Max(0, (radius * radius) - (p.Z * p.Z)));
            if (!(depth <= best?.Depth)) best = (p, depth);
        }
    }

    // The point nearest to "at", seen from above, of the part of a triangle that is higher than the level.
    private static Vector2 Above(ReadOnlySpan<Vector3> triangle, float level, Vector2 at)
    {
        Span<Vector2> part = stackalloc Vector2[4];
        var count = 0;
        for (var i = 0; i < 3; i++)
        {
            Vector3 a = triangle[i], b = triangle[(i + 1) % 3];
            if (a.Y > level) part[count++] = new(a.X, a.Z);
            if (a.Y > level == b.Y > level) continue;
            var cut = Vector3.Lerp(a, b, (level - a.Y) / (b.Y - a.Y));
            part[count++] = new(cut.X, cut.Z);
        }

        var (nearest, left, right) = (new Vector2(float.PositiveInfinity), false, false);
        for (var i = 0; i < count; i++)
        {
            Vector2 a = part[i], ab = part[(i + 1) % count] - a, to = at - a;
            var side = (ab.X * to.Y) - (ab.Y * to.X);
            (left, right) = (left || side >= 0, right || side <= 0);
            var place = a + (ab * (ab.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(to, ab) / ab.LengthSquared(), 0, 1) : 0));
            if (!(Vector2.DistanceSquared(place, at) >= Vector2.DistanceSquared(nearest, at))) nearest = place;
        }

        return count > 0 && !(left && right) ? at : nearest;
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

/// <summary>
/// The changes to the robots and the walker that nobody has qualified on a real card yet. Each has a switch of its own and all are
/// off: without a setting, everybody moves and is drawn as before them. "1" turns one on. <see cref="All"/> turns on every one that
/// has no setting of its own, for films and trials; "0" then still keeps one out.
/// </summary>
internal static class RobotSwitches
{
    public const string All = "PLANETARY_SOLID_ROCKS";
    public const string Drone = "PLANETARY_DRONE_ROCKS";
    public const string Walker = "PLANETARY_WALK_ROCKS";

    public static bool On(string variable) => Environment.GetEnvironmentVariable(variable) switch
    {
        "1" => true,
        null or "" => Environment.GetEnvironmentVariable(All) == "1",
        _ => false,
    };
}

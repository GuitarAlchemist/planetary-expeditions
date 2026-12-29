using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Perseverance's rocker-bogie, read from the displayed model. On each side a rocker carries the front wheel and, at its
/// other end, a bogie with the middle and the rear wheel. The two rockers turn against each other, so the body leans half
/// as much as one of them. This only says how the rover stands when each wheel is so much higher than on even ground:
/// there is no weight, grip or motor in it.
/// </summary>
internal sealed class RoverSuspension
{
    public const string Variable = "PLANETARY_ROVER_CLIMB";

    /// <summary>"0": the wheels do not turn on their axles, as before.</summary>
    public const string RollVariable = "PLANETARY_ROVER_ROLL";

    /// <summary>"0": the corner wheels stay straight, as before. They also do where the arms are off.</summary>
    public const string SteerVariable = "PLANETARY_ROVER_STEER";

    /// <summary>The highest rock a wheel goes over: NASA gives 40 cm for the real rover.</summary>
    public const float Highest = .40f;

    /// <summary>Every stone in the list lifts a wheel, from 3 cm up.</summary>
    public static readonly SolidRocks.Limit Felt = new(SolidRocks.LowestKept, 0, SolidRocks.LowestKept);

    public const int Arms = 4, Wheels = 6; // right rocker, right bogie, left rocker, left bogie; wheels right then left, each from the rear
    public const int Necks = 4; // what holds a corner wheel and turns with it: rear right, front right, rear left, front left

    // The arms' joints in the model, by height and length: the hub between the body and the rocker, and the bogie's.
    private static readonly Vector2 Hub = new(.89f, .21f), Bogie = new(.665f, -.54f);

    private readonly Vector3[] _middles = new Vector3[Wheels];
    private readonly float[] _radii = new float[Wheels];
    private readonly RobotUnderside[] _parts; // the body, then the arms, then the necks

    private RoverSuspension(IReadOnlyList<Vector3>[] parts, Vector3[][] wheels, Run[] runs)
    {
        _parts = [.. parts.Select(p => new RobotUnderside(p))];
        Runs = runs;
        for (var i = 0; i < Wheels; i++)
        {
            var (low, high) = (wheels[i].Aggregate(Vector3.Min), wheels[i].Aggregate(Vector3.Max));
            _middles[i] = (low + high) / 2;
            _radii[i] = _middles[i].Y - low.Y;
            HalfWidth = MathF.Max(HalfWidth, (high.X - low.X) / 2);
        }
    }

    /// <summary>On, unless "0": then a rock stops the rover, as before.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable) != "0";
    public static bool Rolls => Environment.GetEnvironmentVariable(RollVariable) != "0";
    public static bool Steers => Environment.GetEnvironmentVariable(SteerVariable) != "0";

    /// <summary>Consecutive vertices of the drawn rover, body mesh first, then wheels, that move together. Part 0 is the body, then the arms, then the necks.</summary>
    /// <param name="Wheel">Which wheel turns on its axle there, or -1.</param>
    internal readonly record struct Run(int First, int Count, int Part, int Wheel = -1);

    public Run[] Runs { get; }

    public float HalfWidth { get; }

    /// <summary>The middle of each wheel on even ground, in the rover's own axes. The corner wheels turn right over theirs.</summary>
    public IReadOnlyList<Vector3> Middles => _middles;

    public IReadOnlyList<float> Radii => _radii;

    /// <summary>Whether the model's necks are known, so that its corner wheels can be steered.</summary>
    public bool CanSteer => _parts.Length > Arms + 1;

    /// <summary>The neck of a wheel, or -1 for the middle ones, which are never steered.</summary>
    public static int Neck(int wheel) => (wheel % 3) switch { 0 => wheel / 3 * 2, 2 => (wheel / 3 * 2) + 1, _ => -1 };

    /// <summary>How the rover stands on its wheels, in the axes of the even ground under it.</summary>
    /// <param name="Body">What moves the body from where it is on even ground. Then the same for each arm, with its wheels.</param>
    /// <param name="Middles">Of the wheels; <paramref name="Axle"/> is the way their axles point.</param>
    /// <param name="Necks">What moves each neck with its wheel. Null while all wheels are straight.</param>
    internal sealed record Shape(Matrix4x4 Body, Matrix4x4[] Arms, Vector3[] Middles, Vector3 Axle, Matrix4x4[]? Necks = null)
    {
        public Vector3 AxleOf(int wheel) => Necks is not null && Neck(wheel) is >= 0 and var neck ? Vector3.TransformNormal(Vector3.UnitX, Necks[neck]) : Axle;
    }

    /// <summary>Null if this is not the model whose arms are known.</summary>
    /// <param name="body">The body mesh, three corners a triangle, x to the left, y up and z ahead.</param>
    public static RoverSuspension? From(Vector3[] body, Vector3[] wheels)
    {
        const int first = 99_111, count = 76_002, whole = 394_515, tread = 204_048; // the source's own "suspension" mesh
        if (body.Length != whole || wheels.Length != tread) return null;
        var parts = new int[(whole + tread) / 3];
        foreach (var piece in Pieces(body.AsSpan(first, count)))
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var t in piece)
                for (var k = 0; k < 3; k++)
                    (low, high) = (Vector3.Min(low, body[first + (t * 3) + k]), Vector3.Max(high, body[first + (t * 3) + k]));
            var middle = (low + high) / 2;
            if (low.X < 0 && high.X > 0) continue; // the bar over the deck between both sides
            if (low.Y > .95f && MathF.Abs(middle.Z) < .5f) continue; // and its links
            var rocker = middle.Z > .3f || (middle.Z > -.6f && (high.Y > .8f || (MathF.Abs(middle.X) < .87f && middle.Z > -.5f && middle.Y > .6f)));
            // A neck hangs under the upright motor over its wheel. The parts of the motor it takes along are round.
            var neck = high.Y < .69f && MathF.Abs(middle.X) > .6f ? MathF.Abs(middle.Z - 1.095f) < .15f ? 1 : MathF.Abs(middle.Z + 1.165f) < .15f ? 0 : -1 : -1;
            foreach (var t in piece) parts[(first / 3) + t] = neck >= 0 ? Arms + 1 + (middle.X < 0 ? 0 : 2) + neck : (middle.X < 0 ? 1 : 3) + (rocker ? 0 : 1);
        }

        var treads = new List<Vector3>[Wheels];
        for (var i = 0; i < Wheels; i++) treads[i] = [];
        for (var t = 0; t < tread / 3; t++)
        {
            var middle = (wheels[t * 3] + wheels[(t * 3) + 1] + wheels[(t * 3) + 2]) / 3;
            var axle = middle.Z < -.55f ? 0 : middle.Z > .5f ? 2 : 1;
            var wheel = (middle.X < 0 ? 0 : 3) + axle;
            parts[(whole / 3) + t] = Neck(wheel) is >= 0 and var neck ? Arms + 1 + neck : 1 + Arm(wheel);
            for (var k = 0; k < 3; k++) treads[wheel].Add(wheels[(t * 3) + k]);
        }

        var runs = new List<Run>();
        for (var t = 0; t < parts.Length; t++)
        {
            var wheel = t * 3 < whole ? -1 : Enumerable.Range(0, Wheels).First(i => (Neck(i) is >= 0 and var neck ? Arms + 1 + neck : 1 + Arm(i)) == parts[t]);
            if (runs.Count > 0 && runs[^1].Part == parts[t] && runs[^1].Wheel == wheel) runs[^1] = runs[^1] with { Count = runs[^1].Count + 3 };
            else runs.Add(new(t * 3, 3, parts[t], wheel));
        }

        var solids = Enumerable.Range(0, Arms + 1 + Necks).Select(p => (IReadOnlyList<Vector3>)[.. Enumerable.Range(0, whole / 3).Where(t => parts[t] == p).SelectMany(t => new[] { body[t * 3], body[(t * 3) + 1], body[(t * 3) + 2] })]).ToArray();
        return new(solids, [.. treads.Select(t => t.ToArray())], [.. runs]);
    }

    /// <summary>For checks: arms of boxes, with the real joints.</summary>
    internal static RoverSuspension Of(IReadOnlyList<Vector3>[] bodyAndArms, Vector3[][] wheels) => new(bodyAndArms, wheels, []);

    // Triangles that share corners.
    private static List<int>[] Pieces(ReadOnlySpan<Vector3> corners)
    {
        var points = new Dictionary<Vector3, int>();
        var parent = new List<int>();
        var ends = new int[corners.Length / 3];
        for (var i = 0; i < corners.Length; i++)
        {
            if (!points.TryGetValue(corners[i], out var point))
            {
                points[corners[i]] = point = parent.Count;
                parent.Add(point);
            }

            if (i % 3 == 0) ends[i / 3] = point;
            else parent[Root(point)] = Root(ends[i / 3]);
        }

        return [.. Enumerable.Range(0, ends.Length).GroupBy(t => Root(ends[t])).Select(g => g.ToList())];

        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
    }

    /// <summary>On even ground, with the corner wheels steered so far: radians to the left, by wheel.</summary>
    public Matrix4x4[]? Steer(ReadOnlySpan<float> steers, Matrix4x4[]? arms = null)
    {
        if (steers.IndexOfAnyExcept(0f) < 0) return null;
        var necks = new Matrix4x4[Necks];
        for (var i = 0; i < Wheels; i++)
            if (Neck(i) is >= 0 and var neck)
                necks[neck] = Matrix4x4.CreateRotationY(steers[i], _middles[i]) * (arms?[Arm(i)] ?? Matrix4x4.Identity);
        return necks;
    }

    /// <summary>How it stands with each wheel's middle so many metres higher than on even ground, and steered so far.</summary>
    public Shape Solve(ReadOnlySpan<float> lifts, ReadOnlySpan<float> steers = default)
    {
        // Six joints for six wheels: the body's height, pitch and roll, the rockers against each other, and each bogie.
        Span<float> joints = stackalloc float[Wheels], miss = stackalloc float[Wheels], moved = stackalloc float[Wheels];
        Span<float> slope = stackalloc float[Wheels * Wheels];
        joints.Clear();
        const float nudge = 1e-3f;
        for (var round = 0; round < 8; round++)
        {
            Heights(joints, miss);
            var worst = 0f;
            for (var i = 0; i < Wheels; i++) worst = MathF.Max(worst, MathF.Abs(miss[i] = _middles[i].Y + lifts[i] - miss[i]));
            if (worst < 2e-5f) break;
            for (var j = 0; j < Wheels; j++)
            {
                var was = joints[j];
                joints[j] = was + nudge;
                Heights(joints, moved);
                joints[j] = was;
                for (var i = 0; i < Wheels; i++) slope[(i * Wheels) + j] = (moved[i] - (_middles[i].Y + lifts[i] - miss[i])) / nudge;
            }

            Eliminate(slope, miss);
            for (var j = 0; j < Wheels; j++) joints[j] = Math.Clamp(joints[j] + miss[j], -1, 1);
        }

        var arms = new Matrix4x4[Arms];
        var body = Joints(joints, arms);
        var middles = new Vector3[Wheels];
        for (var i = 0; i < Wheels; i++) middles[i] = Vector3.Transform(_middles[i], arms[Arm(i)]);
        return new(body, arms, middles, Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitX, body)), Steer(steers, arms));
    }

    private static int Arm(int wheel) => (wheel / 3 * 2) + (wheel % 3 == 2 ? 0 : 1);

    private void Heights(ReadOnlySpan<float> joints, Span<float> heights)
    {
        Span<Matrix4x4> arms = stackalloc Matrix4x4[Arms];
        Joints(joints, arms);
        for (var i = 0; i < Wheels; i++) heights[i] = Vector3.Transform(_middles[i], arms[Arm(i)]).Y;
    }

    private static Matrix4x4 Joints(ReadOnlySpan<float> joints, Span<Matrix4x4> arms)
    {
        // The point between both hubs stays over its place on the ground.
        var hubs = new Vector3(0, Hub.X, Hub.Y);
        var body = Matrix4x4.CreateTranslation(-hubs) * Matrix4x4.CreateRotationX(joints[1]) * Matrix4x4.CreateRotationZ(joints[2])
            * Matrix4x4.CreateTranslation(hubs + new Vector3(0, joints[0], 0));
        for (var side = 0; side < 2; side++)
        {
            arms[side * 2] = Matrix4x4.CreateRotationX(side == 0 ? joints[3] : -joints[3], hubs) * body;
            arms[(side * 2) + 1] = Matrix4x4.CreateRotationX(joints[4 + side], new(0, Bogie.X, Bogie.Y)) * arms[side * 2];
        }

        return body;
    }

    // Gauss with the largest pivot; the joints' effects are far from dependent.
    private static void Eliminate(Span<float> m, Span<float> v)
    {
        const int n = Wheels;
        for (var c = 0; c < n; c++)
        {
            var pivot = c;
            for (var r = c + 1; r < n; r++)
                if (MathF.Abs(m[(r * n) + c]) > MathF.Abs(m[(pivot * n) + c])) pivot = r;
            for (var k = 0; k < n; k++) (m[(c * n) + k], m[(pivot * n) + k]) = (m[(pivot * n) + k], m[(c * n) + k]);
            (v[c], v[pivot]) = (v[pivot], v[c]);
            for (var r = 0; r < n; r++)
            {
                if (r == c) continue;
                var f = m[(r * n) + c] / m[(c * n) + c];
                for (var k = c; k < n; k++) m[(r * n) + k] -= f * m[(c * n) + k];
                v[r] -= f * v[c];
            }
        }

        for (var c = 0; c < n; c++) v[c] /= m[(c * n) + c];
    }

    /// <summary>From one wheel's own axes to the scene, for <see cref="SolidRocks.Roll"/>.</summary>
    public Matrix4x4 Wheel(Shape shape, int wheel, Matrix4x4 pose)
    {
        var axle = shape.AxleOf(wheel);
        var up = Vector3.Normalize(Vector3.UnitY - (axle * axle.Y));
        var fore = Vector3.Cross(axle, up);
        var at = shape.Middles[wheel];
        return new Matrix4x4(axle.X, axle.Y, axle.Z, 0, up.X, up.Y, up.Z, 0, fore.X, fore.Y, fore.Z, 0, at.X, at.Y, at.Z, 1) * pose;
    }

    /// <summary>How far this wheel has to rise, or may sink, to rest on the ground or on a rock; and that rock, if it is one.</summary>
    public (float Rise, SolidRocks.Hit? Rock) Rest(Shape shape, int wheel, Matrix4x4 pose, SolidRocks rocks, IReadOnlySet<int>? leaving)
    {
        var axle = shape.AxleOf(wheel);
        var level = MathF.Sqrt(1 - (axle.Y * axle.Y)); // of a leaning wheel the lower edge touches first
        var ground = (_radii[wheel] * level) + (HalfWidth * MathF.Abs(axle.Y)) - shape.Middles[wheel].Y;
        return rocks.Roll(Wheel(shape, wheel, pose), _radii[wheel], HalfWidth, Felt, leaving) is { } hit && hit.Depth / level > ground
            ? (hit.Depth / level, hit with { Part = wheel + 1 }) : (ground, null);
    }

    /// <summary>The rock nearest under or before this wheel, also one it does not quite touch.</summary>
    public SolidRocks.Hit? By(Shape shape, int wheel, Matrix4x4 pose, SolidRocks rocks, IReadOnlySet<int>? leaving) =>
        rocks.Roll(Wheel(shape, wheel, pose), _radii[wheel] + .05f, HalfWidth, Felt, leaving);

    /// <summary>A rock of this kind that this wheel would touch, just as it stands.</summary>
    public SolidRocks.Hit? Touches(Shape shape, int wheel, Matrix4x4 pose, SolidRocks rocks, SolidRocks.Limit limit, IReadOnlySet<int>? leaving) =>
        rocks.Roll(Wheel(shape, wheel, pose), _radii[wheel], HalfWidth, limit, leaving) is { } hit && hit.Depth > SolidRocks.Touch ? hit with { Part = wheel + 1 } : null;

    /// <summary>A rock that reaches into the body or an arm. The wheels are not asked here.</summary>
    public SolidRocks.Hit? Struck(Shape shape, Matrix4x4 pose, SolidRocks rocks, IReadOnlySet<int>? leaving)
    {
        for (var p = 0; p < _parts.Length; p++)
            if (rocks.Deepest(_parts[p], (p == 0 ? shape.Body : p <= Arms ? shape.Arms[p - 1] : shape.Necks?[p - Arms - 1] ?? shape.Arms[(p - Arms - 1) / 2 * 2 + (1 - ((p - Arms - 1) % 2))]) * pose, Felt, leaving) is { } hit) return hit with { Part = p == 0 ? 0 : Wheels + 1 };
        return null;
    }
}

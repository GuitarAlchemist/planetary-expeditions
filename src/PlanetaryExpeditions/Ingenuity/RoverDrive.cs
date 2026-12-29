using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Why the rover did not take the last step it was asked for.</summary>
internal enum RoverBlock { None, UnknownGround, UnevenGround, TooSteep, Helicopter, Rock, UnknownRocks }

/// <summary>
/// Drives the virtual Perseverance slowly over the measured ground. The state only changes in fixed ticks, so the same
/// sticks always give the same route. A step that would leave a wheel or the belly without known ground is not taken.
/// Nor is one that would put a rock inside a wheel or the body: with its arms it goes over the rock if it can, else it stops.
/// This is an illustration, about ten times faster than the real rover. Weight, grip and slip are not in it.
/// </summary>
internal sealed partial class RoverDrive
{
    public const double TickSeconds = 1.0 / 60;
    public const float Speed = .5f; // metres per second
    public const float TurnRate = .35f; // radians per second
    public const float LargestGap = .08f; // metres under the highest wheel: the limit the parked rover already has
    public const float HelicopterKeepOut = 2.6f; // metres between the two middles

    /// <summary>
    /// The rocks it stops at. Every one higher than LargestGap, by which the drive already lets a wheel be off. From
    /// 5 cm, a tenth of the wheel's 0.53 m, only those at least 15 cm wide: a smaller stone disappears under the 0.4 m
    /// wide wheel. That leaves all gravel and nearly all pebbles as scenery, and stops it at every slab.
    /// </summary>
    public static readonly SolidRocks.Limit Rocky = new(.05f, .15f, LargestGap);

    private const float LongestFrame = .10f;
    private const float SlopeSample = .7f; // metres each way, as for the parked rover
    private static readonly float LeastUp = MathF.Cos(25 * MathF.PI / 180);

    private readonly Vector3[] _wheels;
    private readonly Vector2 _least, _most; // the wheels' outline, in the rover's own x and z
    private readonly Func<Vector3>? _helicopter;
    private readonly Matrix4x4 _fromParked;
    private readonly RobotUnderside? _underside;
    private readonly HashSet<int> _leaving = []; // rocks it already stood in when it was told of them
    private readonly List<(string Name, IReadOnlyList<Vector3> Shape)> _obstacles = [];
    private SolidRocks? _meshRocks, _rocks; // as it was told, and with the obstacles
    private Matrix4x4 _pose;
    private double _pending;
    private float _orbitYaw, _orbitPitch;
    private Vector3? _eye;
    private ExploreView _walking;

    /// <param name="parked">Where the rover's mesh was placed. Heading 0 is the way it faces there, along +z.</param>
    /// <param name="wheels">The lowest point of each wheel, in the rover's own axes.</param>
    /// <param name="helicopter">Where the helicopter is now, if there is one to keep away from.</param>
    /// <param name="underside">The rover from below, for the rocks. Without it, rocks can't be asked about.</param>
    public RoverDrive(Vector3 parked, Vector3[] wheels, Func<float, float, float?> ground, Func<Vector3>? helicopter = null, RobotUnderside? underside = null)
    {
        _wheels = wheels;
        _least = new(wheels.Min(w => w.X), wheels.Min(w => w.Z));
        _most = new(wheels.Max(w => w.X), wheels.Max(w => w.Z));
        _helicopter = helicopter;
        _underside = underside;
        Ground = ground;
        if (Place(new(parked.X, parked.Z), 0, out var pose) is var block and not RoverBlock.None)
            throw new InvalidDataException($"The parked rover has no valid support: {block}.");
        _pose = pose;
        Matrix4x4.Invert(pose, out _fromParked);
    }

    internal readonly record struct Stick(int Forward, int Turn);

    /// <summary>The ground by east and north. It can grow while the app runs; that moves nothing by itself.</summary>
    public Func<float, float, float?> Ground { get; set; }

    /// <summary>
    /// The rocks of the mesh on screen. Null: nobody has looked for any, and the rover doesn't either. If it stands in
    /// one of them, it may drive out, and then no longer in.
    /// </summary>
    public SolidRocks? Rocks
    {
        get => _meshRocks;
        set
        {
            _meshRocks = value;
            _rocks = _obstacles.Count == 0 ? value : _obstacles.Aggregate(value ?? SolidRocks.From([], Ground), (all, one) => all.With(one.Name, one.Shape));
            _leaving.Clear();
            Rock = null;
            if (_rocks is null) OnEvenGround();
            if (_rocks is null || _underside is null) return;
            while ((Suspension is null ? _rocks.Deepest(_underside, _pose, Rocky, _leaving) : Intruder(_leaving)) is { } hit) _leaving.Add(hit.Rock.Id);
        }
    }

    /// <summary>A mission's own obstacle, refused like a rock and by its name. It stays when the mesh changes.</summary>
    public void AddObstacle(string name, IReadOnlyList<Vector3> shape)
    {
        _obstacles.Add((name, shape));
        Rocks = _meshRocks;
    }

    public void ClearObstacles()
    {
        _obstacles.Clear();
        Rocks = _meshRocks;
    }

    public bool Active { get; private set; }

    public Vector3 Position => _pose.Translation;

    /// <summary>Radians turned right since parked.</summary>
    public float Heading { get; private set; }

    public RoverBlock Blocked { get; private set; }

    /// <summary>The rock behind the last refusal, if it was a rock.</summary>
    public SolidRocks.Hit? Rock { get; private set; }

    /// <summary>Why it stands still, to read on screen. Empty when it doesn't.</summary>
    public string Reason(bool french = false)
    {
        if (Blocked == RoverBlock.None) return "";
        if (Rock is not { } hit) return !french ? Blocked.ToString() : Blocked switch
        {
            RoverBlock.UnknownGround => "sol inconnu",
            RoverBlock.UnevenGround => "sol trop inégal",
            RoverBlock.TooSteep => "pente trop forte",
            RoverBlock.Helicopter => "hélicoptère",
            _ => "roches inconnues",
        };
        // Part 0 is the body; then the right and the left wheels, each from the rear one to the front one.
        string[] parts = french ? ["châssis", "roue ar. D", "roue mil. D", "roue av. D", "roue ar. G", "roue mil. G", "roue av. G", "suspension"]
            : ["body", "rear right wheel", "middle right wheel", "front right wheel", "rear left wheel", "middle left wheel", "front left wheel", "suspension"];
        return $"{hit.Rock.Name ?? $"{(french ? "roche" : "rock")} {MathF.Round(hit.Rock.Height * 100)} cm"}, {(hit.Part < parts.Length ? parts[hit.Part] : "?")}";
    }

    public long Ticks { get; private set; }

    /// <summary>What moves the parked mesh to where the rover is. Null until it first moves: then nothing is changed.</summary>
    public Matrix4x4? Motion { get; private set; }

    /// <summary>Starts driving and keeps the walking view for the way back.</summary>
    public bool Enter(ExploreView walking)
    {
        if (Active) return false;
        (_walking, Active, _pending, Blocked, Rock) = (walking, true, 0, RoverBlock.None, null);
        (_orbitYaw, _orbitPitch, _eye) = (0, .30f, null);
        return true;
    }

    /// <summary>Stops driving. The rover stays where it is; the walking view comes back exactly.</summary>
    public ExploreView Leave()
    {
        Active = false;
        return _walking;
    }

    /// <summary>Runs the ticks that are due after some seconds. What is left over waits for the next frame.</summary>
    public void Update(float seconds, Stick stick)
    {
        if (!Active || !float.IsFinite(seconds) || seconds <= 0) return;
        _pending += Math.Min(seconds, LongestFrame);
        for (; _pending >= TickSeconds; _pending -= TickSeconds) Tick(stick);
    }

    public void Tick(Stick stick)
    {
        if (!Active) return;
        Ticks++;
        (Blocked, Rock) = (RoverBlock.None, null);
        int forward = Math.Sign(stick.Forward), turn = Math.Sign(stick.Turn);
        if (forward == 0 && turn == 0)
        {
            SettleWheels();
            return;
        }

        Blocked = TryStep(forward, turn);
        var rock = Rock;
        // Along an edge one half of the move may still be possible.
        if (Blocked != RoverBlock.None && forward != 0 && turn != 0 && TryStep(0, turn) != RoverBlock.None)
            TryStep(forward, 0);
        Rock = rock; // of the move that was asked for, as Blocked is
        if (Blocked != RoverBlock.None) SettleWheels();
    }

    /// <summary>Turns the chase camera around the rover. It never steers.</summary>
    public void Orbit(float right, float up)
    {
        if (!Active || !float.IsFinite(right) || !float.IsFinite(up)) return;
        _orbitYaw = MathF.IEEERemainder(_orbitYaw + right, MathF.Tau);
        _orbitPitch = Math.Clamp(_orbitPitch + up, .09f, 1.10f);
    }

    /// <summary>The view from behind, kept over known ground like the drone's.</summary>
    public ExploreView Camera(float seconds)
    {
        const float distance = 6.5f;
        var focus = Position + Vector3.UnitY;
        var wanted = focus - (Forward(Heading + _orbitYaw) * (distance * MathF.Cos(_orbitPitch)))
            + (Vector3.UnitY * (distance * MathF.Sin(_orbitPitch)));
        var smoothed = _eye is { } last ? Vector3.Lerp(last, wanted, 1 - MathF.Exp(-6 * Math.Clamp(seconds, 0, LongestFrame))) : wanted;
        var eye = focus + (Vector3.UnitY * 2) - (Forward(Heading) * .2f); // over the mast, if no ground is known behind
        for (var i = 1; i <= 8; i++)
        {
            var probe = Vector3.Lerp(focus, smoothed, i / 8f);
            if (Height(probe.X, probe.Z) is not { } height || probe.Y < height + .3f) break;
            if (i >= 4) eye = probe; // nearer than that is inside the rover
        }

        _eye = eye;
        return new(eye, focus);
    }

    /// <summary>Whether all wheels and the ground between them are known and even enough here, and how the rover then stands.</summary>
    internal RoverBlock Place(Vector2 at, float heading, out Matrix4x4 pose)
    {
        pose = default;
        if (Height(at.X + SlopeSample, at.Y) is not { } east || Height(at.X - SlopeSample, at.Y) is not { } west
            || Height(at.X, at.Y + SlopeSample) is not { } south || Height(at.X, at.Y - SlopeSample) is not { } north)
            return RoverBlock.UnknownGround;

        var up = Vector3.Normalize(new((west - east) / (2 * SlopeSample), 1, (north - south) / (2 * SlopeSample)));
        var right = Vector3.Normalize(Vector3.Cross(up, Forward(heading)));
        var fore = Vector3.Normalize(Vector3.Cross(right, up));
        var stand = new Matrix4x4(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, fore.X, fore.Y, fore.Z, 0, at.X, 0, at.Y, 1);

        // Every half metre or less between the wheels too, so that a missing 1 m sample can't pass under the belly.
        const int columns = 4, rows = 6;
        for (var row = 0; row <= rows; row++)
            for (var column = 0; column <= columns; column++)
            {
                var under = Vector3.Transform(new(float.Lerp(_least.X, _most.X, column / (float)columns), 0, float.Lerp(_least.Y, _most.Y, row / (float)rows)), stand);
                if (Height(under.X, under.Z) is null) return RoverBlock.UnknownGround;
            }

        float highest = float.NegativeInfinity, lowest = float.PositiveInfinity;
        foreach (var wheel in _wheels)
        {
            var point = Vector3.Transform(wheel, stand);
            if (Height(point.X, point.Z) is not { } height) return RoverBlock.UnknownGround;
            highest = MathF.Max(highest, height - point.Y);
            lowest = MathF.Min(lowest, height - point.Y);
        }

        if (highest - lowest > LargestGap) return RoverBlock.UnevenGround;
        if (up.Y < LeastUp) return RoverBlock.TooSteep;
        pose = stand with { M42 = highest };
        return RoverBlock.None;
    }

    private RoverBlock TryStep(int forward, int turn)
    {
        var heading = MathF.IEEERemainder(Heading + (turn * TurnRate * (float)TickSeconds), MathF.Tau);
        var from = new Vector2(Position.X, Position.Z);
        var way = Forward(heading) * (forward * Speed * (float)TickSeconds);
        var to = from + new Vector2(way.X, way.Z);
        if (_helicopter?.Invoke() is { } craft)
        {
            // Getting away stays possible if the drone has landed close by.
            var middle = new Vector2(craft.X, craft.Z);
            var away = Vector2.Distance(to, middle);
            if (away < HelicopterKeepOut && away < Vector2.Distance(from, middle)) return RoverBlock.Helicopter;
        }

        return Move(to, heading);
    }

    /// <summary>Goes there if the whole way is free, however long it is. Refused, it changes nothing but the reason.</summary>
    internal RoverBlock Move(Vector2 to, float heading)
    {
        if (Suspension is not null && _rocks is not null && _underside is not null) return Climb(to, heading);
        Rock = null;
        var from = new Vector2(Position.X, Position.Z);
        var turn = MathF.IEEERemainder(heading - Heading, MathF.Tau);
        // No point of the rover moves farther than one square of its underside between two looks. A tick needs one look.
        var looks = _rocks is null || _underside is null ? 1
            : Math.Max(1, (int)MathF.Ceiling((Vector2.Distance(from, to) + (MathF.Abs(turn) * _underside.Reach)) / RobotUnderside.Square));
        var pose = _pose;
        for (var look = 1; look <= looks; look++)
        {
            var part = (float)look / looks;
            var block = look == looks ? Place(to, heading, out pose) : Place(Vector2.Lerp(from, to, part), Heading + (turn * part), out pose);
            if (block == RoverBlock.None) block = AmongRocks(pose);
            if (block != RoverBlock.None) return block;
        }

        Roll(pose, null, _steers, Way(to, heading));
        (_pose, Heading, Motion) = (pose, heading, _fromParked * pose);
        if (_leaving.Count > 0) _leaving.RemoveWhere(id => !StandsIn(id));
        return RoverBlock.None;
    }

    private RoverBlock AmongRocks(Matrix4x4 pose)
    {
        if (_rocks is null || _underside is null) return RoverBlock.None;
        foreach (var edge in _underside.Outline(pose))
            if (!_rocks.Covers(edge.X, -edge.Y)) return RoverBlock.UnknownRocks;
        Rock = _rocks.Deepest(_underside, pose, Rocky, _leaving);
        return Rock is null ? RoverBlock.None : RoverBlock.Rock;
    }

    private bool StandsIn(int id) => _rocks!.Deepest(_underside!, _pose, Rocky, _leaving.Where(other => other != id).ToHashSet())?.Rock.Id == id;

    private float? Height(float x, float z) => Ground(x, -z) is { } height && float.IsFinite(height) ? height : null;

    private static Vector3 Forward(float heading) => new(-MathF.Sin(heading), 0, MathF.Cos(heading));
}

/// <summary>
/// Draws a mesh somewhere else without changing it: the view and the sun move the other way instead. Distances, sun
/// angles and shadow lookups come out as if the mesh had moved. Only what a shader reads from "up" alone is off, by
/// the change of tilt.
/// </summary>
internal static class MeshMotion
{
    public static Matrix4x4 View(Matrix4x4 motion, Matrix4x4 viewProjection) => motion * viewProjection;

    /// <summary>One column of the sun's view, as the push constants hold it.</summary>
    public static Vector4 Sun(Matrix4x4 motion, Vector4 column) => Vector4.Transform(column, Matrix4x4.Transpose(motion));
}

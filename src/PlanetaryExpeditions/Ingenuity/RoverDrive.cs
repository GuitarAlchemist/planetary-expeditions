using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Why the rover did not take the last step it was asked for.</summary>
internal enum RoverBlock { None, UnknownGround, UnevenGround, TooSteep, Helicopter }

/// <summary>
/// Drives the virtual Perseverance slowly over the measured ground. The state only changes in fixed ticks, so the same
/// sticks always give the same route. A step that would leave a wheel or the belly without known ground is not taken.
/// This is an illustration, about ten times faster than the real rover. It has no wheel, suspension or slip model.
/// </summary>
internal sealed class RoverDrive
{
    public const double TickSeconds = 1.0 / 60;
    public const float Speed = .5f; // metres per second
    public const float TurnRate = .35f; // radians per second
    public const float LargestGap = .08f; // metres under the highest wheel: the limit the parked rover already has
    public const float HelicopterKeepOut = 2.6f; // metres between the two middles

    private const float LongestFrame = .10f;
    private const float SlopeSample = .7f; // metres each way, as for the parked rover
    private static readonly float LeastUp = MathF.Cos(25 * MathF.PI / 180);

    private readonly Vector3[] _wheels;
    private readonly Vector2 _least, _most; // the wheels' outline, in the rover's own x and z
    private readonly Func<Vector3>? _helicopter;
    private readonly Matrix4x4 _fromParked;
    private Matrix4x4 _pose;
    private double _pending;
    private float _orbitYaw, _orbitPitch;
    private Vector3? _eye;
    private ExploreView _walking;

    /// <param name="parked">Where the rover's mesh was placed. Heading 0 is the way it faces there, along +z.</param>
    /// <param name="wheels">The lowest point of each wheel, in the rover's own axes.</param>
    /// <param name="helicopter">Where the helicopter is now, if there is one to keep away from.</param>
    public RoverDrive(Vector3 parked, Vector3[] wheels, Func<float, float, float?> ground, Func<Vector3>? helicopter = null)
    {
        _wheels = wheels;
        _least = new(wheels.Min(w => w.X), wheels.Min(w => w.Z));
        _most = new(wheels.Max(w => w.X), wheels.Max(w => w.Z));
        _helicopter = helicopter;
        Ground = ground;
        if (Place(new(parked.X, parked.Z), 0, out var pose) is var block and not RoverBlock.None)
            throw new InvalidDataException($"The parked rover has no valid support: {block}.");
        _pose = pose;
        Matrix4x4.Invert(pose, out _fromParked);
    }

    internal readonly record struct Stick(int Forward, int Turn);

    /// <summary>The ground by east and north. It can grow while the app runs; that moves nothing by itself.</summary>
    public Func<float, float, float?> Ground { get; set; }

    public bool Active { get; private set; }

    public Vector3 Position => _pose.Translation;

    /// <summary>Radians turned right since parked.</summary>
    public float Heading { get; private set; }

    public RoverBlock Blocked { get; private set; }

    public long Ticks { get; private set; }

    /// <summary>What moves the parked mesh to where the rover is. Null until it first moves: then nothing is changed.</summary>
    public Matrix4x4? Motion { get; private set; }

    /// <summary>Starts driving and keeps the walking view for the way back.</summary>
    public bool Enter(ExploreView walking)
    {
        if (Active) return false;
        (_walking, Active, _pending, Blocked) = (walking, true, 0, RoverBlock.None);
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
        Blocked = RoverBlock.None;
        int forward = Math.Sign(stick.Forward), turn = Math.Sign(stick.Turn);
        if (forward == 0 && turn == 0) return;

        Blocked = TryStep(forward, turn);
        // Along an edge one half of the move may still be possible.
        if (Blocked != RoverBlock.None && forward != 0 && turn != 0 && TryStep(0, turn) != RoverBlock.None)
            TryStep(forward, 0);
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

        var block = Place(to, heading, out var pose);
        if (block != RoverBlock.None) return block;
        (_pose, Heading, Motion) = (pose, heading, _fromParked * pose);
        return RoverBlock.None;
    }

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

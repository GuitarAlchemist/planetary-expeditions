using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// What Ingenuity does about rocks: it doesn't fly into one, and it doesn't put a foot or its belly down on one. A step
/// that would is not taken; the automatic flight rises instead. Told to land over a rock, it first moves to the nearest
/// clear place. Without rocks nearby the flight is the same as before, to the last bit.
/// </summary>
internal sealed partial class DroneFlight
{
    /// <summary>Every rock of 5 cm or more, however narrow: a foot would stand askew on it. Lower ones are scenery.</summary>
    public static readonly SolidRocks.Limit Rocky = new(.05f, 0, .05f);

    internal const float LandingReach = 3; // metres it may move by itself to find a clear place
    private const float LandingGrid = .25f;
    private const float Touchdown = .006f; // the height over the ground at which it stands
    private const float SideStep = 1; // metres per second towards the clear place
    private const float ClimbRate = .95f; // metres per second up beside a rock

    private readonly HashSet<int> _leaving = []; // rocks it already stood in when it was told of them
    private SolidRocks? _rocks;
    private Vector2? _clearPlace;
    private float _sinceRock;

    /// <summary>Ingenuity from below, in its own axes: the body, four legs, and the disc its rotors sweep.</summary>
    public RobotUnderside? Underside { get; init; }

    /// <summary>The rocks of the mesh on screen. Null: nobody has looked for any, and the flight doesn't either.</summary>
    public SolidRocks? Rocks
    {
        get => _rocks;
        set
        {
            _rocks = value;
            Rock = null;
            NoteRocksItStandsIn();
        }
    }

    /// <summary>The rock behind the last limit, or the one it moves away from to land.</summary>
    public SolidRocks.Hit? Rock { get; private set; }

    /// <summary>What a rock keeps it from, to read on screen. Empty if nothing.</summary>
    public string Reason(bool french = false)
    {
        if (!Active) return "";
        if (Rock is not { } hit) return LastMotionLimit.HasFlag(MotionLimit.UnknownRocks) ? french ? "roches inconnues" : "unknown rocks" : "";
        string[] parts = french ? ["corps", "pied", "pied", "pied", "pied", "rotor"] : ["body", "foot", "foot", "foot", "foot", "rotor"];
        var what = $"{hit.Rock.Name ?? $"{(french ? "roche" : "rock")} {MathF.Round(hit.Rock.Height * 100)} cm"}, {(hit.Part < parts.Length ? parts[hit.Part] : "?")}";
        return _clearPlace is null ? what : what + (french ? " : se décale" : ": moving aside");
    }

    private Matrix4x4 Stand(Vector3 at, float yaw) => Matrix4x4.CreateRotationY(MathF.PI - yaw) * Matrix4x4.CreateTranslation(at);

    private void NoteRocksItStandsIn()
    {
        _leaving.Clear();
        if (_rocks is null || Underside is null) return;
        while (_rocks.Deepest(Underside, Stand(Position, Yaw), Rocky, _leaving) is { } hit) _leaving.Add(hit.Rock.Id);
    }

    // The way there too, in looks no farther apart than one square of the underside.
    private MotionLimit InTheWay(Vector3 to, float yaw, out SolidRocks.Hit? rock)
    {
        rock = null;
        if (_rocks is null || Underside is null) return MotionLimit.None;
        var looks = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(Position, to) / RobotUnderside.Square));
        for (var look = 1; look <= looks; look++)
            if (At(look == looks ? to : Vector3.Lerp(Position, to, (float)look / looks), yaw, _leaving, out rock) is var limit and not MotionLimit.None) return limit;
        return MotionLimit.None;
    }

    private MotionLimit At(Vector3 place, float yaw, IReadOnlySet<int>? leaving, out SolidRocks.Hit? rock)
    {
        rock = null;
        var stand = Stand(place, yaw);
        foreach (var edge in Underside!.Outline(stand))
            if (!_rocks!.Covers(edge.X, -edge.Y)) return MotionLimit.UnknownRocks;
        rock = _rocks!.Deepest(Underside, stand, Rocky, leaving);
        return rock is null ? MotionLimit.None : MotionLimit.Rock;
    }

    // Takes the step, or as much of it as the rocks leave: without going down, only up or down, or not at all.
    private void MoveAmongRocks(Vector3 next, float yawBefore, float ceiling, float dt)
    {
        var limit = InTheWay(next, Yaw, out var rock);
        if (limit != MotionLimit.None)
        {
            (LastMotionLimit, Rock, _sinceRock) = (LastMotionLimit | limit, rock, 0);
            var level = next with { Y = Math.Max(next.Y, Position.Y) };
            var upright = Position with { Y = Mode == FlightMode.Survey ? Math.Max(next.Y, Math.Min(ceiling, Position.Y + (ClimbRate * dt))) : next.Y };
            if (level != next && InTheWay(level, Yaw, out _) == MotionLimit.None) (next, _velocity) = (level, _velocity with { Y = 0 });
            else if (InTheWay(upright, Yaw, out _) == MotionLimit.None) (next, _velocity) = (upright, _velocity with { X = 0, Z = 0 });
            else
            {
                (next, _velocity) = (Position, Vector3.Zero);
                if (InTheWay(next, Yaw, out _) != MotionLimit.None) Yaw = yawBefore;
            }
        }

        Position = next;
        Leave();
    }

    private void Leave()
    {
        if (_leaving.Count > 0) _leaving.RemoveWhere(id => _rocks!.Deepest(Underside!, Stand(Position, Yaw), Rocky, _leaving.Where(other => other != id).ToHashSet())?.Rock.Id != id);
    }

    /// <summary>Where it can stand: here if possible, otherwise the nearest place within reach. Null if there is none.</summary>
    private Vector2? PlaceToLand()
    {
        var here = new Vector2(Position.X, Position.Z);
        if (_rocks is null || Underside is null || CanStand(here, out _)) return here;
        for (var ring = 1; ring * LandingGrid <= LandingReach; ring++)
        {
            var around = Math.Max(8, (int)MathF.Ceiling(MathF.Tau * ring));
            for (var i = 0; i < around; i++)
            {
                var (sin, cos) = MathF.SinCos(Yaw + (MathF.Tau * i / around)); // ahead first
                var place = here + (new Vector2(sin, -cos) * (ring * LandingGrid));
                if (Vector2.DistanceSquared(place, new(_start.X, _start.Z)) < Radius * Radius && CanStand(place, out _)
                    && !CrossesRoverFootprint(Position, new(place.X, 0, place.Y))) return place;
            }
        }

        return null;
    }

    internal bool CanStand(Vector2 place, out SolidRocks.Hit? rock)
    {
        rock = null;
        return Height(new(place.X, 0, place.Y)) is { } ground && At(new(place.X, ground + Touchdown, place.Y), Yaw, null, out rock) == MotionLimit.None;
    }

    // Before it goes down: over to the clear place, and up beside a rock that is in the way.
    private void MoveAside(Vector2 place, float dt)
    {
        var way = place - new Vector2(Position.X, Position.Z);
        var step = way.Length() <= SideStep * dt ? place : new Vector2(Position.X, Position.Z) + (Vector2.Normalize(way) * (SideStep * dt));
        var next = new Vector3(step.X, Position.Y, step.Y);
        if (Height(next) is not { } ground || CrossesRoverFootprint(Position, next))
        {
            Mode = FlightMode.Manual; // cannot get there: back to the pilot
            _clearPlace = null;
            LastMotionLimit |= MotionLimit.UnknownNextGround;
            return;
        }

        next.Y = Math.Max(next.Y, ground + Clearance);
        if (InTheWay(next, Yaw, out _) != MotionLimit.None) next = Position with { Y = Math.Min(ground + Ceiling, Position.Y + (ClimbRate * dt)) };
        Position = next;
        Leave();
        if (next.X == place.X && next.Z == place.Y) _clearPlace = null;
    }
}

using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Over a rock instead of up to it. Every wheel rests on the ground or on the rock under it, the arms and the body follow,
/// and no wheel goes up or down faster than it could be seen to. A rock that is too high still stops the rover, and so does
/// one that would touch the body or an arm, one that would lean it too far, and every obstacle of a mission.
/// </summary>
internal sealed partial class RoverDrive
{
    private const float ClimbRate = .5f * (float)TickSeconds, SinkRate = 1f * (float)TickSeconds; // metres a tick, for one wheel
    private const float LargestSideStep = LargestGap; // on the spot a wheel meets rocks with its side: it goes up no more than this at once
    private const float HighestDune = .6f; // of a dune the slope counts: that is judged by how far the body leans
    private const float HighestLift = RoverSuspension.Highest + .03f; // on a rock at the limit a leaning wheel stands on its rim, a little higher than the rock
    private const float Close = .0005f; // metres: at rest

    // At the first touch, whatever part of it is lower: a rock higher than the limit, and what a mission put there.
    private static readonly SolidRocks.Limit Barrier = new(RoverSuspension.Highest, 0, RoverSuspension.Highest, float.PositiveInfinity);

    private float[] _lifts = new float[RoverSuspension.Wheels];
    private RoverSuspension.Shape? _shape; // null on even ground with straight wheels

    /// <summary>Whether a rock stops the rover whatever way it comes: with its arms, only one higher than it goes over.</summary>
    public static bool Stops(SolidRocks.Rock rock) => (RoverSuspension.Enabled ? Barrier : Rocky).Stops(rock);

    /// <summary>The arms of the displayed model. Without them, a rock stops the rover.</summary>
    public RoverSuspension? Suspension { get; init; }

    /// <summary>What moves each arm with its wheels, as <see cref="Motion"/> does the body. Null while no wheel is on a rock.</summary>
    public Matrix4x4[]? Arms { get; private set; }

    /// <summary>How much higher than on even ground each wheel stands, right then left, each from the rear, in metres.</summary>
    public IReadOnlyList<float> Lifts => _lifts;

    private readonly record struct Standing(Matrix4x4 Pose, float Heading, float[] Lifts, float[] Steers, bool Level, RoverSuspension.Shape? Shape);

    private RoverBlock Climb(Vector2 to, float heading)
    {
        var steers = Steered(to, heading, SteerRate);
        var block = Climb(to, heading, steers);
        if (block != RoverBlock.Rock || steers.AsSpan().SequenceEqual(_steers)) return block;
        // A wheel that cannot turn its side to a rock goes on as it stands.
        var rock = Rock;
        if (Climb(to, heading, _steers) == RoverBlock.None) return RoverBlock.None;
        Rock = rock;
        return block;
    }

    private RoverBlock Climb(Vector2 to, float heading, float[] steers)
    {
        Rock = null;
        var from = new Vector2(Position.X, Position.Z);
        var turn = MathF.IEEERemainder(heading - Heading, MathF.Tau);
        var looks = Math.Max(1, (int)MathF.Ceiling((Vector2.Distance(from, to) + (MathF.Abs(turn) * _underside!.Reach)) / RobotUnderside.Square));
        if (looks > 1) return Leap(from, to, turn, heading, looks);

        float[]? whole = null; // what the whole step needs
        SolidRocks.Hit?[] under = [];
        foreach (var part in (ReadOnlySpan<float>)[1, .5f, .25f, .125f])
        {
            var turned = part == 1 ? heading : Heading + (turn * part);
            if (Reach(part == 1 ? to : Vector2.Lerp(from, to, part), turned, steers, out var pose) is var block and not RoverBlock.None) return block;
            var (needed, rocks) = Rest(pose, steers);
            if (whole is null) (whole, under) = (needed, rocks);
            if (TooHigh(needed, rocks)) return RoverBlock.Rock;
            // A wheel that has to go up does not sink first. One that sinks takes its time, and while it does the others stand a little differently.
            var lifts = Slowly(pose, steers, needed, [.. _lifts.Select((lift, i) => whole[i] >= lift ? lift : lift - SinkRate)]);
            if (lifts.Where((lift, i) => lift > _lifts[i] + ClimbRate + Close).Any()) continue; // too steep for so long a step
            block = Hold(pose, turned, lifts, steers, out var there);
            if (block == RoverBlock.None) Stand(there, to, heading);
            else if (Rock?.Part is > 0 and <= RoverSuspension.Wheels) continue; // nearly: a shorter step
            return block;
        }

        // The rock's face is steeper than any step: the wheel goes up it first, and the rover gives way a little.
        var steepest = Enumerable.Range(0, _lifts.Length).MaxBy(i => whole![i] - _lifts[i]);
        if (from != to || whole![steepest] - _lifts[steepest] <= LargestSideStep)
        {
            var lifts = _lifts.Select((lift, i) => MathF.Max(lift, MathF.Min(whole![i], lift + ClimbRate))).ToArray();
            foreach (var back in (ReadOnlySpan<float>)[0, .5f, 1])
                if (Place(from - ((to - from) * back), Heading, out var pose) == RoverBlock.None && Hold(pose, Heading, lifts, steers, out var there) == RoverBlock.None)
                {
                    Stand(there, to, heading);
                    return RoverBlock.None;
                }
        }

        Rock = under[steepest] ?? Rock ?? under.FirstOrDefault(rock => rock is not null);
        return RoverBlock.Rock;
    }

    // Not a tick: the whole way in small steps, each wheel as fast as it must, and all of it or nothing.
    private RoverBlock Leap(Vector2 from, Vector2 to, float turn, float heading, int looks)
    {
        var (pose, start, lifts, shape, motion, arms, steers, necks, rolls) = (_pose, Heading, _lifts, _shape, Motion, Arms, _steers, Necks, (float[])_rolls.Clone());
        var leaving = _leaving.ToArray();
        for (var look = 1; look <= looks; look++)
        {
            var turned = look == looks ? heading : start + (turn * look / looks);
            var at = look == looks ? to : Vector2.Lerp(from, to, (float)look / looks);
            var steered = Steered(at, turned, MathF.PI);
            var block = Reach(at, turned, steered, out var next);
            var there = default(Standing);
            if (block == RoverBlock.None)
            {
                var (needed, rocks) = Rest(next, steered);
                block = TooHigh(needed, rocks) ? RoverBlock.Rock : Hold(next, turned, needed, steered, out there);
            }

            if (block == RoverBlock.None)
            {
                Stand(there, at, turned);
                continue;
            }

            (_pose, Heading, _lifts, _shape, Motion, Arms, _steers, Necks, _rolls) = (pose, start, lifts, shape, motion, arms, steers, necks, rolls);
            _leaving.UnionWith(leaving);
            return block;
        }

        return RoverBlock.None;
    }

    // The ground there, and nothing on it that stops the rover at the first touch.
    private RoverBlock Reach(Vector2 at, float heading, float[] steers, out Matrix4x4 pose)
    {
        if (Place(at, heading, out pose) is var block and not RoverBlock.None) return block;
        foreach (var edge in _underside!.Outline(pose))
            if (!_rocks!.Covers(edge.X, -edge.Y)) return RoverBlock.UnknownRocks;
        var shape = _shape is not null && steers == _steers ? _shape : Suspension!.Solve(_lifts, steers);
        for (var i = 0; i < _lifts.Length; i++)
            if (Suspension!.Touches(shape, i, pose, _rocks!, Barrier, _leaving) is { } wall)
            {
                Rock = wall;
                return RoverBlock.Rock;
            }

        return RoverBlock.None;
    }

    // Each wheel up or down until it rests on something. A wheel that rises also swings ahead or back, so it takes a few rounds.
    private (float[] Lifts, SolidRocks.Hit?[] Under) Rest(Matrix4x4 pose, float[] steers, float[]? least = null)
    {
        var lifts = (float[])_lifts.Clone();
        var under = new SolidRocks.Hit?[lifts.Length];
        for (var round = 0; round < 8; round++)
        {
            var shape = Suspension!.Solve(lifts, steers);
            var off = 0f;
            for (var i = 0; i < lifts.Length; i++)
            {
                var (rise, rock) = Suspension.Rest(shape, i, pose, _rocks!, _leaving);
                under[i] = rock ?? under[i]; // also one it has just risen clear of
                if (round > 4) rise = MathF.Max(rise, 0); // before a steep face it would swing to and fro: the higher place holds
                var lift = Math.Clamp(lifts[i] + rise, least is null ? 0 : MathF.Max(0, least[i]), 2 * RoverSuspension.Highest);
                off = MathF.Max(off, MathF.Abs(lift - lifts[i]));
                lifts[i] = lift;
            }

            if (off < Close) break;
        }

        return (lifts, under);
    }

    // As they rest, but none lower than it can have sunk to by now.
    private float[] Slowly(Matrix4x4 pose, float[] steers, float[] needed, float[] least) => needed.Where((lift, i) => lift < least[i]).Any() ? Rest(pose, steers, least).Lifts : needed;

    private bool TooHigh(float[] lifts, SolidRocks.Hit?[] under)
    {
        for (var i = 0; i < lifts.Length; i++)
            if (under[i] is { } rock && lifts[i] > (rock.Rock.Sand ? HighestDune : HighestLift))
            {
                Rock = rock;
                return true;
            }

        return false;
    }

    /// <summary>The rover with its wheels just so high, or a little higher. Refused if a rock is in a wheel, an arm or the body, or if it leans too far.</summary>
    private RoverBlock Hold(Matrix4x4 pose, float heading, float[] lifts, float[] steers, out Standing there)
    {
        there = default;
        lifts = (float[])lifts.Clone();
        var shape = Suspension!.Solve(lifts, steers);
        for (var round = 0; round < 4; round++)
        {
            // An arm that lags moves the other wheels a little: they follow, by millimetres. On the ground a leaning wheel stands on its rim.
            Rock = null;
            var (most, off) = (0f, 0f);
            for (var i = 0; i < lifts.Length; i++)
            {
                var (rise, rock) = Suspension.Rest(shape, i, pose, _rocks!, _leaving);
                if (rise <= Close) continue;
                off = MathF.Max(off, rise);
                if (rock is not null && rise > most) (most, Rock) = (rise, rock);
                lifts[i] += rise;
            }

            if (off <= Close) break;
            if (most > 2 * SolidRocks.Touch) return RoverBlock.Rock;
            shape = Suspension.Solve(lifts, steers);
        }

        if (Rock is not null) return RoverBlock.Rock;
        Rock = Suspension.Struck(shape, pose, _rocks!, _leaving);
        if (Rock is not null) return RoverBlock.Rock;
        var level = lifts.All(lift => lift < Close);
        if (!level && Vector3.TransformNormal(Vector3.UnitY, shape.Body * pose).Y < LeastUp) return RoverBlock.TooSteep;
        there = new(pose, heading, level ? new float[lifts.Length] : lifts, steers, level, level && shape.Necks is null ? null : shape);
        return RoverBlock.None;
    }

    /// <param name="to">Where it was asked to go: that is the way its wheels turn. Null: a wheel comes to rest by itself.</param>
    private void Stand(Standing there, Vector2? to = null, float heading = 0)
    {
        Roll(there.Pose, there.Shape, there.Steers, to is { } place ? Way(place, heading) : null);
        (_pose, Heading, _lifts, _steers, _shape) = (there.Pose, there.Heading, there.Lifts, there.Steers, there.Shape);
        Motion = _fromParked * (there.Level ? _pose : _shape!.Body * _pose);
        Arms = there.Level ? null : _shape!.Arms.Select(arm => _fromParked * (arm * _pose)).ToArray();
        Necks = (there.Level ? Suspension!.Steer(_steers) : _shape!.Necks)?.Select(neck => _fromParked * (neck * _pose)).ToArray();
        if (_leaving.Count > 0) _leaving.RemoveWhere(id => Intruder(_leaving.Where(other => other != id).ToHashSet())?.Rock.Id != id);
    }

    // Nobody knows of rocks any more, so nothing carries a wheel.
    private void OnEvenGround()
    {
        if (_shape is null) return;
        (_lifts, _shape, Motion, Arms) = (new float[_lifts.Length], null, _fromParked * _pose, null);
        (_steers, Necks) = (new float[_steers.Length], null);
    }

    /// <summary>With no key held, or refused, a wheel that was on its way comes to rest.</summary>
    private void SettleWheels()
    {
        if (Arms is null || _shape is null || _rocks is null) return;
        var rock = Rock;
        var (needed, _) = Rest(_pose, _steers);
        if (needed.Where((lift, i) => lift < _lifts[i] - Close).Any()
            && Hold(_pose, Heading, Slowly(_pose, _steers, needed, [.. _lifts.Select(lift => lift - SinkRate)]), _steers, out var there) == RoverBlock.None) Stand(there);
        Rock = rock;
    }

    // Told of pebbles or a dune where it is parked, it is put on them, or at least on the dune. A larger stone in it is another matter: that one it may only leave.
    private void StandOnThem()
    {
        foreach (var onlySand in (ReadOnlySpan<bool>)[false, true])
        {
            var under = _leaving.Where(id => _rocks!.Rocks[id] is var rock && (rock.Sand || (!onlySand && rock.Name is null && rock.Height <= LargestGap))).ToArray();
            if (under.Length == 0) continue;
            _leaving.ExceptWith(under);
            var (needed, rocks) = Rest(_pose, _steers);
            if (!TooHigh(needed, rocks) && Hold(_pose, Heading, needed, _steers, out var there) == RoverBlock.None)
            {
                Stand(there);
                return;
            }

            Rock = null;
            _leaving.UnionWith(under);
        }
    }

    // A rock that is really in the rover as it stands, not one that carries it.
    private SolidRocks.Hit? Intruder(IReadOnlySet<int> known)
    {
        var shape = _shape ?? Suspension!.Solve(_lifts, _steers);
        for (var i = 0; i < _lifts.Length; i++)
            if (Suspension!.Rest(shape, i, _pose, _rocks!, known) is (> SolidRocks.Touch, { } rock)) return rock;
        return Suspension!.Struck(shape, _pose, _rocks!, known);
    }
}

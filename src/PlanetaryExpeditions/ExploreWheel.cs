using System.Numerics;

namespace PlanetaryExpeditions;

internal enum ExploreAction { Walk, Orbit, Scope, Phobos, Deimos, Sweep, Drone }

/// <summary>Centered Observatory-style selection, with a neutral center and disabled actions omitted.</summary>
internal sealed class ExploreWheel
{
    private const float DeadZone = 35;
    public IReadOnlyList<ExploreAction> Actions { get; private set; } = [];
    public int Selected { get; private set; } = -1;
    public bool Open { get; private set; }
    private bool _held;

    public void PressTab(IReadOnlyList<ExploreAction> actions)
    {
        if (Open) { Cancel(); return; }
        Actions = actions;
        Selected = -1;
        _held = true;
        Open = actions.Count > 0;
    }

    public void Point(Vector2 offset)
    {
        if (!Open) return;
        if (offset.LengthSquared() < DeadZone * DeadZone) { Selected = -1; return; }
        var turn = MathF.Atan2(offset.X, -offset.Y) / MathF.Tau;
        var index = (int)MathF.Round(turn * Actions.Count);
        Selected = (index + Actions.Count) % Actions.Count;
    }

    public ExploreAction? ReleaseTab()
    {
        if (!_held) return null;
        _held = false;
        return Pick(); // A release in the neutral center leaves the wheel latched.
    }

    public ExploreAction? Pick()
    {
        if (!Open || Selected < 0) return null;
        var choice = Actions[Selected];
        Cancel();
        return choice;
    }

    public void Cancel() => (Open, _held, Selected) = (false, false, -1);

    public static Vector2 Spoke(int index, int count)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * index / count);
        return new(sin, -cos);
    }
}

internal readonly record struct ExploreView(Vector3 Eye, Vector3 Target);

/// <summary>Stateless time-based camera, independent of frame rate and scene mutation.</summary>
internal static class RoverCinema
{
    public static ExploreView? View(ExploreAction action, float seconds, Vector3 rover,
        Func<float, float, float?> ground)
    {
        var phase = MathF.Tau * seconds / (action == ExploreAction.Orbit ? 30 : 20);
        var (sin, cos) = MathF.SinCos(phase);
        var offset = action == ExploreAction.Orbit
            ? new Vector3(7 * sin, 2.8f + .6f * sin, -7 * cos)
            : new Vector3(8 * sin, 1.7f + .5f * cos, -5f - cos);
        var eye = rover + offset;
        var target = rover + Vector3.UnitY;
        // Missing height refuses the shot; three samples keep the lower sweep out of sampled ridges.
        for (var i = 1; i <= 4; i++)
        {
            var t = i / 4f;
            var probe = Vector3.Lerp(target, eye, t);
            if (ground(probe.X, -probe.Z) is not { } height) return null;
            eye.Y = MathF.Max(eye.Y, eye.Y + (height + .65f - probe.Y) / t);
        }
        return new(eye, target);
    }
}

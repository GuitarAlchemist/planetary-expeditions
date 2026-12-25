using System.Numerics;

namespace PlanetaryExpeditions;

internal enum ExploreAction { Walk, Orbit, Scope, Phobos, Deimos, Sweep, Drone, Jezero, Rover }
internal enum ExploreScrollAction { Ignore, ZoomScope, ExitScope, EnterScope, OpenWheel, StepWheel }

/// <summary>One scroll gesture has one owner. An active telescope always owns its optical zoom.</summary>
internal static class ExploreInput
{
    public static ExploreScrollAction Scroll(double vertical, bool focused, bool telescopeActive,
        bool canExplore, bool wheelOpen, bool onMoon, bool telescopeAvailable, bool telescopeAtMinimum=false)
    {
        if (!focused || !double.IsFinite(vertical) || vertical == 0) return ExploreScrollAction.Ignore;
        if (telescopeActive) return vertical < 0 && telescopeAtMinimum ? ExploreScrollAction.ExitScope : ExploreScrollAction.ZoomScope;
        if (!canExplore) return ExploreScrollAction.Ignore;
        if (wheelOpen) return ExploreScrollAction.StepWheel;
        return vertical > 0 && !onMoon && telescopeAvailable
            ? ExploreScrollAction.EnterScope : ExploreScrollAction.OpenWheel;
    }
}

/// <summary>Shared visual and input geometry, derived from Observatory's separated annular sectors.
/// Coordinates are framebuffer pixels; cursor offsets are converted from the logical window size.</summary>
internal readonly record struct ExploreRing(float Outer, float Inner)
{
    public const float AngularGap = .025f; // Observatory uses 0.025 radians on either side of every sector
    public const int ArcSegments = 12;
    public float LabelRadius => (Outer + Inner) * .5f;
    public static ExploreRing For(float width, float height)
    {
        float outer = MathF.Max(0, MathF.Min(width,height) * (width < height ? .44f : .36f));
        return new(outer, outer * .44f);
    }

    public static Vector2 PointerOffset(Vector2 cursor, Vector2 window, Vector2 framebuffer)
    {
        if (window.X <= 0 || window.Y <= 0) return Vector2.Zero;
        return (cursor / window - new Vector2(.5f)) * framebuffer;
    }

    public static Vector2 At(float radians, float distance)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return new(sin * distance, -cos * distance);
    }

    public static (float Start, float End) Sector(int index, int count)
    {
        float angle = MathF.Tau * index / count;
        float half = MathF.PI / count;
        return (angle - half + AngularGap, angle + half - AngularGap);
    }
}

/// <summary>The wheel presents proper names, while retaining distinct typed controls.</summary>
internal static class ExploreLabels
{
    public static string Name(ExploreAction action) => action switch
    {
        ExploreAction.Drone => "Ingenuity",
        ExploreAction.Rover => "Perseverance",
        ExploreAction.Phobos => "Phobos",
        ExploreAction.Deimos => "Deimos",
        _ => action.ToString().ToUpperInvariant()
    };
    public static List<ExploreAction> JezeroChoices(bool cinema,bool destinations,bool helicopter,bool rover)
    {
        var actions=new List<ExploreAction>{ExploreAction.Walk};
        if(cinema) actions.Add(ExploreAction.Orbit);
        if(destinations) actions.AddRange([ExploreAction.Phobos,ExploreAction.Deimos]);
        if(cinema) actions.Add(ExploreAction.Sweep);
        if(helicopter) actions.Add(ExploreAction.Drone);
        if(rover) actions.Add(ExploreAction.Rover);
        return actions;
    }
}

/// <summary>Centered radial selection. Tab held/released or a latched wheel picked by clicking;
/// no action can be armed by dropping focus or releasing Tab from a latched scroll menu.</summary>
internal sealed class ExploreWheel
{
    public IReadOnlyList<ExploreAction> Actions { get; private set; } = [];
    public int Selected { get; private set; } = -1;
    public bool Open { get; private set; }
    private bool _held;

    public void PressTab(IReadOnlyList<ExploreAction> actions)
    {
        if (Open) { Cancel(); return; }
        Start(actions, held: true);
    }

    public void Latch(IReadOnlyList<ExploreAction> actions) => Start(actions, held: false);

    private void Start(IReadOnlyList<ExploreAction> actions, bool held)
    {
        Actions = actions;
        Selected = -1;
        _held = held;
        Open = actions.Count > 0;
    }

    public void Point(Vector2 offset, float deadZone = 35)
    {
        if (!Open) return;
        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y)
            || offset.LengthSquared() < deadZone * deadZone || offset.LengthSquared() == 0)
        {
            Selected = -1;
            return;
        }
        var turn = MathF.Atan2(offset.X, -offset.Y) / MathF.Tau;
        var index = (int)MathF.Round(turn * Actions.Count);
        Selected = (index + Actions.Count) % Actions.Count;
    }

    public void Step(int direction)
    {
        if (!Open || direction == 0) return;
        Selected = Selected < 0 ? (direction > 0 ? 0 : Actions.Count - 1)
            : (Selected + Math.Sign(direction) + Actions.Count) % Actions.Count;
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
    public void FocusChanged(bool focused) { if (!focused) Cancel(); }

    public static Vector2 Spoke(int index, int count) => ExploreRing.At(MathF.Tau * index / count, 1);
}
internal readonly record struct ExploreView(Vector3 Eye, Vector3 Target);

/// <summary>Stateless time-based camera, independent of frame rate and scene mutation.</summary>
internal static class RoverCinema
{
    public static ExploreView? View(ExploreAction action, float seconds, Vector3 rover,
        Func<float, float, float?> ground,float bearingRadians=0)
    {
        var phase = MathF.Tau * seconds / (action == ExploreAction.Orbit ? 30 : 20);
        var (sin, cos) = MathF.SinCos(phase);
        var offset = action == ExploreAction.Orbit
            ? new Vector3(7 * sin, 2.8f + .6f * sin, -7 * cos)
            : new Vector3(8 * sin, 1.7f + .5f * cos, -5f - cos);
        if(bearingRadians!=0)
        {
            var (s,c)=MathF.SinCos(bearingRadians);
            offset=new(offset.X*c-offset.Z*s,offset.Y,offset.X*s+offset.Z*c);
        }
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

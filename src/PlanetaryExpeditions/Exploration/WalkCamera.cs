using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The live camera. It starts at the stage's view and walks on the stage's ground, if it has any. Scene reloads and
/// window sizes never touch it.
/// </summary>
internal sealed class WalkCamera
{
    /// <summary>Metres from the ground to the eye, unless the stage says otherwise.</summary>
    public const float EyeHeight = 2;

    private const float FastFactor = 4;
    private const float LongestStep = 0.1f; // seconds: a stalled frame must not become a leap across missing ground
    private const float SettleTime = 0.12f; // seconds
    private const float SteepestLook = 85 * MathF.PI / 180;

    /// <summary>How high a hop lifts the eye, in metres. The same everywhere: only the time it takes depends on gravity.</summary>
    public const float HopHeight = 0.1f;

    private const float StandingSlack = 0.5f; // some opening views stand a little lower or higher than the walk does

    /// <summary>The highest rock one steps over, in metres: a little under a knee. The eye does not rise for it.</summary>
    public const float StepOver = .30f;

    /// <summary>Half as wide as a walker, in metres.</summary>
    public const float BodyRadius = .25f;

    private const float LookEvery = .1f; // metres along a step: well under half the body's width

    private const float Skin = .001f; // metres it keeps when it slides past a rock

    private readonly Stage _stage;
    private (float From, double Seconds)? _hop;
    private Vector3? _past; // what is left of a step beside the rock that refused it

    public WalkCamera(Stage stage)
    {
        _stage = stage;
        Ground = stage.Ground;
        Reset();
    }

    public Vector3 Eye { get; private set; }

    public Vector3 Target { get; private set; }

    public Vector3 Direction => Vector3.Normalize(Target - Eye);

    /// <summary>The ground to walk on. It can grow while the app runs; that moves nothing by itself.</summary>
    public Func<float, float, float?>? Ground { get; set; }

    /// <summary>The rocks of the mesh on screen, to stop at when they are higher than a step. Null: nobody has looked for any.</summary>
    public SolidRocks? Rocks { get; set; }

    /// <summary>The rock that stopped or bent the last step.</summary>
    public SolidRocks.Rock? Stopped { get; private set; }

    /// <summary>What stands in the way, to read on screen. Empty if nothing.</summary>
    public string Reason(bool french = false) => Stopped is { } rock ? rock.Label(french) : "";

    /// <summary>False on a stage without walkable ground, whose view is fixed.</summary>
    public bool CanWalk => Ground is not null;

    /// <summary>False during a hop.</summary>
    public bool Grounded => _hop is null;

    /// <summary>Returns to the stage's own view, exactly.</summary>
    public void Reset() => (Eye, Target, _hop) = (_stage.Eye, _stage.Target, null);

    /// <summary>Uses the virtual flight rig or restores the walking view after landing.</summary>
    public void SetView(Vector3 eye,Vector3 target) => (Eye,Target,_hop,Stopped)=(eye,target,null,null);

    /// <summary>Turns right and up by some radians. It stops short of straight up and down, where right is undefined.</summary>
    public void Look(float right, float up)
    {
        if (!CanWalk)
        {
            return;
        }

        var direction = Direction;
        var heading = MathF.Atan2(direction.X, -direction.Z) + right;
        var pitch = Math.Clamp(MathF.Asin(Math.Clamp(direction.Y, -1, 1)) + up, -SteepestLook, SteepestLook);
        var (sin, cos) = MathF.SinCos(heading);
        Target = Eye + Geometry.World(sin * MathF.Cos(pitch), cos * MathF.Cos(pitch), MathF.Sin(pitch));
    }

    /// <summary>
    /// Walks over the ground where the camera faces. Forward and right are -1, 0 or 1; a diagonal is no faster. Where
    /// the ground ends or has no data, the camera slides along the gap or stays where it is.
    /// </summary>
    public void Walk(int forward, int right, float seconds, bool fast = false)
    {
        Stopped = null;
        if (!CanWalk || !Grounded || (forward == 0 && right == 0))
        {
            return;
        }

        var direction = Direction;
        var ahead = Vector3.Normalize(direction with { Y = 0 });
        var sideways = new Vector3(-ahead.Z, 0, ahead.X);
        if (_stage.Contact is { } contact)
        {
            var from = new Vector2(Eye.X, -Eye.Z);
            var way = Vector3.Normalize((ahead * forward) + (sideways * right)) * (contact.Speed(from) * (fast ? FastFactor : 1) * Math.Min(seconds, LongestStep));
            foreach (var part in Ways(way))
            {
                var to = new Vector2(from.X + part.X, from.Y - part.Z);
                if (to != from && Clear(to.X, -to.Y) && contact.TryMove(from, to))
                {
                    Eye = Eye with { X = to.X, Z = -to.Y };
                    Target = Eye + direction;
                    return;
                }
            }

            return;
        }

        var step = Vector3.Normalize((ahead * forward) + (sideways * right)) * (_stage.WalkSpeed * (fast ? FastFactor : 1) * Math.Min(seconds, LongestStep));
        foreach (var part in Ways(step))
        {
            if (!TryStand(Eye.X + part.X, Eye.Z + part.Z)) continue;
            Target = Eye + direction;
            return;
        }
    }

    /// <summary>
    /// On ground with its own contact, brings the eye to its height there. It eases, so that single millimetres underfoot
    /// do not shake the view. Elsewhere it does nothing: Walk has already set the height.
    /// </summary>
    public void Settle(float seconds)
    {
        if (!Grounded || _stage.Contact?.EyeAt(new(Eye.X, -Eye.Z)) is not { } height)
        {
            return;
        }

        var rise = new Vector3(0, (height - Eye.Y) * (1 - MathF.Exp(-seconds / SettleTime)), 0);
        (Eye, Target) = (Eye + rise, Target + rise);
    }

    /// <summary>
    /// Hops straight up. Refused without gravity, during a hop, or when the eye is not about standing height over
    /// ground that has data. There is no walking in the air, so the hop always ends on the ground it left.
    /// </summary>
    public bool Hop()
    {
        if (_stage.Gravity <= 0 || !Grounded || Underfoot(Eye.X, Eye.Z) is not { } ground || !(MathF.Abs(Eye.Y - ground - _stage.EyeHeight) <= StandingSlack))
        {
            return false;
        }

        _hop = (Eye.Y, 0);
        return true;
    }

    /// <summary>Moves a hop on by some seconds: constant gravity, no air. The path does not depend on the frame rate.</summary>
    public void Fall(float seconds)
    {
        if (_hop is not { } hop)
        {
            return;
        }

        var time = hop.Seconds + seconds;
        var height = (Math.Sqrt(2.0 * _stage.Gravity * HopHeight) * time) - (0.5 * _stage.Gravity * time * time);
        _hop = height > 0 ? hop with { Seconds = time } : null;
        var rise = new Vector3(0, hop.From + (float)Math.Max(0, height) - Eye.Y, 0);
        (Eye, Target) = (Eye + rise, Target + rise);
        if (_hop is null)
        {
            Eye = Eye with { Y = hop.From };
        }
    }

    // The step, then what may be left of it: past the rock that is in the way, or along the end of the ground.
    private IEnumerable<Vector3> Ways(Vector3 step)
    {
        _past = null;
        yield return step;
        if (_past is { } past) yield return past;
        yield return step with { Z = 0 };
        yield return step with { X = 0 };
    }

    // Every place on the way too: a fast step is longer than a rock is wide.
    private bool Clear(float x, float z)
    {
        if (Rocks is null) return true;
        Vector2 from = new(Eye.X, Eye.Z), to = new(x, z);
        HashSet<int>? inside = null;
        var looks = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / LookEvery));
        for (var look = 1; look <= looks; look++)
        {
            var place = Vector2.Lerp(from, to, (float)look / looks);
            while (Touches(place, inside) is { } near)
            {
                // Rocks it stands in already, after a flight or a reset, let it out.
                if (inside is null)
                {
                    inside = [];
                    while (Touches(from, inside) is { } own) inside.Add(own.Rock.Id);
                    if (inside.Contains(near.Rock.Id)) continue;
                }

                if (Stopped is null && near.Distance > 0)
                {
                    // Pushed back out of the rock. What then is left of the step leads past it; straight at it, nothing.
                    var past = place + ((place - near.Place) / near.Distance * (BodyRadius + Skin - near.Distance)) - from;
                    if (past.Length() > 2 * Skin) _past = new(past.X, 0, past.Y);
                }

                Stopped ??= near.Rock;
                return false;
            }
        }

        return true;
    }

    private SolidRocks.Near? Touches(Vector2 place, IReadOnlySet<int>? inside) =>
        Underfoot(place.X, place.Y) is { } ground ? Rocks!.Nearest(new(place.X, ground, place.Y), BodyRadius, StepOver, inside) : null;

    // The ground, or the dune on it. Neither gives way.
    private float? Underfoot(float x, float z) => Ground?.Invoke(x, -z) is not { } ground ? null : Rocks?.Top(x, z, sand: true) is { } sand ? MathF.Max(ground, sand) : ground;

    private bool TryStand(float x, float z)
    {
        if (Underfoot(x, z) is not { } ground || !Clear(x, z))
        {
            return false;
        }

        Eye = new Vector3(x, ground + _stage.EyeHeight, z);
        return true;
    }
}

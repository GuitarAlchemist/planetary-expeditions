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

    private readonly Stage _stage;
    private (float From, double Seconds)? _hop;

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

    /// <summary>False on a stage without walkable ground, whose view is fixed.</summary>
    public bool CanWalk => Ground is not null;

    /// <summary>False during a hop.</summary>
    public bool Grounded => _hop is null;

    /// <summary>Returns to the stage's own view, exactly.</summary>
    public void Reset() => (Eye, Target, _hop) = (_stage.Eye, _stage.Target, null);

    /// <summary>Uses the virtual flight rig or restores the walking view after landing.</summary>
    public void SetView(Vector3 eye,Vector3 target) => (Eye,Target,_hop)=(eye,target,null);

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
            foreach (var to in (ReadOnlySpan<Vector2>)[new(from.X + way.X, from.Y - way.Z), new(from.X + way.X, from.Y), new(from.X, from.Y - way.Z)])
            {
                if (to != from && contact.TryMove(from, to))
                {
                    Eye = Eye with { X = to.X, Z = -to.Y };
                    Target = Eye + direction;
                    return;
                }
            }

            return;
        }

        var step = Vector3.Normalize((ahead * forward) + (sideways * right)) * (_stage.WalkSpeed * (fast ? FastFactor : 1) * Math.Min(seconds, LongestStep));
        if (TryStand(Eye.X + step.X, Eye.Z + step.Z) || TryStand(Eye.X + step.X, Eye.Z) || TryStand(Eye.X, Eye.Z + step.Z))
        {
            Target = Eye + direction;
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
        if (_stage.Gravity <= 0 || !Grounded || Ground?.Invoke(Eye.X, -Eye.Z) is not { } ground || !(MathF.Abs(Eye.Y - ground - _stage.EyeHeight) <= StandingSlack))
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

    private bool TryStand(float x, float z)
    {
        if (Ground!(x, -z) is not { } ground)
        {
            return false;
        }

        Eye = new Vector3(x, ground + _stage.EyeHeight, z);
        return true;
    }
}

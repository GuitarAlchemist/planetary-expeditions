using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The live camera. It starts at the stage's view and walks on the stage's ground, if it has any. Scene reloads and
/// window sizes never touch it.
/// </summary>
internal sealed class WalkCamera
{
    /// <summary>Metres from the ground to the eye.</summary>
    public const float EyeHeight = 2;

    private const float Speed = 3; // metres per second
    private const float FastFactor = 4;
    private const float LongestStep = 0.1f; // seconds: a stalled frame must not become a leap across missing ground
    private const float SteepestLook = 85 * MathF.PI / 180;

    private readonly Stage _stage;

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

    /// <summary>Returns to the stage's own view, exactly.</summary>
    public void Reset() => (Eye, Target) = (_stage.Eye, _stage.Target);

    /// <summary>Uses the virtual flight rig or restores the walking view after landing.</summary>
    public void SetView(Vector3 eye,Vector3 target) => (Eye,Target)=(eye,target);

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
        if (!CanWalk || (forward == 0 && right == 0))
        {
            return;
        }

        var direction = Direction;
        var ahead = Vector3.Normalize(direction with { Y = 0 });
        var sideways = new Vector3(-ahead.Z, 0, ahead.X);
        var step = Vector3.Normalize((ahead * forward) + (sideways * right)) * (Speed * (fast ? FastFactor : 1) * Math.Min(seconds, LongestStep));
        if (TryStand(Eye.X + step.X, Eye.Z + step.Z) || TryStand(Eye.X + step.X, Eye.Z) || TryStand(Eye.X, Eye.Z + step.Z))
        {
            Target = Eye + direction;
        }
    }

    private bool TryStand(float x, float z)
    {
        if (Ground!(x, -z) is not { } ground)
        {
            return false;
        }

        Eye = new Vector3(x, ground + EyeHeight, z);
        return true;
    }
}

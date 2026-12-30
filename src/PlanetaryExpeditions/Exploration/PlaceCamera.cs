using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// A camera in the air over a camera-only place. It turns freely and moves in straight lines. It never follows the relief,
/// never touches it and never leaves the measured square: a move that would is refused, or slides along what stops it.
/// </summary>
internal sealed class PlaceCamera
{
    public const float Clearance = 5; // metres above the relief around the camera
    public const float Ceiling = 150; // metres above the anchor
    public const float EdgeMeters = 10; // nobody looks from closer to the end of the square than this
    public const float Speed = 10; // metres per second
    private const float FastFactor = 4;
    private const float LongestStep = 0.1f; // seconds: a stalled frame must not become a leap
    private const float Look = 0.5f; // metres between two looks at the relief on the way
    private const float SteepestLook = 85 * MathF.PI / 180;
    private readonly CameraPlace _place;
    private readonly Stage _stage;
    private readonly Func<Vector3, bool>? _alsoClear;

    /// <param name="alsoClear">Whether the eye is clear of what stands on the relief, when something does.</param>
    public PlaceCamera(CameraPlace place, Func<Vector3, bool>? alsoClear = null)
    {
        (_place, _stage, _alsoClear) = (place, place.Stage(), alsoClear);
        if (_stage.Ground is not null || _stage.Contact is not null) throw new InvalidOperationException("a camera-only place offers no ground");
        Reset();
        if (!Free(Eye)) throw new InvalidDataException("the opening view is not in the open air of the square");
    }

    public Stage Stage => _stage;

    public Vector3 Eye { get; private set; }

    public Vector3 Direction { get; private set; }

    public float AboveRelief => Eye.Y - _place.ReliefUp(Eye.X, -Eye.Z)!.Value;

    /// <summary>Whether something stopped the last move asked for.</summary>
    public bool Stopped { get; private set; }

    public void Reset() => (Eye, Direction, Stopped) = (_stage.Eye, Vector3.Normalize(_stage.Target - _stage.Eye), false);

    /// <summary>The whole pose at once, for a shot laid beforehand. Where the camera may not be, nothing changes.</summary>
    public bool Put(Vector3 eye, Vector3 direction, bool film)
    {
        if (!(film ? Film(eye) : Free(eye))) return false;
        (Eye, Direction, Stopped) = (eye, Vector3.Normalize(direction), false);
        return true;
    }

    /// <summary>The same limits, but for the height: a visitor stays above the coarse relief, a shot judged picture by picture may pass between the stones.</summary>
    public bool Film(Vector3 eye) => Inside(eye) && CircuitGround.ClearForFilm(Relief, eye) && (_alsoClear?.Invoke(eye) ?? true);

    public float? Relief(float east, float north) => _place.ReliefUp(east, north);

    public void Turn(float right, float up)
    {
        var heading = MathF.Atan2(Direction.X, -Direction.Z) + right;
        var pitch = Math.Clamp(MathF.Asin(Math.Clamp(Direction.Y, -1, 1)) + up, -SteepestLook, SteepestLook);
        var (sin, cos) = MathF.SinCos(heading);
        Direction = Geometry.World(sin * MathF.Cos(pitch), cos * MathF.Cos(pitch), MathF.Sin(pitch));
    }

    /// <summary>Moves level where the camera faces, and straight up. Each is -1, 0 or 1.</summary>
    public void Move(int forward, int right, int up, float seconds, bool fast = false)
    {
        Stopped = false;
        if (forward == 0 && right == 0 && up == 0) return;
        var ahead = Vector3.Normalize(Direction with { Y = 0 });
        var way = Vector3.Normalize((ahead * forward) + (new Vector3(-ahead.Z, 0, ahead.X) * right) + (Vector3.UnitY * up)) * (Speed * (fast ? FastFactor : 1) * Math.Clamp(seconds, 0, LongestStep));
        foreach (var part in (ReadOnlySpan<Vector3>)[way, way with { Y = 0 }, new(way.X, 0, 0), new(0, 0, way.Z), new(0, way.Y, 0)])
        {
            if (part != Vector3.Zero && Clear(Eye, Eye + part))
            {
                Eye += part;
                Stopped = part != way;
                return;
            }
        }

        Stopped = true;
    }

    /// <summary>The same view, for what lies beyond the square: never nearer than 10 m, as far as 220 km.</summary>
    public Matrix4x4 AroundProjection((int Width, int Height) size) => Projection(size, 10, 220_000);

    public Matrix4x4 SquareProjection((int Width, int Height) size) => Projection(size, 0.1f, _stage.ViewDistance);

    /// <summary>Whether the camera may be there: inside the square's margin, under the ceiling, clear of the relief around it.</summary>
    public bool Free(Vector3 eye)
    {
        var (east, north) = (eye.X, -eye.Z);
        if (!Inside(eye)) return false;
        for (var i = 0; i < 9; i++)
        {
            // Under the camera and at eight places a metre off: a boulder's side can rise 4 m in one.
            var (sin, cos) = i == 0 ? (0, 0) : MathF.SinCos(i * MathF.PI / 4);
            if (!(eye.Y - _place.ReliefUp(east + sin, north + cos) >= Clearance)) return false;
        }

        return _alsoClear?.Invoke(eye) ?? true;
    }

    private bool Inside(Vector3 eye) => eye.X >= _place.West + EdgeMeters && eye.X <= _place.East - EdgeMeters && -eye.Z >= _place.South + EdgeMeters && -eye.Z <= _place.North - EdgeMeters && eye.Y <= Ceiling;

    private bool Clear(Vector3 from, Vector3 to)
    {
        var looks = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(from, to) / Look));
        for (var i = 1; i <= looks; i++)
        {
            if (!Free(i == looks ? to : Vector3.Lerp(from, to, i / (float)looks))) return false;
        }

        return true;
    }

    private Matrix4x4 Projection((int Width, int Height) size, float near, float far)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(_stage.FieldOfView, size.Width / (float)size.Height, near, far);
        projection.M22 = -projection.M22; // Vulkan's clip space has y pointing down
        return Matrix4x4.CreateLookTo(Eye, Direction, Vector3.UnitY) * projection;
    }
}

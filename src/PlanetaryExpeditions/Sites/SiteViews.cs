using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>What a visitor may do at a place. Only the Jezero of the ordinary scene is walked and driven on.</summary>
internal enum SiteAccess
{
    /// <summary>A camera in the air, inside the measured ground, never on it.</summary>
    CameraOnly,

    /// <summary>One fixed standpoint: the eye turns, and nothing moves.</summary>
    LookOnly,
}

/// <summary>The eye of a visitor at a place. It never gives a ground to stand, drive or land on.</summary>
internal interface ISiteView
{
    Vector3 Eye { get; }

    Vector3 Direction { get; }

    /// <summary>Metres from the relief straight down.</summary>
    float AboveRelief { get; }

    /// <summary>Whether something stopped the last move asked for.</summary>
    bool Stopped { get; }

    void Reset();

    void Turn(float right, float up);

    /// <summary>Each is -1, 0 or 1. A place that is only looked at ignores it.</summary>
    void Move(int forward, int right, int up, float seconds, bool fast);

    Matrix4x4 Near((int Width, int Height) size);

    Matrix4x4 Around((int Width, int Height) size);

    /// <summary>What a shot of the demo may ask of this place, under the same limits as a visitor.</summary>
    CircuitGround ForShots { get; }

    /// <summary>The whole pose at once. False where a visitor could not be: nothing changes then.</summary>
    /// <param name="film">Under the limits of a film's camera, lower than a visitor's, and only for a shot that was judged with them.</param>
    bool Put(Vector3 eye, Vector3 direction, bool film);
}

internal static class SiteViews
{
    public static Matrix4x4 Projection(Vector3 eye, Vector3 direction, float fieldOfView, (int Width, int Height) size, float near, float far)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView, size.Width / (float)size.Height, near, far);
        projection.M22 = -projection.M22; // Vulkan's clip space has y pointing down
        return Matrix4x4.CreateLookTo(eye, direction, Vector3.UnitY) * projection;
    }
}

/// <summary>The shared camera of the camera-only places, with its own limits: 5 m clear of the relief, 10 m inside the edge, 150 m up.</summary>
internal sealed class PlaceView(PlaceCamera camera) : ISiteView
{
    public Vector3 Eye => camera.Eye;

    public Vector3 Direction => camera.Direction;

    public float AboveRelief => camera.AboveRelief;

    public bool Stopped => camera.Stopped;

    public void Reset() => camera.Reset();

    public void Turn(float right, float up) => camera.Turn(right, up);

    public void Move(int forward, int right, int up, float seconds, bool fast) => camera.Move(forward, right, up, seconds, fast);

    public Matrix4x4 Near((int Width, int Height) size) => camera.SquareProjection(size);

    public Matrix4x4 Around((int Width, int Height) size) => camera.AroundProjection(size);

    public CircuitGround ForShots => new(camera.Relief, camera.Free, null) { Film = camera.Film };

    public bool Put(Vector3 eye, Vector3 direction, bool film) => camera.Put(eye, direction, film);
}

/// <summary>
/// A place prepared for walking whose walk is on hold: the eye stands where the walk would start, and turns. It has no way
/// to take a step, so lifting the hold is a change of code, not of a setting.
/// </summary>
internal sealed class StandingView(PlaceWalk walk) : ISiteView
{
    public Vector3 Eye => walk.Camera.Eye;

    public Vector3 Direction => walk.Camera.Direction;

    public float AboveRelief => walk.Stage.EyeHeight;

    public bool Stopped => false;

    public void Reset() => walk.Restart();

    public void Turn(float right, float up)
    {
        if (right != 0 || up != 0) walk.Camera.Look(right, up); // a look of nothing still rounds, and the picture would creep
    }

    public void Move(int forward, int right, int up, float seconds, bool fast)
    {
    }

    public Matrix4x4 Near((int Width, int Height) size) => SiteViews.Projection(Eye, Direction, walk.Stage.FieldOfView, size, 0.1f, walk.Stage.ViewDistance);

    public Matrix4x4 Around((int Width, int Height) size) => walk.AroundProjection(size);

    // A visitor turns and takes no step; the camera of a film may cross the ground without being a walk: it carries nobody, and the next visit begins where it always did.
    public CircuitGround ForShots => new(Relief, eye => eye == Eye, Eye) { Film = Film };

    private Func<float, float, float?> Relief => walk.Stage.Ground ?? ((_, _) => null);

    private bool Film(Vector3 eye) => CircuitGround.ClearForFilm(Relief, eye);

    public bool Put(Vector3 eye, Vector3 direction, bool film)
    {
        if (!(film ? Film(eye) : eye == Eye)) return false;
        walk.Camera.SetView(eye, eye + Vector3.Normalize(direction));
        return Eye == eye;
    }
}

/// <summary>
/// A camera over one ordinary tile that has no sealed profile of its own. The same idea as <see cref="PlaceCamera"/>, lower:
/// this ground is dressed to be seen from standing height. It never touches the relief and never leaves the tile.
/// </summary>
internal sealed class TileView : ISiteView
{
    public const float Clearance = 1.6f; // metres above the relief around the camera
    public const float EdgeMeters = 10;
    public const float Speed = 3;
    private const float FastFactor = 4;
    private const float LongestStep = 0.1f;
    private const float Look = 0.25f;
    private const float SteepestLook = 85 * MathF.PI / 180;
    private readonly Func<float, float, float?> _relief;
    private readonly Vector3 _eye, _direction;
    private readonly Vector2 _low, _high;
    private readonly float _ceiling, _fieldOfView, _farthest;
    private readonly Func<Vector3, bool>? _over;

    /// <param name="relief">The drawn relief, by east and north.</param>
    /// <param name="low">West and south end of the tile.</param>
    /// <param name="high">East and north end of the tile.</param>
    /// <param name="ceiling">Metres above the anchor.</param>
    /// <param name="over">Where rocks stand: whether an eye is clear of them. Absent: only the relief counts.</param>
    /// <param name="farthest">Metres to the end of what is drawn around the tile. Beyond 25 km nothing nearer than 10 m is drawn there, so that depth keeps enough steps.</param>
    public TileView(Func<float, float, float?> relief, Vector2 low, Vector2 high, Vector3 eye, Vector3 direction, float ceiling, float fieldOfView, Func<Vector3, bool>? over = null, float farthest = 25_000)
    {
        (_over, _farthest) = (over, farthest);
        (_relief, _low, _high, _eye, _direction, _ceiling, _fieldOfView) = (relief, low, high, eye, Vector3.Normalize(direction), ceiling, fieldOfView);
        Reset();
        if (!Free(eye)) throw new InvalidDataException("the opening view is not in the open air of the tile");
    }

    public Vector3 Eye { get; private set; }

    public Vector3 Direction { get; private set; }

    public float AboveRelief => Eye.Y - _relief(Eye.X, -Eye.Z)!.Value;

    public bool Stopped { get; private set; }

    public void Reset() => (Eye, Direction, Stopped) = (_eye, _direction, false);

    public void Turn(float right, float up)
    {
        if (right == 0 && up == 0) return;
        var heading = MathF.Atan2(Direction.X, -Direction.Z) + right;
        var pitch = Math.Clamp(MathF.Asin(Math.Clamp(Direction.Y, -1, 1)) + up, -SteepestLook, SteepestLook);
        var (sin, cos) = MathF.SinCos(heading);
        Direction = Geometry.World(sin * MathF.Cos(pitch), cos * MathF.Cos(pitch), MathF.Sin(pitch));
    }

    public void Move(int forward, int right, int up, float seconds, bool fast)
    {
        Stopped = false;
        if (forward == 0 && right == 0 && up == 0) return;
        var ahead = Vector3.Normalize(Direction with { Y = 0 });
        var way = Vector3.Normalize((ahead * forward) + (new Vector3(-ahead.Z, 0, ahead.X) * right) + (Vector3.UnitY * up)) * (Speed * (fast ? FastFactor : 1) * Math.Clamp(seconds, 0, LongestStep));
        // Straight; then lifted by the slope ahead, so that a level move does not end at the first rise; then along what stops it.
        foreach (var part in (ReadOnlySpan<Vector3>)[way, Lifted(way), way with { Y = 0 }, new(way.X, 0, 0), new(0, 0, way.Z), new(0, way.Y, 0)])
        {
            if (part != Vector3.Zero && Clear(Eye, Eye + part))
            {
                Eye += part;
                Stopped = false;
                return;
            }

            // A rock in the way and not the relief: over it.
            if (_over is not null && part == way && Clear(Eye, Eye + (Vector3.UnitY * way.Length())) && !_over(Eye + way))
            {
                Eye += Vector3.UnitY * way.Length();
                return;
            }
        }

        Stopped = true;
    }

    public Matrix4x4 Near((int Width, int Height) size) => SiteViews.Projection(Eye, Direction, _fieldOfView, size, 0.1f, 1000);

    public Matrix4x4 Around((int Width, int Height) size) => SiteViews.Projection(Eye, Direction, _fieldOfView, size, _farthest > 25_000 ? 10 : 0.1f, _farthest);

    private bool Inside(Vector3 eye) => eye.X >= _low.X + EdgeMeters && eye.X <= _high.X - EdgeMeters && -eye.Z >= _low.Y + EdgeMeters && -eye.Z <= _high.Y - EdgeMeters && eye.Y <= _ceiling;

    private bool Film(Vector3 eye) => Inside(eye) && CircuitGround.ClearForFilm(_relief, eye) && (_over?.Invoke(eye) ?? true);

    public bool Free(Vector3 eye)
    {
        var (east, north) = (eye.X, -eye.Z);
        if (!Inside(eye)) return false;
        for (var i = 0; i < 9; i++)
        {
            var (sin, cos) = i == 0 ? (0, 0) : MathF.SinCos(i * MathF.PI / 4);
            // Right under the eye the full clearance; half a metre off, enough not to look through a slope.
            if (!(eye.Y - _relief(east + (sin / 2), north + (cos / 2)) >= (i == 0 ? Clearance : Clearance / 2))) return false;
        }

        return _over?.Invoke(eye) ?? true;
    }

    public CircuitGround ForShots => new(_relief, Free, null) { Film = Film };

    public bool Put(Vector3 eye, Vector3 direction, bool film)
    {
        if (!(film ? Film(eye) : Free(eye))) return false;
        (Eye, Direction, Stopped) = (eye, Vector3.Normalize(direction), false);
        return true;
    }

    private Vector3 Lifted(Vector3 way) => _relief(Eye.X + way.X, -(Eye.Z + way.Z)) is { } there && there + Clearance + 0.01f - Eye.Y is > 0 and var rise && rise <= 2 * new Vector2(way.X, way.Z).Length()
        ? way with { Y = rise } : Vector3.Zero;

    private bool Clear(Vector3 from, Vector3 to)
    {
        var looks = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(from, to) / Look));
        for (var i = 1; i <= looks; i++) if (!Free(i == looks ? to : Vector3.Lerp(from, to, i / (float)looks))) return false;
        return true;
    }
}

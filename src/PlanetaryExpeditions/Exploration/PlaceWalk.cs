using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// A real place on foot, with nothing added to it: no stone, no grain. The relief is measured. The brightness of the
/// ground comes from an official picture, or is plain. Hue, sky and haze are illustrative. Nobody walks where it is too steep.
/// </summary>
internal sealed class PlaceWalk
{
    public const float WalkSpeed = 1.5f;
    private const float SaySteepFor = 1.5f; // seconds

    private readonly StageMesh _plain;
    private readonly StageMesh _toned;
    private readonly SlopeStop _stop;
    private float _sinceSteep = float.MaxValue;

    public PlaceWalk(MeasuredPlace measured)
    {
        (Measured, Place) = (measured, measured.Place);
        _stop = new SlopeStop(measured.Grid, Place.SteepestDegrees, WalkSpeed, margin: MeasuredPlace.EdgeMeters + 1);
        Stage = measured.Stage(WalkSpeed, _stop);
        if (!_stop.Stands(new(Stage.Eye.X, -Stage.Eye.Z))) throw new InvalidDataException("nobody can stand at the start: too steep, or beside unknown ground");
        Camera = new WalkCamera(Stage);
        (_plain, _toned) = (new StageMesh([.. measured.BuildGround(tone: false)]), new StageMesh([.. measured.BuildGround(tone: true)]));
        (PlainAround, TonedAround) = (measured.BuildAround(tone: false), measured.BuildAround(tone: true));
    }

    public KnownPlace Place { get; }

    public MeasuredPlace Measured { get; }

    public Stage Stage { get; }

    public WalkCamera Camera { get; }

    public Vertex[] PlainAround { get; }

    public Vertex[] TonedAround { get; }

    /// <summary>Whether the ground takes its brightness from the picture.</summary>
    public bool Toned { get; private set; } = true;

    public StageMesh Mesh => Toned ? _toned : _plain;

    public Vertex[] Around => Toned ? TonedAround : PlainAround;

    public double Walked { get; private set; }

    public bool TooSteep => _sinceSteep < SaySteepFor;

    public string Said => string.Create(CultureInfo.InvariantCulture, $"PLACE {Place.Id}: {_plain.Vertices.Length / 3} triangles of measured ground, {PlainAround.Length / 3} around it, no vertical exaggeration, nothing added; no walking above {Place.SteepestDegrees:F0} degrees.");

    public string[] Lines =>
    [
        string.Create(CultureInfo.InvariantCulture, $"{Place.Title}   {Measured.Elevation(Camera.Eye.X, -Camera.Eye.Z, Camera.Eye.Y - Stage.EyeHeight):F0} m, {Walked:F0} m on foot"),
        $"REAL RELIEF: {Place.Relief}",
        Toned ? $"REAL BRIGHTNESS: {Place.Picture}. ILLUSTRATIVE: hue, sky" : "ILLUSTRATIVE: colors, sky",
        .. TooSteep ? [string.Create(CultureInfo.InvariantCulture, $"TOO STEEP: above {Place.SteepestDegrees:F0} degrees")] : Array.Empty<string>(),
    ];

    /// <summary>The same words for the French text of the app.</summary>
    public string[] LinesFr =>
    [
        string.Create(CultureInfo.InvariantCulture, $"{Place.TitleFr}   {Measured.Elevation(Camera.Eye.X, -Camera.Eye.Z, Camera.Eye.Y - Stage.EyeHeight):F0} m, {Walked:F0} m à pied"),
        $"RELIEF RÉEL : {Place.ReliefFr}",
        Toned ? $"LUMINOSITÉ RÉELLE : {Place.PictureFr}. ILLUSTRATIF : teinte, ciel" : "ILLUSTRATIF : couleurs, ciel",
        .. TooSteep ? [string.Create(CultureInfo.InvariantCulture, $"TROP RAIDE : plus de {Place.SteepestDegrees:F0} degrés")] : Array.Empty<string>(),
    ];

    public void ToggleTone() => Toned = !Toned;

    public void Restart()
    {
        Camera.Reset();
        (Walked, _sinceSteep) = (0, float.MaxValue);
    }

    public void Advance(float seconds, Vector2 look, int forward, int right, bool fast)
    {
        var from = Camera.Eye;
        Camera.Look(look.X, look.Y);
        _stop.Refused = false;
        Camera.Walk(forward, right, seconds, fast);
        Camera.Settle(seconds);
        _sinceSteep = _stop.Refused ? 0 : _sinceSteep + seconds;
        Walked += Vector2.Distance(new(from.X, from.Z), new(Camera.Eye.X, Camera.Eye.Z));
    }

    /// <summary>The same view, for what lies beyond the tile: never nearer than 10 m, as far as 220 km.</summary>
    public Matrix4x4 AroundProjection((int Width, int Height) size)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(Stage.FieldOfView, size.Width / (float)size.Height, 10, 220_000);
        projection.M22 = -projection.M22; // Vulkan's clip space has y pointing down
        return Matrix4x4.CreateLookTo(Camera.Eye, Camera.Direction, Vector3.UnitY) * projection;
    }
}

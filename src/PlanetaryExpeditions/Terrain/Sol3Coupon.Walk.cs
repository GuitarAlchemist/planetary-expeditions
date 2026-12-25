using System.Numerics;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>
/// The coupon as a place to walk, at true size. It is under a metre wide, so the eye is low and slow instead of the
/// ground being scaled up. It stands alone: nobody knows its place on the map or its north.
/// </summary>
internal sealed partial class Sol3Coupon
{
    internal const float WalkEye = 0.30f; // metres; stones over 0.20 m would reach the near plane
    private const int FootingReach = 25; // samples of 1 mm either way

    /// <summary>
    /// What the walker stands on: the mean of the grid's heights within 25 mm, made-up heights included. It is a
    /// walking aid and is never drawn. Stones are not obstacles: the eye glides over them. No height, no footing.
    /// </summary>
    internal float? Footing(float x, float y)
    {
        var (column, row) = ((int)MathF.Round((x - _points[0].X) * 1000), (int)MathF.Round((y - _points[0].Y) * 1000));
        if (column < 0 || row < 0 || column >= Columns || row >= Rows || !_inside[(row * Columns) + column])
        {
            return null;
        }

        var (sum, count) = (0f, 0);
        for (var r = Math.Max(0, row - FootingReach); r <= Math.Min(Rows - 1, row + FootingReach); r++)
        {
            for (var c = Math.Max(0, column - FootingReach); c <= Math.Min(Columns - 1, column + FootingReach); c++)
            {
                if (_inside[(r * Columns) + c])
                {
                    (sum, count) = (sum + _points[(r * Columns) + c].Z, count + 1);
                }
            }
        }

        return sum / count;
    }

    /// <summary>The stereo surface to walk on, starting at the rover's side and looking the way the rover looked.</summary>
    public Stage WalkStage(CouponPaint paint)
    {
        _ = Stereo; // the grid's made-up backs are not for walking up to
        var (left, near) = (_points[0].X, _points[0].Y);
        var middle = left + (Columns / 2 * 0.001f);
        var start = Enumerable.Range(0, Rows).Select(row => near + (row * 0.001f)).Cast<float?>().FirstOrDefault(y => Footing(middle, y!.Value) is not null)
            ?? throw new InvalidDataException("the coupon has no ground to start on");
        start += 0.03f; // a little in from the edge, so that a first step back is possible
        var ground = Footing(middle, start) ?? throw new InvalidDataException("the coupon has a hole where the walk starts");
        return new Stage(
            "Planetary Expeditions - Sol 3 ground patch, true size, prototype",
            World(middle, start, ground + WalkEye), World(middle, start + 0.40f, ground), ViewDistance: 10,
            ShadowCenter: World(0.0165f, 0.058f, 0), ShadowRadius: 0.75f,
            BuildMesh: _ =>
            {
                var surface = BuildStereoGround(paint, out var count);
                var mesh = new List<Vertex>(surface);
                AddBase(mesh);
                AddLabel(mesh, "SOL THREE PATCH TRUE SIZE", row: 0);
                AddLabel(mesh, "NO MAP PLACE OR NORTH", row: 1);
                AddLabel(mesh, "DARK GAPS NOT SEEN", row: 2);
                AddLabel(mesh, "COLOR SKY SUN ASSUMED", row: 3);
                AddLabel(mesh, "HEIGHT UNDER YOU SMOOTHED", row: 4);
                Console.WriteLine($"COUPON WALK source={SourceId} status=HOLD paint={paint} seen_triangles={count.Seen} closing_triangles={count.Closed} open_cells={count.OpenCells}");
                return new([.. mesh]);
            },
            Ground: Footing, FieldOfView: float.DegreesToRadians(55), EyeHeight: WalkEye, WalkSpeed: 0.25f);
    }

    // A flat dark plate below everything, so that a gap reads as missing data and not as sky.
    private void AddBase(List<Vertex> mesh)
    {
        var floor = Enumerable.Range(0, _points.Length).Where(i => _inside[i]).Min(i => _points[i].Z) - 0.02f;
        var (left, near) = (_points[0].X, _points[0].Y);
        var (right, far) = (left + ((Columns - 1) * 0.001f), near + ((Rows - 1) * 0.001f));
        Vertex Corner(float x, float y) => new(World(x, y, floor), Vector3.UnitY, new(0.03f, 0.03f, 0.035f));
        AddQuad(mesh, Corner(left, far), Corner(right, far), Corner(right, near), Corner(left, near));
    }
}

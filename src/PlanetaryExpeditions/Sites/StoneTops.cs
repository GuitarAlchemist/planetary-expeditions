using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// How high the stones of a place stand, metre by metre, so that a camera in the air does not fly into a boulder taller than its
/// clearance over the relief. For the eye only: it is nothing to stand on, to drive against or to land on.
/// </summary>
internal sealed class StoneTops
{
    public const float Clearance = 1; // metres over whatever stands within a metre or two of the eye
    private readonly Dictionary<(int East, int North), float> _tops = [];
    private readonly float _clearance;

    public StoneTops(IEnumerable<Vertex> stones, float clearance = Clearance)
    {
        _clearance = clearance;
        foreach (var stone in stones)
        {
            var cell = Cell(stone.Position);
            if (!_tops.TryGetValue(cell, out var top) || stone.Position.Y > top) _tops[cell] = stone.Position.Y;
        }
    }

    public bool Clear(Vector3 eye)
    {
        var (east, north) = Cell(eye);
        for (var i = 0; i < 9; i++)
        {
            if (_tops.TryGetValue((east + (i % 3) - 1, north + (i / 3) - 1), out var top) && !(eye.Y >= top + _clearance)) return false;
        }

        return true;
    }

    private static (int East, int North) Cell(Vector3 at) => ((int)MathF.Floor(at.X), (int)MathF.Floor(-at.Z));
}

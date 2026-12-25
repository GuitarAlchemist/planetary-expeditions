using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// A fixed walk for checks and films: from the terrain into the sector, up to an unknown gap, and back. It turns and
/// walks the ordinary camera, so it meets the same contact as a person at the keys.
/// </summary>
internal sealed class SectorRoute
{
    private const float Node = 0.010f; // metres between two places of the plan
    private const float Margin = 0.30f; // the plan starts this far outside the sector

    private const int Pushes = 5;

    private readonly List<(Vector2 To, string? Reached)> _legs = [];
    private readonly Vector2 _gap;
    private int _leg;
    private int _pushes;

    public SectorRoute(MeasuredSector sector, Vector2 start)
    {
        var (across, down) = ((int)((sector.Size.X + (2 * Margin)) / Node), (int)((sector.Size.Y + (2 * Margin)) / Node));
        var low = sector.ToLocal(sector.Middle) - (new Vector2(across - 1, down - 1) * Node / 2);
        Vector2 Place(int node) => sector.ToScene(low + (new Vector2(node % across, node / across) * Node));
        // The middle of the side nearest the start, so that the straight way there does not cross the sector.
        var entry = new[] { across / 2, across * (down / 2), (across * (down / 2)) + across - 1, (across * (down - 1)) + (across / 2) }.MinBy(n => Vector2.Distance(Place(n), start));
        var from = Enumerable.Repeat(-1, across * down).ToArray();
        var queue = new Queue<int>([entry]);
        from[entry] = entry;
        while (queue.TryDequeue(out var node))
        {
            foreach (var next in Next(node))
            {
                if (from[next] < 0 && sector.Blocks(Place(node), Place(next)) is null)
                {
                    from[next] = node;
                    queue.Enqueue(next);
                }
            }
        }

        IEnumerable<int> Next(int node)
        {
            if (node % across > 0) yield return node - 1;
            if (node % across < across - 1) yield return node + 1;
            if (node >= across) yield return node - across;
            if (node < across * (down - 1)) yield return node + across;
        }

        // The reachable measured place nearest the middle that has an unknown gap beside it.
        var (stop, beyond) = Enumerable.Range(0, from.Length)
            .Where(n => from[n] >= 0 && sector.At(Place(n)).Kind == ContactKind.Measured)
            .SelectMany(n => Next(n).Where(m => sector.Blocks(Place(n), Place(m)) == ContactBlock.Unknown).Select(m => (n, m)))
            .OrderBy(p => Vector2.DistanceSquared(Place(p.n), sector.Middle)).ThenBy(p => p.n).Append((-1, -1)).First();
        if (stop < 0)
        {
            throw new InvalidDataException("no walk reaches an unknown gap inside the sector");
        }

        var way = new List<int>();
        for (var node = stop; node != entry; node = from[node])
        {
            way.Add(node);
        }

        _legs.Add((Place(entry), "edge"));
        for (var i = way.Count - 1; i >= 0; i--)
        {
            _legs.Add((Place(way[i]), i == way.Count / 2 ? "inside" : i == 0 ? "gap" : null));
        }

        _gap = Place(beyond);
        Gap = _legs.Count;
        _legs.AddRange(way.Append(entry).Select(n => (Place(n), n == entry ? "edge-back" : (string?)null)));
        _legs.Add((start, "return"));
    }

    /// <summary>The leg that starts at the gap.</summary>
    private int Gap { get; }

    public bool Done => _leg == _legs.Count;

    /// <summary>One frame of the walk. Returns the name of a place just reached, if it has one.</summary>
    public string? Step(WalkCamera camera, MeasuredSector sector, float seconds)
    {
        var here = new Vector2(camera.Eye.X, -camera.Eye.Z);
        if (_leg == Gap && _pushes < Pushes)
        {
            // Try to walk into the gap. The contact must refuse, though the feet may slide a little along it.
            _pushes++;
            Face(camera, _gap - here, -0.6f);
            camera.Walk(1, 0, seconds);
            camera.Settle(seconds);
            return _pushes == Pushes ? "refused" : null;
        }

        var (to, name) = _legs[_leg];
        var way = to - here;
        if (way.Length() < 0.0005f)
        {
            _leg++;
            camera.Settle(seconds);
            return name;
        }

        Face(camera, way, float.Lerp(-0.6f, -0.35f, sector.Away(here)));
        camera.Walk(1, 0, MathF.Min(seconds, way.Length() / sector.Speed(here)));
        camera.Settle(seconds);
        if (new Vector2(camera.Eye.X, -camera.Eye.Z) == here)
        {
            throw new InvalidDataException($"the walk is stuck at {here} on leg {_leg} of {_legs.Count}");
        }

        return null;
    }

    private static void Face(WalkCamera camera, Vector2 way, float pitch)
    {
        var direction = camera.Direction;
        var turn = MathF.IEEERemainder(MathF.Atan2(way.X, way.Y) - MathF.Atan2(direction.X, -direction.Z), MathF.Tau);
        camera.Look(turn, pitch - MathF.Asin(Math.Clamp(direction.Y, -1, 1)));
    }
}

using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// With <see cref="MoonRegolith"/>, the square around the start is redrawn four times finer, and walked on as drawn. It
/// carries ground only where the 1 m grid does, and meets that grid exactly at its edge.
/// </summary>
internal sealed partial class MoonGround
{
    /// <summary>Half the side of the finer square, in metres.</summary>
    public const int FineHalf = 32;

    private const int PerMetre = 4;
    private const int FineSide = (2 * FineHalf * PerMetre) + 1;
    private const float FineFade = 8; // metres over which the finer ground gives way to the 1 m grid

    private readonly MoonRegolith? _regolith;
    private readonly float?[] _fine = []; // empty without regolith

    private static bool InFine(float east, float north) => MathF.Abs(east) < FineHalf && MathF.Abs(north) < FineHalf;

    private static float Place(int index) => (index / (float)PerMetre) - FineHalf;

    /// <summary>How much of the finer ground shows: 1 around the start, 0 at the square's edge.</summary>
    private static float FineWeight(float east, float north) =>
        MoonRegolith.Ease((FineHalf - MathF.Max(MathF.Abs(east), MathF.Abs(north))) / FineFade);

    private float?[] BuildFine(MoonRegolith regolith)
    {
        var fine = new float?[FineSide * FineSide];
        for (var j = 0; j < FineSide; j++)
        {
            for (var i = 0; i < FineSide; i++)
            {
                var (east, north) = (Place(i), Place(j));
                if (CellWithGround(east, north) is not (var q, var r, var x, var y) || Cell(q, r) is not { } coarse
                    || Measured(east, north) is not { } measured) continue;
                var up = measured + Bump(east, north) + regolith.Relief(east, north) + regolith.Grain(east, north);
                fine[(j * FineSide) + i] = float.Lerp(Between(coarse, x, y), up, FineWeight(east, north));
            }
        }
        return fine;
    }

    /// <summary>
    /// A 1 m cell of the square that has ground at a place, and where in that cell the place is. A place on an edge belongs
    /// to the cells on both sides, and one of them can be missing.
    /// </summary>
    private (int Q, int R, float X, float Y)? CellWithGround(float east, float north)
    {
        var (low, left) = ((int)MathF.Floor(north), (int)MathF.Floor(east));
        for (var r = low; r >= (north == low ? low - 1 : low); r--)
            for (var q = left; q >= (east == left ? left - 1 : left); q--)
                if (InFine(q + .5f, r + .5f) && Cell(q + Half, r + Half) is not null) return (q + Half, r + Half, east - q, north - r);
        return null;
    }

    private float? FineHeight(float east, float north)
    {
        var (x, y) = ((east + FineHalf) * PerMetre, (north + FineHalf) * PerMetre);
        var (i, j) = (Math.Min((int)x, FineSide - 2), Math.Min((int)y, FineSide - 2));
        return FineCell(i, j) is { } at ? Between(at, x - i, y - j) : null;
    }

    private (float SW, float SE, float NW, float NE)? FineCell(int i, int j)
    {
        var at = (j * FineSide) + i;
        const int before = Half - FineHalf; // 1 m cells
        return Cell(before + (i / PerMetre), before + (j / PerMetre)) is not null && _fine[at] is { } sw && _fine[at + 1] is { } se && _fine[at + FineSide] is { } nw && _fine[at + FineSide + 1] is { } ne
            ? (sw, se, nw, ne) : null;
    }

    private void AddFine(List<Vertex> mesh)
    {
        var corners = new Vertex?[FineSide * FineSide];
        for (var j = 0; j < FineSide - 1; j++)
        {
            for (var i = 0; i < FineSide - 1; i++)
            {
                if (FineCell(i, j) is null) continue;
                Geometry.AddQuad(mesh, At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1));
            }
        }

        Vertex At(int i, int j) => corners[(j * FineSide) + i] ??= FineCorner(i, j);
    }

    /// <summary>A 1 m triangle; where it borders the finer square, cut to that square's corners so that no gap can show.</summary>
    private void AddBeside(List<Vertex> mesh, Vertex a, Vertex b, Vertex c)
    {
        for (var turn = 0; turn < 3; turn++, (a, b, c) = (b, c, a))
        {
            if (!Along(a.Position.X, b.Position.X, a.Position.Z, b.Position.Z) && !Along(a.Position.Z, b.Position.Z, a.Position.X, b.Position.X)) continue;
            var from = a;
            for (var step = 1; step <= PerMetre; step++)
            {
                var p = Vector3.Lerp(a.Position, b.Position, step / (float)PerMetre);
                var (i, j) = ((int)MathF.Round((p.X + FineHalf) * PerMetre), (int)MathF.Round((FineHalf - p.Z) * PerMetre));
                var to = step < PerMetre && _fine[(j * FineSide) + i] is { } ? FineCorner(i, j) : step < PerMetre ? from : b;
                if (to != from) mesh.AddRange([from, to, c]);
                from = to;
            }
            return;
        }
        mesh.AddRange([a, b, c]);

        static bool Along(float a, float b, float across, float beside) =>
            a == b && MathF.Abs(a) == FineHalf && MathF.Abs(across) <= FineHalf && MathF.Abs(beside) <= FineHalf;
    }

    private Vertex FineCorner(int i, int j)
    {
        var (east, north) = (Place(i), Place(j));
        var up = _fine[(j * FineSide) + i]!.Value;
        var (q, r, x, y) = CellWithGround(east, north)!.Value;
        Vertex sw = Corner(q, r), ne = Corner(q + 1, r + 1), side = x >= y ? Corner(q + 1, r) : Corner(q, r + 1);
        var (straight, both) = (MathF.Abs(x - y), MathF.Min(x, y));
        Vector3 Coarse(Func<Vertex, Vector3> part) => (part(sw) * (1 - straight - both)) + (part(side) * straight) + (part(ne) * both);
        float Slope(int di, int dj)
        {
            float? Up(int a, int b) => a < 0 || b < 0 || a >= FineSide || b >= FineSide ? null : _fine[(b * FineSide) + a];
            var (before, after) = (Up(i - di, j - dj), Up(i + di, j + dj));
            return ((after ?? up) - (before ?? up)) * PerMetre / (after is null || before is null ? 1 : 2);
        }
        var weight = FineWeight(east, north);
        var correction = _fineCorrection?[(j * FineSide) + i] ?? default;
        var normal = Vector3.Normalize(Geometry.World(-Slope(1, 0) - correction.X, -Slope(0, 1) - correction.Y, 1));
        return new(Geometry.World(east, north, up), Vector3.Normalize(Vector3.Lerp(Coarse(v => v.Normal), normal, weight)),
            Vector3.Lerp(Coarse(v => v.Color), GroundColor(east,north,normal), weight));
    }
}

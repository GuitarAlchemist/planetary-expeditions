using System.Collections.Immutable;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Consecutive vertices of a triangle list.</summary>
internal readonly record struct VertexRange(int First, int Count);

/// <summary>A stone that can be drawn finer: where its ordinary triangles are, and those of each finer level.</summary>
internal sealed record LodStone(Vector3 Place, float Width, VertexRange Coarse, ImmutableArray<VertexRange> Finer, bool CloseProxy = false);

/// <param name="Stones">In the order of their ordinary triangles.</param>
/// <param name="CoarseCount">Vertices of the ordinary mesh. The finer levels lie behind it.</param>
/// <param name="FixedLevel">Holds every stone at one level, for comparisons. 0 lets the view decide.</param>
internal sealed record LodRanges(ImmutableArray<LodStone> Stones, int CoarseCount, int FixedLevel = 0);

/// <summary>
/// What a stage draws: vertices, and where the finer levels lie among them. They are one value that never changes, so
/// one mesh cannot be drawn with the ranges of another. Which levels are on belongs to the uploaded copy, not to this.
/// </summary>
internal sealed class StageMesh
{
    /// <summary>Throws if a range is not made of whole triangles or reaches outside its part of the mesh.</summary>
    public StageMesh(ImmutableArray<Vertex> vertices, LodRanges? lod = null, int? painted = null)
    {
        if (painted is { } count)
        {
            Whole(new(0, count), 0, vertices.Length, "the painted part");
            if (lod is not null)
            {
                throw new ArgumentException("a partly painted mesh has no finer levels");
            }
        }

        if (lod is not null)
        {
            Check(lod, vertices.Length);
        }

        (Vertices, Lod, Painted) = (vertices, lod, painted);
    }

    public ImmutableArray<Vertex> Vertices { get; }

    public LodRanges? Lod { get; }

    /// <summary>
    /// How many of the first vertices the soil material may cover with its made-up gravel and dust. The rest is
    /// protected (measured, inferred, UNKNOWN or diagnostic) and keeps its own colours. Null: all of them.
    /// </summary>
    public int? Painted { get; }

    /// <summary>The stones among the ordinary triangles, for robots to stop at. Null: nobody has looked for any.</summary>
    public SolidRocks? Rocks { get; init; }

    /// <summary>A mesh without finer levels.</summary>
    public static implicit operator StageMesh(Vertex[] vertices) => new([.. vertices]);

    /// <summary>Puts finer levels, numbered from 0 as in <paramref name="finer"/>, behind the ordinary mesh.</summary>
    public static StageMesh WithFiner(List<Vertex> ordinary, List<Vertex> finer, IEnumerable<LodStone> stones, int fixedLevel = 0, SolidRocks? rocks = null)
    {
        var end = ordinary.Count;
        return new([.. ordinary, .. finer], new(
            [.. stones.Select(s => s with { Finer = [.. s.Finer.Select(r => r with { First = r.First + end })] })], end, fixedLevel)) { Rocks = rocks };
    }

    private static void Check(LodRanges lod, int length)
    {
        Whole(new(0, length), 0, length, "the mesh");
        Whole(new(0, lod.CoarseCount), 0, length, "the ordinary mesh");
        var (next, levels) = (0, lod.Stones.IsEmpty ? 0 : lod.Stones[0].Finer.Length);
        foreach (var stone in lod.Stones)
        {
            // In order and apart, or a stone's triangles would be left out or drawn twice.
            Whole(stone.Coarse, next, lod.CoarseCount, "a stone's ordinary range");
            next = stone.Coarse.First + stone.Coarse.Count;
            if (stone.Finer.Length != levels)
            {
                throw new ArgumentException($"one stone has {stone.Finer.Length} finer levels, another {levels}");
            }

            foreach (var range in stone.Finer)
            {
                Whole(range, lod.CoarseCount, length, "a stone's finer range");
            }
        }

        if (lod.FixedLevel < 0 || (lod.FixedLevel > levels && !lod.Stones.IsEmpty))
        {
            throw new ArgumentException($"there is no level {lod.FixedLevel} to hold");
        }
    }

    // Subtracts instead of adding, so that a huge count cannot wrap around and pass.
    private static void Whole(VertexRange range, int from, int to, string what)
    {
        if (range.First % 3 != 0 || range.Count % 3 != 0)
        {
            throw new ArgumentException($"{what} ({range.First}, {range.Count}) is not made of whole triangles");
        }

        if (range.Count <= 0 || range.First < from || range.First > to || range.Count > to - range.First)
        {
            throw new ArgumentException($"{what} ({range.First}, {range.Count}) does not lie within {from} to {to}");
        }
    }
}

using System.Collections.Immutable;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE (MARS-FRACTAL-LOD-01): breaks the straight edges of the few blocks near the eye. Each block has three finer
/// meshes, made once with fixed seeds and uploaded behind the ordinary mesh; a frame only picks which vertices to draw.
/// Level 1 breaks off the corners, levels 2 and 3 dent the edges with one and two octaves of FractalSlabOutline. Each
/// keeps every corner of the finer level before it, and all lie inside the ordinary stone.
/// An instance is the state of one uploaded mesh: its current levels, and through them what a small move changes.
/// </summary>
internal sealed class PebbleLod
{
    /// <summary>One pebble's corners, with the height of its shoulder and top at each, as fractions of the stone's.</summary>
    internal sealed record Detail(Vector2[] Outline, float[] Shoulder, float[] Top, bool Dented)
    {
        /// <summary>A dented top is flat only from here to the crown, as the ordinary stone's is. Folds up to the crown would look like an umbrella.</summary>
        public const float Flat = 0.25f;
    }

    public const int Levels = 3;
    public const int TriangleBudget = 3000; // on top of the ordinary mesh
    public const int MostStones = 40;       // each one costs up to two more draws in both passes
    public const int MostDraws = (2 * MostStones) + 1; // unless a fixed level holds every stone
    private const float Farthest = 12f;     // metres; also keeps the telescope from refining stones far away
    private const float Slack = 0.85f;      // a level is left at this share of the size that brings it in
    private const float Amplitude = 0.10f;  // shallower than the slabs' notches: on a pebble those read as missing pieces
    private const float ShortestEdge = 0.13f; // of the width: a broken corner is not dented as well
    private const float DeepestDip = 0.035f; // of the stone's height, at level 2. Deeper, and the corners stand up as spikes
    private static readonly float[] Enter = [14f, 28f, 60f]; // pixels across. The outline then moves by about a pixel at each switch

    private static readonly string? Mode = Environment.GetEnvironmentVariable("PLANETARY_PEBBLE_LOD");

    /// <summary>"1" picks the levels at run time; "fixed1" to "fixed3" hold every block at one level, for comparisons.</summary>
    public static readonly bool Enabled = PebbleLayout.Enabled && PebbleLayout.Stocky && PebbleShapes.Chosen == PebbleShapes.Look.Families
        && Mode is "1" or "fixed1" or "fixed2" or "fixed3";

    private readonly ImmutableArray<LodStone> _stones;
    private readonly int _coarseCount;
    private readonly int[] _levels;
    private readonly float[] _sizes;
    private readonly float[] _priority;
    private readonly int[] _order;
    private readonly int[] _wanted;
    private readonly int _fixed;

    private PebbleLod(LodRanges ranges)
    {
        _stones = ranges.Stones;
        _levels = new int[_stones.Length];
        _sizes = new float[_stones.Length];
        _priority = new float[_stones.Length];
        _order = [.. Enumerable.Range(0, _stones.Length)];
        _wanted = new int[_stones.Length];
        _fixed = ranges.FixedLevel;
        _coarseCount = ranges.CoarseCount;
        Array.Fill(_levels, _fixed);
        CollectRanges();
    }

    /// <summary>A fresh state for one uploaded copy of a mesh, or nothing if it has no finer levels.</summary>
    public static PebbleLod? For(StageMesh mesh) => mesh.Lod is { } ranges ? new(ranges) : null;

    public static int FixedLevel => Mode switch { "fixed1" => 1, "fixed2" => 2, "fixed3" => 3, _ => 0 };

    public IReadOnlyList<int> Chosen => _levels;

    /// <summary>What to draw, in order. With no stone refined it is the ordinary mesh in one piece.</summary>
    public List<VertexRange> Draws { get; } = new(MostDraws);

    /// <summary>Picks the levels for a view. Returns whether any changed.</summary>
    public bool Update(Matrix4x4 viewProjection, int pixelsHigh)
    {
        if (_fixed > 0 || !Matrix4x4.Invert(viewProjection, out var back)) return false;
        // The eye is the one point that ends up at x = y = w = 0. Distances from it do not change when the view only turns.
        var eye = Vector4.Transform(new Vector4(0, 0, 1, 0), back);
        var pixels = new Vector3(viewProjection.M12, viewProjection.M22, viewProjection.M32).Length() * pixelsHigh / 2;
        return Update(new Vector3(eye.X, eye.Y, eye.Z) / eye.W, pixels, viewProjection);
    }

    /// <param name="pixels">Pixels across one metre, seen from one metre away.</param>
    public bool Update(Vector3 eye, float pixels) => Update(eye,pixels,null);

    private bool Update(Vector3 eye,float pixels,Matrix4x4? projection)
    {
        for (var i = 0; i < _stones.Length; i++)
        {
            var distance = Vector3.Distance(eye, _stones[i].Place);
            var size = _stones[i].Width * pixels / MathF.Max(distance, 0.1f);
            // A refined stone counts as a little larger and nearer than it is, so it does not flicker at the limit.
            _sizes[i] = _stones[i].CloseProxy ? (distance<=40f?size:0) : (distance * (_levels[i] > 0 ? Slack : 1) <= Farthest ? size : 0);
            _priority[i]=1f;
            if (_stones[i].CloseProxy && projection is { } vp)
            {
                var clip=Vector4.Transform(new Vector4(_stones[i].Place,1),vp);
                if (!(clip.W>0) || !float.IsFinite(clip.X+clip.Y+clip.W))
                { _sizes[i]=0;continue; }
                var x=clip.X/clip.W;var y=clip.Y/clip.W;
                // A conservative proxy sphere; a narrow telescope must not spend its
                // geometry budget on large blocks behind or outside the actual view.
                var radius=1.5f*_stones[i].Width/clip.W;
                var rx=radius*new Vector3(vp.M11,vp.M21,vp.M31).Length();
                var ry=radius*new Vector3(vp.M12,vp.M22,vp.M32).Length();
                if(MathF.Abs(x)>1+rx||MathF.Abs(y)>1+ry){_sizes[i]=0;continue;}
                _priority[i]=1f/(1+.75f*(x*x+y*y));
            }
        }

        // Largest first, and a refined stone before an equal one: the budget goes where it shows.
        Array.Sort(_order, (a, b) => Rank(b).CompareTo(Rank(a)) is var c && c != 0 ? c : a.CompareTo(b));
        var (left, stones, changed) = (TriangleBudget, MostStones, false);
        foreach (var i in _order)
        {
            var level = 0;
            if (_stones[i].CloseProxy)
                level = _sizes[i] >= 100f * (_levels[i] > 0 ? Slack : 1) ? 1 : 0;
            else
                while (level < Levels && _sizes[i] >= Enter[level] * (_levels[i] > level ? Slack : 1)) level++;
            while (level > 0 && (stones == 0 || Extra(_stones[i], level) > left)) level--;
            if (level > 0) (left, stones) = (left - Extra(_stones[i], level), stones - 1);
            _wanted[i] = level;
        }

        for (var i = 0; i < _levels.Length; i++)
        {
            changed |= _wanted[i] != _levels[i];
            _levels[i] = _wanted[i];
        }

        if (changed) CollectRanges();
        return changed;

        float Rank(int i) => _sizes[i] * _priority[i] / (_levels[i] > 0 ? Slack : 1);
    }

    public static int Extra(LodStone stone, int level) => level == 0 ? 0 : (stone.Finer[level - 1].Count - stone.Coarse.Count) / 3;

    private void CollectRanges()
    {
        Draws.Clear();
        var next = 0;
        for (var i = 0; i < _stones.Length; i++)
        {
            if (_levels[i] == 0) continue;
            var coarse = _stones[i].Coarse;
            if (coarse.First > next) Draws.Add(new(next, coarse.First - next));
            next = coarse.First + coarse.Count;
        }

        if (_coarseCount > next) Draws.Add(new(next, _coarseCount - next));
        for (var i = 0; i < _stones.Length; i++)
            if (_levels[i] > 0) Draws.Add(_stones[i].Finer[_levels[i] - 1]);
    }

    /// <summary>The same stone with its corners broken off and midpoints added, pushed inwards and a little down.</summary>
    public static Detail Refine(PebbleShapes.Shape shape, int seed, int levels)
    {
        var middle = PebbleShapes.Middle(shape.Outline);
        var chipped = Chipped(shape.Outline, FractalSlabOutline.PieceSeed(seed, 0, 1));
        var outline = chipped;
        var dips = new Vector2[outline.Length]; // shoulder and top, below the ordinary stone
        var shift = new Vector2(seed & 255, (seed >> 8) & 255);
        var deepest = DeepestDip;
        for (var octave = 1; octave < levels; octave++, deepest *= .62f)
        {
            var finer = FractalSlabOutline.Build(chipped, FractalSlabOutline.PieceSeed(seed, 0, 0), octave, Amplitude, ShortestEdge);
            if (!IsClean(finer, shape, middle)) break;
            var next = new Vector2[finer.Length];
            for (int i = 0, old = 0; i < finer.Length; i++)
            {
                if (old < outline.Length && finer[i] == outline[old])
                {
                    next[i] = dips[old++];
                    continue;
                }

                var (a, b) = (old - 1, old % outline.Length);
                var edge = outline[b] - outline[a];
                var along = Math.Clamp(Vector2.Dot(finer[i] - outline[a], edge) / edge.LengthSquared(), 0, 1);
                next[i] = Vector2.Lerp(dips[a], dips[b], along) + (deepest * new Vector2(Uneven(finer[i] + shift), Uneven(finer[i] - shift)));
            }

            (outline, dips) = (finer, next);
        }

        return new(outline,
            [.. dips.Select(d => shape.Shoulder - (d.X * shape.Shoulder))],
            [.. outline.Select((p, i) => shape.Level + Vector2.Dot(p - middle, shape.Lean) - dips[i].Y)],
            Dented: levels > 1);
    }

    // Two points on the edges beside each corner take its place, each its own way along.
    private static Vector2[] Chipped(Vector2[] outline, int seed)
    {
        var random = new Random(seed);
        return [.. outline.SelectMany<Vector2, Vector2>((p, i) =>
        [
            Vector2.Lerp(p, outline[(i + outline.Length - 1) % outline.Length], .10f + (.20f * random.NextSingle())),
            Vector2.Lerp(p, outline[(i + 1) % outline.Length], .10f + (.20f * random.NextSingle())),
        ])];
    }

    private static float Uneven(Vector2 p) => Math.Clamp((FractalSlabOutline.CapHeightFraction(p * 3) - .813f) / .174f, 0, 1);

    // The top is a fan around the crown, which is not the point the notches move towards.
    private static bool IsClean(Vector2[] outline, PebbleShapes.Shape shape, Vector2 middle) =>
        PebbleShapes.IsFan([.. outline.Select(p => Vector2.Lerp(middle, p, shape.Taper))], shape.Crown);
}

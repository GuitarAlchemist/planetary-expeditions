using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Craters of one size: how many, their diameters in metres, and how far from the start their middles may lie on each side.</summary>
internal readonly record struct CraterTier(int Count, float Smallest, float Largest, float Within);

/// <summary>
/// The look of a moon's made-up near ground. Lengths are in metres; depth and rim are parts of a crater's diameter, the
/// floor and the rim's reach parts of its radius, and burial a part of a block's height.
/// </summary>
internal sealed record RegolithStyle(
    CraterTier[] Tiers, float Depth, float Rim, float Floor, float RimReach, float Grain,
    int Blocks, float SmallestBlock, float LargestBlock, int BlockCuts, float LeastBurial, float MostBurial)
{
    /// <summary>Crisper bowls with raised rims, and many angular blocks.</summary>
    public static readonly RegolithStyle Phobos = new(
        [new(10, 9, 16, 90), new(36, 4, 8, 80), new(64, 1.6f, 3.2f, 26)], Depth: .13f, Rim: .03f, Floor: .15f, RimReach: .5f, Grain: .055f,
        Blocks: 460, SmallestBlock: .18f, LargestBlock: 1.5f, BlockCuts: 9, LeastBurial: .2f, MostBurial: .5f);

    /// <summary>Fewer, shallow craters, half filled and with hardly any rim, and a few worn blocks sunk deep.</summary>
    public static readonly RegolithStyle Deimos = new(
        [new(5, 12, 20, 90), new(14, 5, 9, 80), new(16, 2, 3.6f, 26)], Depth: .07f, Rim: .009f, Floor: .35f, RimReach: .8f, Grain: .018f,
        Blocks: 90, SmallestBlock: .15f, LargestBlock: .8f, BlockCuts: 14, LeastBurial: .45f, MostBurial: .7f);
}

/// <summary>One crater: its middle, mean radius, depth and rim height in metres, and the phases that make it irregular.</summary>
internal readonly record struct Crater(float East, float North, float Radius, float Depth, float Rim, float Floor, float RimReach, Vector4 Phase)
{
    private const float Uneven = .15f; // the outline's radius strays by at most this part

    /// <summary>Nothing changes farther than this from the middle.</summary>
    public float Reach => Radius * (1 + Uneven) * (1 + RimReach);

    /// <summary>The outline's distance from the middle in a direction, in radians from east to north.</summary>
    public float Outline(float angle) => Radius * (1
        + (.07f * MathF.Cos((2 * angle) + Phase.X)) + (.05f * MathF.Cos((3 * angle) + Phase.Y)) + (.03f * MathF.Cos((5 * angle) + Phase.Z)));

    /// <summary>How much the crater lifts the ground at a place, or lowers it.</summary>
    public float At(float east, float north)
    {
        var (x, y) = (east - East, north - North);
        var away = MathF.Sqrt((x * x) + (y * y));
        if (away >= Reach) return 0;
        var angle = MathF.Atan2(y, x);
        var part = away / Outline(angle); // 1 on the rim's crest
        // The bowl, with one side slumped so that the bottom is not a round dish.
        var bowl = part >= 1 ? 0 : (1 - MoonRegolith.Ease((part - Floor) / (1 - Floor))) * (1 + (.7f * part * (1 - part) * MathF.Cos(angle - Phase.W)));
        // The rim falls off faster inwards than outwards, and is lower on some sides.
        var crest = MoonRegolith.Ease(1 - (part < 1 ? (1 - part) / .35f : (part - 1) / RimReach)) * (1 + (.35f * MathF.Cos((3 * angle) + Phase.W)));
        return (Rim * crest) - (Depth * bowl);
    }
}

/// <summary>
/// Opt-in made-up detail for the ground near the start on a moon: irregular craters and grain that are part of the ground
/// one walks on, and separate <see cref="MoonBlocks"/> that are only drawn. The two styles follow how the moons look from
/// orbit, but no crater or block here was observed. It repeats exactly for a seed.
/// </summary>
internal sealed class MoonRegolith
{
    private readonly uint _seed;
    private const float CellSize = 8f;
    private readonly Dictionary<(int East, int North), Crater[]> _nearby;

    public MoonRegolith(RegolithStyle style, uint seed, bool surfaceStyle=false)
    {
        (Style, _seed, SurfaceStyle) = (style, seed, surfaceStyle);
        var random = new Random((int)seed);
        var craters = new List<Crater>();
        foreach (var tier in style.Tiers)
        {
            var first = craters.Count;
            for (var tries = tier.Count * 40; tries > 0 && craters.Count - first < tier.Count; tries--)
            {
                float Turn() => random.NextSingle() * MathF.Tau;
                var across = PowerLaw(random, tier.Smallest, tier.Largest);
                var fresh = .7f + (.3f * random.NextSingle()); // the others have worn down more
                var crater = new Crater(tier.Within * ((2 * random.NextSingle()) - 1), tier.Within * ((2 * random.NextSingle()) - 1),
                    across / 2, style.Depth * across * fresh, style.Rim * across * fresh, style.Floor, style.RimReach, new(Turn(), Turn(), Turn(), Turn()));
                // The start keeps its height. Craters of a size stay apart, so that depths add up only from one size to the next.
                if (MathF.Sqrt((crater.East * crater.East) + (crater.North * crater.North)) < crater.Reach + 1) continue;
                if (craters.Skip(first).Any(c => Vector2.Distance(new(c.East, c.North), new(crater.East, crater.North)) < c.Reach + crater.Reach)) continue;
                craters.Add(crater);
            }
        }
        Craters = craters.AsReadOnly();
        _nearby = Index(craters);
        LargestRelief = style.Grain + style.Tiers.Sum(t => 1.2f * style.Depth * t.Largest);
    }

    public RegolithStyle Style { get; }
    internal bool SurfaceStyle { get; }

    public IReadOnlyList<Crater> Craters { get; }

    /// <summary>The craters and grain never rise or sink more than this, in metres.</summary>
    public float LargestRelief { get; }

    /// <summary>What the craters add to the ground at a place.</summary>
    public float Relief(float east, float north)
    {
        // The index only removes craters whose contribution is zero. Retain generation order so
        // floating-point addition and hence the walked/drawn surface remain identical.
        if (!float.IsFinite(east) || !float.IsFinite(north)) return Sum(Craters, east, north);
        return _nearby.TryGetValue((Cell(east), Cell(north)), out var craters) ? Sum(craters, east, north) : 0f;
    }

    private static float Sum(IReadOnlyList<Crater> craters, float east, float north)
    {
        var sum = 0f;
        for (var i = 0; i < craters.Count; i++) sum += craters[i].At(east, north);
        return sum;
    }

    private static int Cell(float position) => (int)MathF.Floor(position / CellSize);

    /// <summary>Conservatively bin the support of each crater. An extra cell on each side
    /// prevents a rounding error at a cell or reach boundary from omitting a contributing crater.</summary>
    private static Dictionary<(int East, int North), Crater[]> Index(IEnumerable<Crater> craters)
    {
        var bins = new Dictionary<(int East, int North), List<Crater>>();
        foreach (var crater in craters)
            for (var east = Cell(crater.East - crater.Reach) - 1; east <= Cell(crater.East + crater.Reach) + 1; east++)
                for (var north = Cell(crater.North - crater.Reach) - 1; north <= Cell(crater.North + crater.Reach) + 1; north++)
                {
                    var key = (east, north);
                    if (!bins.TryGetValue(key, out var bin)) bins.Add(key, bin = []);
                    bin.Add(crater);
                }
        return bins.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    /// <summary>Unevenness too small for the 1 m grid.</summary>
    public float Grain(float east, float north) => Style.Grain
        * ((.7f * MoonGround.Noise(east, north, 1.3f, 21, _seed)) + (.3f * MoonGround.Noise(east, north, .6f, 22, _seed)));

    /// <summary>The drawn blocks, always the same for a seed and a ground.</summary>
    public IReadOnlyList<MoonBlock> AddBlocks(List<Vertex> mesh, Func<float, float, float?> ground) =>
        MoonBlocks.AddTo(mesh, this, ground, new Random((int)_seed + 1));

    /// <summary>A size between two others, with many more small ones than large ones.</summary>
    internal static float PowerLaw(Random random, float smallest, float largest)
    {
        const float power = 2.2f;
        return smallest * MathF.Pow(1 - (random.NextSingle() * (1 - MathF.Pow(smallest / largest, power))), -1 / power);
    }

    internal static float Ease(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - (2 * x));
    }
}

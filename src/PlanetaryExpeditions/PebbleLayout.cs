using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Where the optional pebbles with real relief lie. The app builds their mesh from this list, and local-soil.glsl makes
/// the same draw to leave out its painted pebble and lay a contact shadow there. Invented stones, not surveyed ones.
/// Places are the renderer's x and z in metres.
/// </summary>
internal static class PebbleLayout
{
    internal readonly record struct Pebble(Vector2 Place, float Radius, float Height, int Seed, float Raise = 1)
    {
        /// <summary>The height the mesh gets. Height stays the first draw: the family and the outline follow from it.</summary>
        public float Tall => Height * Raise;
    }

    public static readonly bool Enabled = Environment.GetEnvironmentVariable("PLANETARY_RELIEF_PEBBLES") == "1"
        && Environment.GetEnvironmentVariable("PLANETARY_LOCAL_SOIL") == "1";

    /// <summary>PROTOTYPE (MARS-VOLUME-01): a minority of the higher pebbles become stocky blocks. Only their height changes.</summary>
    public static readonly bool Stocky = Environment.GetEnvironmentVariable("PLANETARY_PEBBLE_BLOCKS") == "1";

    /// <summary>The ground's vertex colour: anything else in the ground mesh is a stone.</summary>
    public static readonly Vector3 GroundColor = new(0.42f, 0.22f, 0.13f);

    // Cell and seed are those of the largest painted pebbles in local-soil.glsl, which these replace.
    private const float Cell = 0.24f;
    private const float Core = 6f;   // pebbles of this size are meshes up to here,
    private const float Reach = 16f; // then more and more of them painted, so the field has no rim
    private const float FewestPerCell = 0.02f;
    private const float MostPerCell = 0.27f;
    private const float LowestBlock = 0.667f; // height over radius: plates are lower than this and stay as they are
    private const float BlockShare = 0.30f;   // of the pebbles that are not plates
    private const float BlockLow = 1.2f;      // a block's height over its radius. Any higher, and its shadow could end
    private const float BlockHigh = 1.6f;     // outside the neighbouring cells the shader searches
    private const int SeedX = 277;
    private const int SeedY = -689;
    private static readonly Vector2 Center = new(1.1f, 3.7f);

    /// <summary>The same numbers for the shader.</summary>
    public static string Glsl => string.Create(CultureInfo.InvariantCulture, $"""
        #define RELIEF_PEBBLES
        const float RELIEF_CELL = {Cell:F4};
        const float RELIEF_CORE = {Core:F4};
        const float RELIEF_REACH = {Reach:F4};
        const float RELIEF_FEWEST = {FewestPerCell:F4};
        const float RELIEF_MOST = {MostPerCell:F4};
        const ivec2 RELIEF_SEED = ivec2({SeedX}, {SeedY});
        const vec2 RELIEF_CENTER = vec2({Center.X:F4}, {Center.Y:F4});
        const vec3 GROUND_COLOR = vec3({GroundColor.X:F4}, {GroundColor.Y:F4}, {GroundColor.Z:F4});

        """) + (Stocky ? string.Create(CultureInfo.InvariantCulture, $"""
        #define RELIEF_BLOCKS
        const float BLOCK_LOWEST = {LowestBlock:F4};
        const float BLOCK_SHARE = {BlockShare:F4};
        const float BLOCK_LOW = {BlockLow:F4};
        const float BLOCK_HIGH = {BlockHigh:F4};

        """) : "");

    /// <param name="closest">How near the closest draw came to going the other way. The CPU and the GPU round
    /// differently in the last digits, so a very small margin could leave a shadow without its pebble.</param>
    public static List<Pebble> Build(out float closest, bool stocky = false)
    {
        var pebbles = new List<Pebble>();
        closest = float.MaxValue;
        var first = (X: (int)MathF.Floor((Center.X - Reach) / Cell), Y: (int)MathF.Floor((Center.Y - Reach) / Cell));
        var span = (int)MathF.Ceiling(2 * Reach / Cell) + 1;
        for (var y = first.Y; y <= first.Y + span; y++)
        {
            for (var x = first.X; x <= first.X + span; x++)
            {
                var middle = new Vector2(x + 0.5f, y + 0.5f) * Cell;
                if (Vector2.Distance(middle, Center) >= Reach) continue; // the draw is already hopeless here

                var (idX, idY) = (x + SeedX, y + SeedY);
                var draw = Tone(idX, idY) - Density(middle);
                closest = MathF.Min(closest, MathF.Abs(draw));
                if (draw >= 0) continue;

                var size = Tone(idX + 71, idY + 13);
                var radius = Cell * float.Lerp(0.08f, 0.23f, size * size);
                var jitter = new Vector2(Tone(idX + 19, idY + 47), Tone(idX + 53, idY + 29));
                var place = (new Vector2(x + 0.25f, y + 0.25f) + (0.5f * jitter)) * Cell;
                var ratio = float.Lerp(0.5f, 1f, jitter.X);
                var raise = 1f;
                if (stocky)
                {
                    var share = Tone(idX + 131, idY + 211);
                    closest = MathF.Min(closest, MathF.Min(MathF.Abs(ratio - LowestBlock), MathF.Abs(share - BlockShare)));
                    if (ratio >= LowestBlock && share < BlockShare) raise = float.Lerp(BlockLow, BlockHigh, Tone(idX + 137, idY + 223)) / ratio;
                }

                pebbles.Add(new(place, radius, radius * ratio, unchecked((idX * 73856093) ^ (idY * 19349663)), raise));
            }
        }

        return pebbles;
    }

    // The rest mirrors mineralTone, slopedBand, turnedBand and reliefDensity in the shaders.
    private static float Tone(int x, int y)
    {
        unchecked
        {
            var v = ((uint)x * 0x9e3779b9u) ^ ((uint)y * 0x85ebca6bu);
            v = (v ^ (v >> 16)) * 0x7feb352du;
            v ^= v >> 15;
            return (v >> 8) / 16777215f;
        }
    }

    private static float Density(Vector2 p)
    {
        var mask = (0.45f * Band(p, new(0.80f, 0.60f), new(17.3f, -5.9f), 13f))
            + (0.70f * Band(p, new(0.96f, 0.28f), new(-8.7f, 23.1f), 4.3f))
            + (0.45f * Band(p, new(0.60f, -0.80f), new(31.9f, 11.3f), 1.45f))
            + (0.30f * Band(p, new(0.28f, 0.96f), new(3.1f, -41.7f), 0.47f));
        var t = Math.Clamp((mask + 0.12f) / 0.54f, 0f, 1f);
        var thin = Math.Clamp((Vector2.Distance(p, Center) - Core) / (Reach - Core), 0f, 1f);
        return float.Lerp(FewestPerCell, MostPerCell, t * t * (3 - (2 * t))) * (1 - (thin * thin * (3 - (2 * thin))));
    }

    private static float Band(Vector2 p, Vector2 turn, Vector2 shift, float cell)
    {
        var grid = (new Vector2((turn.X * p.X) - (turn.Y * p.Y), (turn.Y * p.X) + (turn.X * p.Y)) + shift) / cell;
        var (x, y) = ((int)MathF.Floor(grid.X), (int)MathF.Floor(grid.Y));
        var f = grid - new Vector2(x, y);
        var t = f * f * (new Vector2(3) - (2 * f));
        return float.Lerp(float.Lerp(Tone(x, y), Tone(x + 1, y), t.X), float.Lerp(Tone(x, y + 1), Tone(x + 1, y + 1), t.X), t.Y) - 0.5f;
    }
}

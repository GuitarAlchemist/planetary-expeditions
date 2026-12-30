using System.Numerics;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>
/// The shadows stones lay on the ground past the wide shadow map, painted once, when the place opens: the sun of a visit
/// does not move. Each stone counts as half an egg as wide and as high as it is drawn, on the measured ground.
/// The photos' own shadows were taken out of the ground's tone, so none is drawn twice.
/// </summary>
internal static class FarShade
{
    public const int Side = 2592;     // texels
    public const float Step = .25f;   // metres
    public const float Nearest = 45;  // metres from the start: the wide map reaches 60
    public const float Smallest = .3f; // metres wide

    /// <param name="first">Middle of the first texel, metres east and south of the start.</param>
    /// <param name="toSun">Towards the sun, y up.</param>
    /// <returns>Share of each texel in shadow, all smaller sizes included.</returns>
    public static SitePicture Paint(IEnumerable<(Vector2 Place, float Width, float Tall)> stones, Vector2 first, Vector3 toSun, Func<float, float, float?> ground)
    {
        var shade = new byte[Side * Side];
        var flat = new Vector2(toSun.X, toSun.Z);
        foreach (var (place, width, tall) in stones)
        {
            if (width < Smallest || place.Length() < Nearest || ground(place.X, -place.Y) is not { } foot) continue;
            // On ground that falls away from the sun a shadow is longer: look twice as far as on a flat one.
            var end = place - (flat / toSun.Y * tall * 2);
            var (low, high) = ((Vector2.Min(place, end) - new Vector2(width) - first) / Step, (Vector2.Max(place, end) + new Vector2(width) - first) / Step);
            for (var row = Math.Max(0, (int)low.Y); row <= Math.Min(Side - 1, (int)high.Y + 1); row++)
                for (var column = Math.Max(0, (int)low.X); column <= Math.Min(Side - 1, (int)high.X + 1); column++)
                {
                    var hidden = 0;
                    for (var k = 0; k < 16; k++)
                    {
                        var at = first + (Step * new Vector2(column + (((k & 3) - 1.5f) / 4), row + (((k >> 2) - 1.5f) / 4)));
                        if (ground(at.X, -at.Y) is { } up && Hides(at - place, up - foot, width, tall, toSun)) hidden++;
                    }

                    var texel = (row * Side) + column;
                    shade[texel] = (byte)Math.Max(shade[texel], hidden * 255 / 16);
                }
        }

        return new("candor far shade", FinerCandor.Smaller(shade, Side, Side, 1), Side, Side, VkFormat.R8UNorm, true, 1);
    }

    /// <summary>Whether the stone stands between a point of the ground and the sun.</summary>
    internal static bool Hides(Vector2 from, float up, float width, float tall, Vector3 toSun)
    {
        var size = new Vector3(.46f * width, tall, .46f * width);
        var (at, way) = (new Vector3(from.X, up, from.Y) / size, toSun / size);
        var (a, b, c) = (way.LengthSquared(), Vector3.Dot(at, way), at.LengthSquared() - 1);
        return c < 0 || (b < 0 && (b * b) > a * c);
    }
}

using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE (MARS-ROCKLOOK-01): the stones that have a mesh get rock colours, grain and broken faces in
/// local-soil.glsl. Mesh, places and everything else stay as they are. PLANETARY_ROCK_LOOK=1 turns it on; "mask"
/// paints those stones magenta instead, to check that nothing else changes.
/// </summary>
internal static class RockLook
{
    // Medians of small patches of sunlit rock in NASA's PIA23727 (sol 4), an image already processed for
    // display. They guide an invented material: they are not measured reflectances.
    private static readonly string[] Grey = ["b3a08a", "b3a086", "b09a86"];
    private static readonly string[] Beige = ["d2bc9e"];
    private static readonly string[] Brown = ["9e8873", "a98d74"];

    // A face turned to the sun gets about this much light in local-soil.glsl, so this brings it to the sample's own tone.
    private const float SunlitFace = 1.10f;

    public static string Glsl => Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") switch
    {
        "1" => $"#define ROCK_LOOK\n{Constant("ROCK_GREY", Grey)}{Constant("ROCK_BEIGE", Beige)}{Constant("ROCK_BROWN", Brown)}",
        "mask" => "#define ROCK_MASK\n",
        "ids" => "#define ROCK_PIECE_ID_MASK\n",
        _ => "",
    };

    private static string Constant(string name, string[] samples)
    {
        var mean = samples.Select(Linear).Aggregate((a, b) => a + b) / samples.Length / SunlitFace;
        return string.Create(CultureInfo.InvariantCulture, $"const vec3 {name} = vec3({mean.X:F5}, {mean.Y:F5}, {mean.Z:F5});\n");
    }

    private static Vector3 Linear(string hex)
    {
        float Part(int at)
        {
            var c = Convert.ToInt32(hex.Substring(at, 2), 16) / 255f;
            return c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
        }

        return new(Part(0), Part(2), Part(4));
    }
}

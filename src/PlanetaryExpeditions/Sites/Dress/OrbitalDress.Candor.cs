using System.Globalization;
using System.Numerics;
using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>What a place wears over its measured ground, ready for the graphics card.</summary>
/// <param name="Ground">The measured ground again, cut finer in its own planes, painted.</param>
/// <param name="Stones">Stones and the sand at their foot. They cast shadows.</param>
/// <param name="Hills">Relief past the tile, for the eye only. It casts none: its shadows are those of the photo.</param>
/// <param name="Around">What lies beyond, with its colors brought to those of the ground.</param>
/// <param name="CloseShadow">The middle of the fine shadow map.</param>
/// <param name="Fragment">The surface as SPIR-V, from the app's folder of shaders.</param>
internal sealed record SiteDress(Vertex[] Ground, Vertex[] Stones, Vertex[] Hills, Vertex[] Around, Vector3 CloseShadow, Func<string, byte[]> Fragment)
{
    /// <summary>What the surface reads beside the shadow maps, from set 1 binding 1 on.</summary>
    public IReadOnlyList<SitePicture> Pictures { get; init; } = [];
}

/// <summary>A second, finer shadow map around the start: 7 mm texels, against 6 cm in the wide one.</summary>
internal static class CloseShadow
{
    public const int MapSize = 2048;
    public const float Half = 7.2f; // metres

    /// <summary>The wide map's two sideways axes, narrowed. Depth keeps the wide map's axis. close-shadow.glsl computes the same thing.</summary>
    public static (Vector4 X, Vector4 Y) Axes(Vector4 lightX, Vector4 lightY, Vector3 center)
    {
        return (Narrow(lightX), Narrow(lightY));

        Vector4 Narrow(Vector4 wide)
        {
            var axis = Vector3.Normalize(new Vector3(wide.X, wide.Y, wide.Z)) / Half;
            return new(axis, -Vector3.Dot(axis, center));
        }
    }
}

internal sealed partial class OrbitalDress
{
    /// <summary>Beside the relief of the place. Without this folder the place opens bare, as before.</summary>
    public const string Folder = "aspect";

    public const float WideShadow = 60; // metres: the radius that work was judged with

    private const double StartElevation = 923.4007568359375; // metres above the areoid, in that work's own frame

    // Exactly the files this look was judged with.
    public static readonly PinnedFile[] CandorFiles =
    [
        new("site.json", new PinnedForm(621, "88f9d7cc8be142be6867df10ef2c21253a099f3f5559c0b74320c1cbbf99672e")),
        new("blocs.f32", new PinnedForm(5496, "24d359886b325081edb35dfe9146b71b4df6458317ba8901956a9b59c02fa1d0")),
        new("blocs-clarte.u8", new PinnedForm(458, "e7334187217af83188cdd816d26fd0b9997d8a791b8a83849d228f8ef3397772")),
        new("teinte.u8", new PinnedForm(4611700, "adaafd73342a607df2803eeee5afbf60e5d6f26ff7647c59286e785230c87a11")),
        new("sable.u8", new PinnedForm(4611700, "fe3dd58450b691363a540fdb8b52aec3561f944061b3e99ff09076410f51727a")),
        new("densite.u8", new PinnedForm(4611700, "2fd32209eec821e8acaac29c93cf233d14035b04eba9ff627a0461b1dc429d47")),
        new("loin-relief.i16", new PinnedForm(8000000, "876923b9eabc53dd597cd82ef070878826e0b76a4959c6ca8b125c2244fd0a2c")),
        new("loin-teinte.u8", new PinnedForm(4000000, "6ac6d6961a5251a455fac8123cd61650ca5c23a651cb17203a7eb27e2aad98ca")),
        new("loin-matiere.u8", new PinnedForm(4000000, "d67b956b9ae6c28f8c56ab9832e1b7f52285dc6472e5047d9336eb083e6b6f4e")),
        new("loin-vu.u8", new PinnedForm(3969, "859314de1098fd920aea80ead655e2fc81cf54288f96f6568baa088755f61f30")),
    ];

    /// <summary>The dress of Candor over its measured ground, or null when its folder is not there. Anything else than the known files is refused.</summary>
    public static SiteDress? Candor(string placeFolder, MeasuredPlace place, CancellationToken stop = default)
    {
        var folder = Path.Combine(placeFolder, Folder);
        if (!Directory.Exists(folder) && !File.Exists(folder)) return null;
        if (place.Place.Id != MeasuredPlace.Candor.Id) throw new InvalidDataException("this dress was made for Candor");
        using var held = new PinnedFolder(folder, CandorFiles, stop);
        var finer = FinerCandor.Open(placeFolder, stop);
        var dress = new OrbitalDress(held) { Finer = finer };

        if (finer is not null && finer.BoulderHeights.Count != dress.Boulders.Count) throw new InvalidDataException("the finer look counts other boulders");

        // That work counts from the start of the visit and from the height of the ground there; the place, from its own anchor.
        var known = place.Place;
        var origin = Geometry.World((float)known.Start.East, (float)known.Start.North, (float)(StartElevation - known.ElevationMeters));
        float? Ground(float east, float north) => place.Grid.At(east + origin.X, north - origin.Z) is { } up ? up - origin.Y : null;
        var native = place.BuildGround(tone: false);
        var mesh = new List<Vertex>(native.Length);
        foreach (var v in native) mesh.Add(v with { Position = v.Position - origin, Normal = v.Normal / MeasuredPlace.AirMark });
        var (ground, stones, hills) = dress.Dress(mesh, Ground);
        return new(Placed(ground), Placed(stones), Placed(hills), dress.Beyond(place, origin), origin + new Vector3(.8f, 0, 2.8f), root => Fragment(root, known.ElevationMeters, dress.Glsl + finer?.Glsl, origin)) { Pictures = finer is null ? [] : [.. finer.Pictures, dress.Shade(finer, Geometry.SunDirection(known.Sun), Ground)] };

        Vertex[] Placed(List<Vertex> made)
        {
            var placed = new Vertex[made.Count];
            for (var i = 0; i < placed.Length; i++) placed[i] = made[i] with { Position = made[i].Position + origin, Normal = made[i].Normal * MeasuredPlace.AirMark };
            return placed;
        }
    }

    // Chosen by eye in that work, for what lies past the hills: sand under 0.8 of the mean brightness, rock above. Within 90 m
    // of the tile's end the color starts from that of the last ground.
    private Vertex[] Beyond(MeasuredPlace place, Vector3 origin)
    {
        var known = place.Place;
        var middle = -origin; // of the tile, seen from the start
        var around = place.BuildAround(tone: true);
        for (var i = 0; i < around.Length; i++)
        {
            var v = around[i];
            var tone = v.Color.X / PebbleLayout.GroundColor.X;
            if (v.Color == PebbleLayout.GroundColor && !place.Pictured(v.Position.X, -v.Position.Z)) tone = .95f;
            around[i] = v with { Color = Join(v.Position - origin, Far(tone)) };
        }

        return around;

        static Vector3 Far(float tone) => Vector3.Lerp(new(.178f, .108f, .069f), new(.5f, .3f, .172f), Math.Clamp((tone - .72f) / .5f, 0, 1)) * (.35f + (.65f * tone)) * 1.02f;

        Vector3 Join(Vector3 at, Vector3 far)
        {
            var (x, z) = (Math.Clamp(at.X, middle.X - 318, middle.X + 318), Math.Clamp(at.Z, middle.Z - 320, middle.Z + 320));
            var away = new Vector2(at.X - x, at.Z - z).Length() / 90;
            return away >= 1 ? far : Vector3.Lerp(Edge(x, z), far, away * away * (3 - (2 * away)));
        }

        Vector3 Edge(float x, float z)
        {
            float tone = 0, sand = 0;
            for (var j = -4; j <= 4; j++) for (var i = -4; i <= 4; i++) (tone, sand) = (tone + (Tone(x + i, z + j) / 81), sand + (Sand(x + i, z + j) / 81));
            return Vector3.Lerp(new Vector3(.455f, .284f, .172f) * tone, new Vector3(.178f, .108f, .069f) * Math.Clamp(tone / .75f, .6f, 1.7f), Math.Clamp((sand - .3f) / .5f, 0, 1)) * 1.02f;
        }
    }

    /// <summary>The ordinary look with this surface in place of the soil, in the air of the place. No shader of the app is edited.</summary>
    /// <exception cref="InvalidDataException">The ordinary look no longer has the places this needs, or does not compile.</exception>
    internal static byte[] Fragment(string root, double originElevation, string constants, Vector3 origin) =>
        ShaderSources.Compile(PilotShaderSources.PathOf(root, "jezero-look.frag"), ShaderKind.FragmentShader, source => Text(source, originElevation, constants, origin));

    internal static string Text(string source, double originElevation, string constants, Vector3 origin)
    {
        static string Number(float value) => value.ToString("F5", CultureInfo.InvariantCulture);
        var middle = origin + new Vector3(.8f, 0, 2.8f);
        foreach (var (seam, code) in new[]
        {
            ("// @SOIL_DECLARATIONS@", $"""
                #define NEAR_SHADOW
                const vec3 NEAR_CENTER = vec3({Number(middle.X)}, {Number(middle.Y)}, {Number(middle.Z)});
                const float NEAR_HALF = {Number(CloseShadow.Half)};
                #include "close-shadow.glsl"
                #include "candor-bands.glsl"
                vec3 placeAt() {"{"} return vPos; {"}"}
                {constants}
                #define vPos (vPos - vec3({Number(origin.X)}, {Number(origin.Y)}, {Number(origin.Z)}))
                #include "candor-look.glsl"
                {(constants.Contains("FINER_CANDOR", StringComparison.Ordinal) ? "#include \"candor-finer.glsl\"" : "")}
                #undef vPos

                """),
            ("// @SOIL_BLEND@", $"litTerrain = {(constants.Contains("FINER_CANDOR", StringComparison.Ordinal) ? "finerSurface" : "siteSurface")}(n,toSun,visibility,sky);"),
            ("// @ATMOSPHERE_DECLARATIONS@", FormattableString.Invariant($"{DaySkyGradient.PalettesGlsl}\n#include \"mars-atmosphere.glsl\"\n#define PLACE_ORIGIN_ELEVATION {originElevation:F2}\n#include \"place-air.glsl\"")),
            ("// @ATMOSPHERE_BLEND@", "litTerrain = throughPlaceAir(litTerrain, toSun);"),
        })
        {
            if (source.Split(seam).Length != 2) throw new InvalidDataException($"jezero-look.frag has no single {seam}");
            source = source.Replace(seam, code, StringComparison.Ordinal);
        }

        return source;
    }
}

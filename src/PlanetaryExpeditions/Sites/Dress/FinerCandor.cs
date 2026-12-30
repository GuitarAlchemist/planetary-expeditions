using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions;

/// <summary>A picture the surface of a dressed place reads, all its smaller sizes included, largest first.</summary>
internal sealed record SitePicture(string Name, byte[] Texels, int Width, int Height, VkFormat Format, bool Mips, int BytesPerTexel = 4);

/// <summary>
/// A second look for Candor, laid over the first one: the same measured ground, boulders and hills, with what the two orbital
/// photos show at 25 cm read for each pixel, and invented plates that follow the direction of the layers in those photos.
/// It lives in its own folder. Without it, Candor keeps the first look, to the byte.
/// </summary>
internal sealed class FinerCandor
{
    public const string Folder = "aspect-fin";

    private sealed record Description(string Photo, int PhotoColumns, int PhotoRows, float PhotoFirstX, float PhotoFirstZ, float PhotoStep,
        string Beds, int BedColumns, int BedRows, float BedFirstX, float BedFirstZ, float BedStep, float BedLow, float BedHigh, string BoulderHeights,
        SiteAround.Description Around, Square Hills, Square Mountain);

    /// <param name="File">Tone / 2.55 and dark sand, a byte each.</param>
    private sealed record Square(string File, int Side, float Step, float FirstX, float FirstZ);

    // @FILES
    public static readonly PinnedFile[] Files =
    [
        new("site-fin.json", new PinnedForm(846, "4314fca422b98fc9dceaefdb00b703d4cb9c8423d9bfa2a538f3574f94229e9b")),
        new("blocs-hauteur.f32", new PinnedForm(1832, "7fa87e1ac05c36df1457f84748af3142e694734e1b1d66289eff9301d647739e")),
        new("collines.rg8", new PinnedForm(32000000, "c311a6596203135ae91b60edc824f0325a544307b4895fda6c2e71ad41f0ee8b")),
        new("couches.r16", new PinnedForm(832042, "3a05fd2c37dc3e3c8d24ce0037b7755f55a8c0776b39dffaf9eacdd924a8593f")),
        new("loin-matiere.u8", new PinnedForm(9000000, "85f15aaa563d453969a8716dc0465884531b2bb879116e3e4c4f3fb405347014")),
        new("loin-relief.i16", new PinnedForm(18000000, "0948bd274ed482ea2fb0f835550d65fe48d65402969720f779bc23b8f882dafa")),
        new("loin-teinte.u8", new PinnedForm(9000000, "d54554b4b9c265a2a373112e5fccf97bf2286dc49fae0b8aabf8ca5ec6777ad3")),
        new("loin-vu.u8", new PinnedForm(8836, "6531097273f77055d597e0a64281080d43f3fdc02b53c220b2cb79d83a73dc63")),
        new("montagne.rg8", new PinnedForm(13107200, "d355d7845b6466e790e95febafd36d15f3474887566eaabbc7aca3df03211e99")),
        new("photo.rgba8", new PinnedForm(26666572, "3cf50ba418dbf287674b852f1997a7221fb1e8a3762a4ffc7262be60c4fffc84")),
    ];
    // @END

    private readonly Description site;

    private FinerCandor(PinnedFolder held)
    {
        site = JsonSerializer.Deserialize<Description>(held.Bytes("site-fin.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("site-fin.json is empty");
        var photo = held.Bytes(site.Photo);
        var beds = held.Bytes(site.Beds);
        if (photo.Length != site.PhotoColumns * site.PhotoRows * 4 || beds.Length != site.BedColumns * site.BedRows * 2) throw new InvalidDataException("a picture of the finer look has another size than it says");
        BoulderHeights = MemoryMarshal.Cast<byte, float>(held.Bytes(site.BoulderHeights)).ToArray();
        Pictures =
        [
            new("candor photo", Smaller(photo, site.PhotoColumns, site.PhotoRows, 4), site.PhotoColumns, site.PhotoRows, VkFormat.R8G8B8A8UNorm, true),
            new("candor beds", beds, site.BedColumns, site.BedRows, VkFormat.R16UNorm, false, 2),
            Far("candor hills", site.Hills), Far("candor mountain", site.Mountain),
        ];
        Around = new(site.Around, held);

        SitePicture Far(string name, Square far)
        {
            var texels = held.Bytes(far.File);
            return texels.Length == far.Side * far.Side * 2 ? new(name, Smaller(texels, far.Side, far.Side, 2), far.Side, far.Side, VkFormat.R8G8UNorm, true, 2) : throw new InvalidDataException($"{far.File} has another size than it says");
        }
    }

    /// <summary>The hills, on the producer's own relief at 1 m, out to 1.5 km.</summary>
    public SiteAround Around { get; }

    public IReadOnlyList<SitePicture> Pictures { get; }

    /// <summary>Where the picture of far shadows begins: with the photo.</summary>
    public Vector2 ShadeFirst => new(site.PhotoFirstX, site.PhotoFirstZ);

    /// <summary>Metres above the ground, read in the length of each boulder's shadow, in the order of the first look's list.</summary>
    public IReadOnlyList<float> BoulderHeights { get; }

    /// <summary>The finer look beside the first one, or null when its folder is not there. Anything else than the known files is refused.</summary>
    public static FinerCandor? Open(string placeFolder, CancellationToken stop = default)
    {
        var folder = Path.Combine(placeFolder, Folder);
        if (!Directory.Exists(folder) && !File.Exists(folder)) return null;
        using var held = new PinnedFolder(folder, Files, stop);
        return new(held);
    }

    /// <summary>Where the pictures lie, for the shader: metres east and south of the visit's start.</summary>
    public string Glsl => FormattableString.Invariant($"""

        #define FINER_CANDOR
        const vec2 PHOTO_FIRST = vec2({site.PhotoFirstX:F4}, {site.PhotoFirstZ:F4});
        const float PHOTO_STEP = {site.PhotoStep:F4};
        const vec2 BEDS_FIRST = vec2({site.BedFirstX:F4}, {site.BedFirstZ:F4});
        const float BEDS_STEP = {site.BedStep:F4};
        const float BEDS_LOW = {site.BedLow:F4};
        const float BEDS_SPAN = {site.BedHigh - site.BedLow:F4};
        const vec4 HILLS_AT = vec4({site.Hills.FirstX:F4}, {site.Hills.FirstZ:F4}, {site.Hills.Step:F4}, {site.Hills.Side}.0);
        const float SHADE_ACROSS = {FarShade.Side * FarShade.Step:F4};
        const vec4 MOUNTAIN_AT = vec4({site.Mountain.FirstX:F4}, {site.Mountain.FirstZ:F4}, {site.Mountain.Step:F4}, {site.Mountain.Side}.0);

        """);

    /// <summary>The picture and each half of it down to one texel, as the card wants them. An odd last row or column joins its neighbour.</summary>
    internal static byte[] Smaller(byte[] full, int width, int height, int channels)
    {
        var made = new List<byte[]> { full };
        for (var (w, h) = (width, height); w > 1 || h > 1;)
        {
            var (from, fw, fh) = (made[^1], w, h);
            (w, h) = (Math.Max(1, w >> 1), Math.Max(1, h >> 1));
            var (tw, to) = (w, new byte[w * h * channels]);
            Parallel.For(0, h, row =>
            {
                var (r0, r1) = ((int)((long)row * fh / Math.Max(1, fh >> 1)), Math.Min(fh - 1, (int)((long)row * fh / Math.Max(1, fh >> 1)) + 1));
                for (var column = 0; column < tw; column++)
                {
                    var c0 = (int)((long)column * fw / tw);
                    var c1 = Math.Min(fw - 1, c0 + 1);
                    for (var k = 0; k < channels; k++)
                        to[(((row * tw) + column) * channels) + k] = (byte)((from[(((r0 * fw) + c0) * channels) + k] + from[(((r0 * fw) + c1) * channels) + k] + from[(((r1 * fw) + c0) * channels) + k] + from[(((r1 * fw) + c1) * channels) + k] + 2) >> 2);
                }
            });
            made.Add(to);
        }

        return [.. made.SelectMany(level => level)];
    }
}

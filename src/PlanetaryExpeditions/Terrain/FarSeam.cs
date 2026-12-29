using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>
/// For the eye only. Two surveys of Hellas disagree where they meet: at the very same points along the western edge of HiRISE,
/// MOLA lies about 43 m higher. Drawn as they are, that is a cliff which is on no ground. This holds the metres to add to the
/// MOLA posts, when drawing and nowhere else, so that the two meet: the measured disagreement at the edge, then the smoothest
/// way down to nothing 10 km out. No HiRISE post moves, and no height that anything measures, stands on or keeps clear of.
/// </summary>
internal static class FarSeam
{
    public const string Folder = "raccord";
    public const float MostMeters = 200;

    // The three grids that reach past HiRISE have one file each, finest first, known by its bytes. They were made for these very grids.

    private static readonly CameraPlaceFile[] Files =
    [
        new("hellas-rubans-a-raccord.f32", 643204, "b7dd29552f7e32d9caeab4088345dc456b61d5e7f293202fa5f36130ecc2d83e"),
        new("hellas-rubans-b-raccord.f32", 1444804, "47ffc0b37c1251839a9ae699a08682e80706af5e922821133ed8e949061048db"),
        new("hellas-rubans-c-raccord.f32", 362404, "3e1ae437cbd84325edec092dee64f62646aa1f8ef8312d0f1da632e503cb2d3a"),
    ];

    /// <summary>The metres to add, one array a grid; nothing when the folder is not there, and then the step is drawn as before.</summary>
    /// <exception cref="InvalidDataException">The folder is there and is not whole, or would move a measured post.</exception>
    public static float[][]? Load(string placeFolder, CameraPlaceProfile place)
    {
        var folder = Path.Combine(placeFolder, Folder);
        if (!Directory.Exists(folder)) return null;
        // Any finer grid stands on HiRISE alone: nothing is added to it.
        var finer = place.Id == CameraPlaceProfile.Hellas.Id ? 0 : place.Id == CameraPlaceProfile.HellasFine.Id ? 1 : throw new InvalidDataException($"there is no far seam for {place.Id}");
        float[][] added = [.. place.Around.Take(finer).Select(g => new float[g.Posts * g.Posts]), .. Files.Select(f => MemoryMarshal.Cast<byte, float>(Known(folder, f)).ToArray())];
        Guard(added, [.. place.Around.Select(g => Known(placeFolder, g.Source))], [.. place.Around.Select(g => (g.Posts, g.PostMeters))]);
        return added;
    }

    /// <summary>Whatever the bytes say of themselves: nothing on a HiRISE post, nothing wild, and one value for a post that two grids share.</summary>
    internal static void Guard(float[][] added, byte[][] sources, (int Posts, double PostMeters)[] grids)
    {
        for (var level = 0; level < grids.Length; level++)
        {
            var (posts, meters) = grids[level];
            if (added[level].Length != posts * posts || sources[level].Length != posts * posts) throw new InvalidDataException("the far seam has another size than its grid");
            for (var i = 0; i < added[level].Length; i++)
            {
                var value = added[level][i];
                if (!(MathF.Abs(value) <= MostMeters)) throw new InvalidDataException("the far seam moves a post too far");
                if (value != 0 && sources[level][i] != 0) throw new InvalidDataException("the far seam moves a measured post");
            }

            if (level == 0) continue;
            var (inner, step) = (grids[level - 1].Posts, (int)(meters / grids[level - 1].PostMeters));
            var (half, middle) = ((inner - 1) / 2 / step, (posts - 1) / 2);
            for (var row = -half; row <= half; row++)
            {
                for (var column = -half; column <= half; column++)
                {
                    var (fine, coarse) = (((((inner - 1) / 2) + (row * step)) * inner) + ((inner - 1) / 2) + (column * step), ((middle + row) * posts) + middle + column);
                    if (added[level - 1][fine] != added[level][coarse]) throw new InvalidDataException("the far seam gives one post two heights");
                }
            }
        }
    }

    private static byte[] Known(string folder, CameraPlaceFile file)
    {
        var bytes = File.ReadAllBytes(Path.Combine(folder, file.Name));
        return bytes.Length == file.Bytes && Convert.ToHexStringLower(SHA256.HashData(bytes)) == file.Sha256 ? bytes : throw new InvalidDataException($"{file.Name} is not the far seam the app knows");
    }
}

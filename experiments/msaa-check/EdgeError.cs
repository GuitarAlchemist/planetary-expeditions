using System.Buffers.Binary;
using System.IO.Compression;

namespace PlanetaryExpeditions.MsaaCheck;

/// <summary>An 8-bit RGB picture. It reads the app's own captures and refuses any other kind of PNG.</summary>
internal sealed record Picture(int Width, int Height, byte[] Rgb)
{
    public static Picture Load(string path)
    {
        if (new FileInfo(path).Length > 64L * 1024 * 1024) throw new InvalidDataException($"{path} exceeds the capture size limit");
        var file = File.ReadAllBytes(path);
        if (file.Length < 33 || !file.AsSpan(0, 8).SequenceEqual<byte>([137, 80, 78, 71, 13, 10, 26, 10])) throw new InvalidDataException($"{path} is not a PNG");
        var (width, height) = (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20)));
        if (width is < 1 or > 16384 || height is < 1 or > 16384 || (long)width * height > 33_554_432 || file[24] != 8 || file[25] != 2 || file[26] != 0 || file[27] != 0 || file[28] != 0) throw new InvalidDataException($"{path} is not an 8-bit RGB capture");

        using var packed = new MemoryStream();
        var ended = false;
        for (var at = 8; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            if (length < 0 || length > file.Length - at - 12) throw new InvalidDataException($"{path} is cut short");
            var type = file.AsSpan(at + 4, 4);
            var body = file.AsSpan(at + 4, 4 + length);
            if (Crc(body) != BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at + 8 + length, 4)))
                throw new InvalidDataException($"{path} has a corrupt PNG chunk");
            if (at == 8 && (!type.SequenceEqual("IHDR"u8) || length != 13)) throw new InvalidDataException($"{path} has no valid header");
            if (type.SequenceEqual("IDAT"u8)) packed.Write(file, at + 8, length);
            at += length + 12;
            if (type.SequenceEqual("IEND"u8))
            {
                if (length != 0 || at != file.Length) throw new InvalidDataException($"{path} has a bad PNG end");
                ended = true;
                break;
            }
        }
        if (!ended || packed.Length == 0) throw new InvalidDataException($"{path} lacks complete PNG data/end");

        packed.Position = 0;
        var rgb = new byte[checked(width * height * 3)];
        using var rows = new ZLibStream(packed, CompressionMode.Decompress);
        for (var y = 0; y < height; y++)
        {
            if (rows.ReadByte() != 0) throw new InvalidDataException($"{path} has filtered or missing rows, which the app never writes");
            rows.ReadExactly(rgb, y * width * 3, width * 3);
        }

        if (rows.ReadByte() != -1) throw new InvalidDataException($"{path} has extra decompressed data");
        return new(width, height, rgb);
    }

    // Standard PNG CRC32. A table avoids re-running the bit loop over large capture files.
    private static readonly uint[] CrcTable = [.. Enumerable.Range(0,256).Select(i => {
        uint c=(uint)i;
        for(var b=0;b<8;b++) c=(c&1)!=0 ? 0xEDB88320u^(c>>1) : c>>1;
        return c;
    })];
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c=0xFFFFFFFFu;
        foreach(var value in data) c=CrcTable[(c^value)&255]^(c>>8);
        return ~c;
    }
}

/// <summary>How far a picture is from the same view drawn larger and averaged down, in 0 to 255 levels.</summary>
/// <param name="Edges">Pixels that hold an edge in the larger picture. The pictures compared do not choose them.</param>
internal readonly record struct EdgeError(int Edges, double AtEdges, double Elsewhere)
{
    /// <summary>Contrast inside one pixel of the larger picture that makes it an edge, painted or not.</summary>
    private const int EdgeContrast = 24;

    private static readonly double[] Linear = [.. Enumerable.Range(0, 256).Select(level => level / 255.0).Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4))];

    public static EdgeError Of(Picture picture, Picture larger)
    {
        var factor = larger.Width / picture.Width;
        if (factor < 2 || larger.Width != picture.Width * factor || larger.Height != picture.Height * factor)
            throw new InvalidDataException($"{larger.Width}x{larger.Height} is not {picture.Width}x{picture.Height} two or more whole times over");

        var edges = 0;
        double atEdges = 0, elsewhere = 0;
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                double red = 0, green = 0, blue = 0;
                int darkest = 255, lightest = 0;
                for (var row = 0; row < factor; row++)
                {
                    var from = (((((y * factor) + row) * larger.Width) + (x * factor)) * 3);
                    for (var column = 0; column < factor; column++, from += 3)
                    {
                        int r = larger.Rgb[from], g = larger.Rgb[from + 1], b = larger.Rgb[from + 2];
                        (red, green, blue) = (red + Linear[r], green + Linear[g], blue + Linear[b]);
                        var tone = ((r * 2) + (g * 5) + b) / 8;
                        (darkest, lightest) = (Math.Min(darkest, tone), Math.Max(lightest, tone));
                    }
                }

                var at = ((y * picture.Width) + x) * 3;
                var samples = factor * factor;
                var error = Square(picture.Rgb[at] - Level(red / samples)) + Square(picture.Rgb[at + 1] - Level(green / samples)) + Square(picture.Rgb[at + 2] - Level(blue / samples));
                if (lightest - darkest >= EdgeContrast)
                {
                    edges++;
                    atEdges += error;
                }
                else
                {
                    elsewhere += error;
                }
            }
        }

        var others = (picture.Width * picture.Height) - edges;
        return new(edges, edges == 0 ? 0 : Math.Sqrt(atEdges / (3.0 * edges)), others == 0 ? 0 : Math.Sqrt(elsewhere / (3.0 * others)));
    }

    /// <summary>Light is averaged as light, as the GPU averages the samples of an sRGB image.</summary>
    internal static byte Average(byte a, byte b) => (byte)Math.Round(Level((Linear[a] + Linear[b]) / 2));

    private static double Level(double light) => 255 * (light <= 0.0031308 ? light * 12.92 : (1.055 * Math.Pow(light, 1 / 2.4)) - 0.055);

    private static double Square(double x) => x * x;
}

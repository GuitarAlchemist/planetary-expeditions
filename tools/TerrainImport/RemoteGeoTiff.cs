using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;

namespace PlanetaryExpeditions.TerrainImport;

/// <summary>
/// Reads parts of one uncompressed float GeoTIFF over HTTP, without downloading the file (1.8 GB for this mosaic).
/// It supports the layout this mosaic has and refuses any other.
/// </summary>
internal sealed class RemoteGeoTiff
{
    private readonly HttpClient _http;
    private readonly string _url;
    private readonly long _pixels;

    private RemoteGeoTiff(HttpClient http, string url, long pixels, MapGrid grid, float noData) =>
        (_http, _url, _pixels, Grid, NoData) = (http, url, pixels, grid, noData);

    public MapGrid Grid { get; }

    public float NoData { get; }

    public static async Task<RemoteGeoTiff> OpenAsync(HttpClient http, string url)
    {
        var header = await ReadBytesAsync(http, url, 0, 8);
        Require(header.AsSpan(0, 4).SequenceEqual("II*\0"u8), "not a little-endian classic TIFF");
        var directory = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(await ReadBytesAsync(http, url, directory, 2));
        var entries = await ReadBytesAsync(http, url, directory + 2, count * 12);

        // Values of a tag, as numbers. Only the first and last of a long list are needed: see the strip check.
        async Task<double[]> TagAsync(int tag)
        {
            for (var at = 0; at < entries.Length; at += 12)
            {
                if (BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan(at)) != tag)
                {
                    continue;
                }

                var type = BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan(at + 2));
                var length = BinaryPrimitives.ReadInt32LittleEndian(entries.AsSpan(at + 4));
                var size = type switch { 2 => 1, 3 => 2, 4 => 4, 12 => 8, _ => throw new NotSupportedException($"TIFF tag {tag} has type {type}") };
                var bytes = length * size <= 4
                    ? entries.AsMemory(at + 8, length * size)
                    : await ReadBytesAsync(http, url, BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan(at + 8)), length * size);
                return [.. Enumerable.Range(0, length).Select(i => type switch
                {
                    2 => bytes.Span[i],
                    3 => BinaryPrimitives.ReadUInt16LittleEndian(bytes.Span[(i * 2)..]),
                    4 => BinaryPrimitives.ReadUInt32LittleEndian(bytes.Span[(i * 4)..]),
                    _ => BinaryPrimitives.ReadDoubleLittleEndian(bytes.Span[(i * 8)..]),
                })];
            }

            throw new InvalidDataException($"TIFF tag {tag} is missing");
        }

        var columns = (int)(await TagAsync(256))[0];
        var rows = (int)(await TagAsync(257))[0];
        Require((await TagAsync(258))[0] == 32 && (await TagAsync(339))[0] == 3, "samples are not 32-bit floats");
        Require((await TagAsync(259))[0] == 1 && (await TagAsync(277))[0] == 1, "not one uncompressed band");

        var strips = await TagAsync(273);
        var rowBytes = columns * 4L;
        Require(strips.Length == rows && strips.Select((offset, i) => offset == strips[0] + (i * rowBytes)).All(ok => ok), "rows are not stored one after another");

        // GeoTIFF: the corner of the first pixel, the pixel size, and the projection keys with their parameters.
        var scale = await TagAsync(33550);
        var tie = await TagAsync(33922);
        Require(scale[0] == scale[1] && tie[0] == 0 && tie[1] == 0, "pixels are not square or not tied at the first corner");
        var keys = await TagAsync(34735);
        var parameters = await TagAsync(34736);
        double Key(int id)
        {
            for (var at = 4; at < keys.Length; at += 4)
            {
                if (keys[at] == id)
                {
                    return keys[at + 1] == 34736 ? parameters[(int)keys[at + 3]] : keys[at + 3];
                }
            }

            throw new InvalidDataException($"GeoTIFF key {id} is missing");
        }

        Require(Key(1025) == 1, "elevations are not given per pixel area");
        Require(Key(3075) == 17, "the projection is not equirectangular");
        Require(Key(3078) == 0 && Key(3088) == 0 && Key(3089) == 0 && Key(3082) == 0 && Key(3083) == 0, "the projection is not centred on the equator and prime meridian");
        Require(Key(2057) == Key(2058), "the body is not a sphere");

        var noData = float.Parse(string.Concat((await TagAsync(42113)).Select(c => (char)c)).TrimEnd('\0', ' '), System.Globalization.CultureInfo.InvariantCulture);
        return new RemoteGeoTiff(http, url, (long)strips[0], new MapGrid(Key(2057), scale[0], tie[3], tie[4], columns, rows), noData);
    }

    /// <summary>Reads a window row by row, from its north-west corner. It must lie inside the mosaic.</summary>
    public async Task<float[]> ReadAsync(int column, int row, int columns, int rows)
    {
        var window = new float[columns * rows];
        await Parallel.ForEachAsync(Enumerable.Range(0, rows), new ParallelOptions { MaxDegreeOfParallelism = 16 }, async (i, _) =>
        {
            var offset = _pixels + ((((long)(row + i) * Grid.Columns) + column) * 4);
            var bytes = await ReadBytesAsync(_http, _url, offset, columns * 4);
            MemoryMarshal.Cast<byte, float>(bytes).CopyTo(window.AsSpan(i * columns));
        });
        return window;
    }

    private static async Task<byte[]> ReadBytesAsync(HttpClient http, string url, long offset, int count)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(offset, offset + count - 1);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Require(response.StatusCode == HttpStatusCode.PartialContent, $"the server answered {(int)response.StatusCode} instead of a partial file");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Require(bytes.Length == count, "the server sent a truncated part");
        return bytes;
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition)
        {
            throw new InvalidDataException($"Unsupported terrain file: {problem}");
        }
    }
}

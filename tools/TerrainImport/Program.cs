// Imports a small elevation tile around the landing reference in scenes/mars/jezero/scene.json, after checking that the
// mosaic covers it and that its axes are read the right way round.
// Usage: dotnet run --project tools/TerrainImport [-- --lat DEG --lon DEG] [--size PIXELS] [--neighbor SIDE]
// With --neighbor north, south, east or west it imports the tile on that side of the landing tile instead, in the same
// local frame. The two tiles share one row or column of samples.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions.TerrainImport;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = FindRoot();
var sceneDirectory = Path.Combine(root, "scenes", "mars", "jezero");
using var scene = JsonDocument.Parse(File.ReadAllText(Path.Combine(sceneDirectory, "scene.json")));
var reference = scene.RootElement.GetProperty("landingReference");
var source = scene.RootElement.GetProperty("sources").GetProperty("terrainCandidate");

var latitude = reference.GetProperty("latitudeDeg").GetDouble();
var longitude = reference.GetProperty("longitudeDegEast").GetDouble();
var size = 512;
string? side = null;
for (var i = 0; i < args.Length; i += 2)
{
    var value = i + 1 < args.Length && double.TryParse(args[i + 1], out var number) ? number : double.NaN;
    switch (args[i])
    {
        case "--lat" when double.IsFinite(value): latitude = value; break;
        case "--lon" when double.IsFinite(value): longitude = value; break;
        case "--size" when value is >= 16 and <= 4096: size = (int)value; break;
        case "--neighbor" when i + 1 < args.Length && args[i + 1] is ("north" or "south" or "east" or "west"): side = args[i + 1]; break;
        default: return Reject($"bad argument {args[i]}. Usage: [--lat DEG --lon DEG] [--size 16..4096] [--neighbor north|south|east|west]");
    }
}

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
var productId = source.GetProperty("productId").GetString()!;
var url = source.GetProperty("download").GetString()!;
var mosaic = await RemoteGeoTiff.OpenAsync(http, url);
var grid = mosaic.Grid;
Console.WriteLine($"PRODUCT {productId}: {grid.Columns} x {grid.Rows} px of {grid.PixelSize} m, sphere radius {grid.Radius} m");

// Coverage: the anchor inside the grid, on measured ground, with the whole tile around it.
var (anchorColumn, anchorRow) = grid.ToPixel(latitude, longitude);
if (!grid.Contains(anchorColumn, anchorRow))
{
    return Reject($"{latitude}, {longitude} is outside the mosaic (column {anchorColumn:F0}, row {anchorRow:F0})");
}

var west = (int)anchorColumn - (size / 2);
var north = (int)anchorRow - (size / 2);
west += side switch { "east" => size - 1, "west" => 1 - size, _ => 0 };
north += side switch { "south" => size - 1, "north" => 1 - size, _ => 0 };
if (west < 0 || north < 0 || west + size > grid.Columns || north + size > grid.Rows)
{
    return Reject($"a {size} px tile around {latitude}, {longitude} crosses the mosaic's edge");
}

var anchorHeight = (await mosaic.ReadAsync((int)anchorColumn, (int)anchorRow, 1, 1))[0];
if (anchorHeight == mosaic.NoData)
{
    return Reject($"{latitude}, {longitude} falls on a no-data pixel: choose another product");
}

Console.WriteLine($"ANCHOR {latitude}, {longitude}: column {anchorColumn:F1}, row {anchorRow:F1}, elevation {anchorHeight:F2} m");

// Axes: NASA's own rover positions and elevations must match as read, and stop matching when an axis is wrong.
using var control = JsonDocument.Parse(File.ReadAllText(Path.Combine(sceneDirectory, "control-points.json")));
var points = control.RootElement.GetProperty("points").EnumerateArray()
    .Select(p => (Latitude: p.GetProperty("latitudeDeg").GetDouble(), Longitude: p.GetProperty("longitudeDegEast").GetDouble(), Elevation: p.GetProperty("elevationMeters").GetDouble()))
    .ToArray();
var asRead = await MedianErrorAsync((column, row) => (column, row));
var swapped = await MedianErrorAsync((column, row) => (row, column));
var flipped = await MedianErrorAsync((column, row) => (column, grid.Rows - row));
Console.WriteLine($"AXES median difference from {points.Length} NASA rover points: {asRead:F2} m as read, {swapped:F2} m with axes swapped, {flipped:F2} m with north and south flipped");
if (!(asRead < 0.5 && swapped > 5 && flipped > 5))
{
    return Reject("the elevations do not confirm the axes");
}

// Local frame: every tile corner must survive the trip to local metres and back.
var frame = new LocalFrame(grid.Radius, latitude, longitude);
var worst = 0.0;
foreach (var (column, row) in new[] { (west, north), (west + size, north), (west, north + size), (west + size, north + size) })
{
    var corner = grid.ToGeographic(column, row);
    var local = frame.ToLocal(corner.Latitude, corner.Longitude);
    var back = frame.ToGeographic(local.East, local.North);
    var pixel = grid.ToPixel(back.Latitude, back.Longitude);
    worst = Math.Max(worst, Math.Max(Math.Abs(pixel.Column - column), Math.Abs(pixel.Row - row)));
}

if (worst > 1e-3)
{
    return Reject($"the local frame loses {worst} px on a round trip");
}

// The centre of the tile's first pixel, then the steps to the next column (east) and the next row (south).
var origin = ToLocal(west + 0.5, north + 0.5);
var nextColumn = ToLocal(west + 1.5, north + 0.5);
var nextRow = ToLocal(west + 0.5, north + 1.5);
var eastStep = nextColumn.East - origin.East;
var northStep = nextRow.North - origin.North;
Console.WriteLine($"FRAME round trip within {worst:E1} px; one column is {eastStep:F4} m east, one row is {northStep:F4} m north");

var heights = await mosaic.ReadAsync(west, north, size, size);
var missing = heights.Count(h => h == mosaic.NoData);
var measured = heights.Where(h => h != mosaic.NoData).ToArray();
if (measured.Length == 0)
{
    return Reject("the tile has no measured ground");
}

Console.WriteLine($"TILE {size} x {size} px from column {west}, row {north}, {size * eastStep:F0} x {size * -northStep:F0} m, {missing} no-data pixels, elevation {measured.Min():F2} to {measured.Max():F2} m");

if (args.Contains("--lat") || args.Contains("--lon"))
{
    Console.WriteLine("CHECKED only: this is not the landing reference, so nothing was written");
    return 0;
}

// Raw source samples, not resampled, with what is needed to place and cite them.
var output = Path.Combine(root, "data", "cache", side is null ? "jezero-landing" : $"jezero-landing-{side}");
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
var bytes = MemoryMarshal.AsBytes(heights.AsSpan()).ToArray();
File.WriteAllBytes(output + ".f32", bytes);
File.WriteAllText(output + ".json", JsonSerializer.Serialize(new
{
    format = "little-endian float32, row by row from the north-west",
    sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
    columns = size,
    rows = size,
    noData = mosaic.NoData,
    noDataPixels = missing,
    source = new { productId, doi = source.GetProperty("doi").GetString(), url, firstColumn = west, firstRow = north },
    anchor = new { latitudeDeg = latitude, longitudeDegEast = longitude, elevationMeters = anchorHeight },
    localFrame = new { firstPixelEast = origin.East, firstPixelNorth = origin.North, eastPerColumn = eastStep, northPerRow = northStep, up = "elevation - anchor.elevationMeters" },
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"WROTE {output}.f32 and .json");
return 0;

(double East, double North) ToLocal(double column, double row)
{
    var (pixelLatitude, pixelLongitude) = grid.ToGeographic(column, row);
    return frame.ToLocal(pixelLatitude, pixelLongitude);
}

async Task<double> MedianErrorAsync(Func<double, double, (double Column, double Row)> misread)
{
    var errors = await Task.WhenAll(points.Select(async point =>
    {
        var (column, row) = grid.ToPixel(point.Latitude, point.Longitude);
        (column, row) = misread(column, row);
        if (!grid.Contains(column, row))
        {
            return double.PositiveInfinity;
        }

        var height = (await mosaic.ReadAsync((int)column, (int)row, 1, 1))[0];
        return height == mosaic.NoData ? double.PositiveInfinity : Math.Abs(height - point.Elevation);
    }));
    Array.Sort(errors);
    return errors[errors.Length / 2];
}

static int Reject(string reason)
{
    Console.Error.WriteLine($"REJECTED {reason}");
    return 2;
}

static string FindRoot()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, "scenes", "mars", "jezero", "scene.json")))
        {
            return directory.FullName;
        }
    }

    throw new DirectoryNotFoundException("Run this inside the Planetary Expeditions repository");
}

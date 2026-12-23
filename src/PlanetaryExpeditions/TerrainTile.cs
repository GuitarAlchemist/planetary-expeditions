using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>
/// The elevation tile written by tools/TerrainImport, at its measured shape: no resampling, no vertical exaggeration.
/// East, north and up are metres from the landing reference. Colour, sky and sun are not measured.
/// </summary>
internal sealed class TerrainTile
{
    private static readonly JsonSerializerOptions Names = new(JsonSerializerDefaults.Web);

    private readonly Description _tile;
    private readonly float[] _elevations;

    // The tile along one edge, if joined, and the place of its first sample in this tile's grid.
    private readonly TerrainTile? _neighbor;
    private readonly int _neighborColumn;
    private readonly int _neighborRow;

    private TerrainTile(Description tile, float[] elevations, TerrainTile? neighbor = null, int neighborColumn = 0, int neighborRow = 0) =>
        (_tile, _elevations, _neighbor, _neighborColumn, _neighborRow) = (tile, elevations, neighbor, neighborColumn, neighborRow);

    /// <summary>Reads the tile's description and its samples, which must be the ones it was written with.</summary>
    public static TerrainTile Load(string descriptionPath)
    {
        var tile = JsonSerializer.Deserialize<Description>(File.ReadAllText(descriptionPath), Names);
        if (tile is not { Columns: > 1, Rows: > 1, Anchor: not null, LocalFrame: { EastPerColumn: > 0, NorthPerRow: < 0 } })
        {
            throw new InvalidDataException("not a terrain tile description");
        }

        var bytes = File.ReadAllBytes(Path.ChangeExtension(descriptionPath, ".f32"));
        if (bytes.Length != tile.Columns * tile.Rows * sizeof(float) || Convert.ToHexStringLower(SHA256.HashData(bytes)) != tile.Sha256)
        {
            throw new InvalidDataException("the samples do not match their description; import the tile again");
        }

        var elevations = MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        if (!elevations.All(float.IsFinite))
        {
            throw new InvalidDataException("some samples are not numbers");
        }

        return new TerrainTile(tile, elevations);
    }

    /// <summary>
    /// This tile with another along one edge, where both must hold the same samples. This tile is not changed. Every
    /// place is still worked out on its grid, so the shared edge gets the same coordinates from both sides.
    /// </summary>
    public TerrainTile JoinedTo(TerrainTile neighbor)
    {
        var (mine, other) = (_tile, neighbor._tile);
        if (mine.Source is null || mine.Source.ProductId != other.Source?.ProductId || mine.NoData != other.NoData)
        {
            throw new InvalidDataException("it does not come from the same elevation model");
        }

        var column = other.Source.FirstColumn - mine.Source.FirstColumn;
        var row = other.Source.FirstRow - mine.Source.FirstRow;
        if (mine.Columns != other.Columns || mine.Rows != other.Rows
            || !((Math.Abs(column) == mine.Columns - 1 && row == 0) || (Math.Abs(row) == mine.Rows - 1 && column == 0)))
        {
            throw new InvalidDataException("it does not share a whole edge with the loaded tile");
        }

        const double tolerance = 0.001; // metres
        if (mine.Anchor != other.Anchor
            || Math.Abs(mine.LocalFrame.FirstPixelEast + (column * mine.LocalFrame.EastPerColumn) - other.LocalFrame.FirstPixelEast) > tolerance
            || Math.Abs(mine.LocalFrame.FirstPixelNorth + (row * mine.LocalFrame.NorthPerRow) - other.LocalFrame.FirstPixelNorth) > tolerance
            || Math.Abs(mine.LocalFrame.EastPerColumn - other.LocalFrame.EastPerColumn) * mine.Columns > tolerance
            || Math.Abs(mine.LocalFrame.NorthPerRow - other.LocalFrame.NorthPerRow) * mine.Rows > tolerance)
        {
            throw new InvalidDataException("it is not in the loaded tile's local frame");
        }

        for (var r = Math.Max(0, row); r < Math.Min(mine.Rows, row + mine.Rows); r++)
        {
            for (var c = Math.Max(0, column); c < Math.Min(mine.Columns, column + mine.Columns); c++)
            {
                if (_elevations[(r * mine.Columns) + c] != neighbor._elevations[((r - row) * mine.Columns) + c - column])
                {
                    throw new InvalidDataException("its edge does not match the loaded tile's");
                }
            }
        }

        return new TerrainTile(mine, _elevations, neighbor, column, row);
    }

    /// <summary>The loaded tile's stage, over both tiles. The view it opens on stays the same.</summary>
    public Stage Extend(Stage stage) => stage with { ViewDistance = 1200, BuildMesh = BuildMesh, Ground = Height };

    /// <summary>
    /// The neighbor's ground. It repeats the loaded tile's last strip, whose slopes were taken from one side. Drawn
    /// first, the repeated strip wins at equal depth, so the light has no seam and the loaded mesh stays as it is.
    /// </summary>
    public Vertex[] BuildNeighborMesh()
    {
        var mesh = new List<Vertex>(_tile.Columns * _tile.Rows * 6);
        AddGround(
            mesh,
            _neighborColumn - (_neighborColumn > 0 ? 1 : 0),
            _neighborColumn + _tile.Columns - 1 + (_neighborColumn < 0 ? 1 : 0),
            _neighborRow - (_neighborRow > 0 ? 1 : 0),
            _neighborRow + _tile.Rows - 1 + (_neighborRow < 0 ? 1 : 0));
        if (mesh.Count == 0)
            throw new InvalidDataException("the neighbor has no drawable terrain");
        return [.. mesh];
    }

    /// <summary>A view from standing height, 18 m from the landing reference, looking south-south-west across it.</summary>
    public Stage GroundLevelStage()
    {
        const float distance = 18;
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(195));
        var (east, north) = (-sin * distance, -cos * distance);
        var eyeGround = Height(east, north) ?? throw new InvalidDataException("the tile has no ground under the camera");
        var markerGround = Height(0, 0) ?? throw new InvalidDataException("the tile has no ground at the landing reference");
        return new Stage(
            "Planetary Expeditions - Jezero, HiRISE terrain",
            Eye: World(east, north, eyeGround + WalkCamera.EyeHeight),
            Target: World(0, 0, markerGround + 1.5f),
            ViewDistance: 1000,
            ShadowCenter: World(0, 0, markerGround),
            ShadowRadius: 60,
            BuildMesh,
            Height,
            Gravity: 3.73f);
    }

    private StageMesh BuildMesh(LandingMarker marker)
    {
        var mesh = new List<Vertex>((_tile.Columns - 1) * (_tile.Rows - 1) * 6);
        AddGround(mesh, 0, _tile.Columns - 1, 0, _tile.Rows - 1);

        // Exhibits and celestial destinations use their own HUD, not the terrain diagnostic labels.
        var showDiagnosticLabels = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS")) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE"));
        if (showDiagnosticLabels && Height((float)marker.East, (float)marker.North) is { } ground)
        {
            AddMarkerPost(mesh, marker, ground);
        }
        else
        {
            Console.WriteLine("MARKER not shown: the tile has no ground there");
        }

        var firstRockVertex = mesh.Count;
        ForegroundRocks.AddTo(mesh, Height);
        var rayExport = Environment.GetEnvironmentVariable("PLANETARY_ROCK_RAY_EXPORT");
        if (!string.IsNullOrWhiteSpace(rayExport))
            RockRayExport.Write(rayExport, mesh, firstRockVertex, Height);
        (List<Vertex> Mesh, List<LodStone> Stones)? finer = PebbleLod.Enabled ? ([], []) : null;
        if (PebbleLayout.Enabled)
        {
            ClusteredRocks.AddReliefPebbles(mesh, DrawnHeight, PebbleShapes.Chosen, stocky: PebbleLayout.Stocky, finer: finer);
        }

        if (showDiagnosticLabels)
        {
            AddLabel(mesh, "JEZERO HIRISE TERRAIN", row: 0);
            AddLabel(mesh, "POST AT LANDING SITE", row: 1);
            AddLabel(mesh, "COLOR SKY SUN ASSUMED", row: 2);
        }

        if (finer is { } fine)
        {
            // Behind everything else: a frame that refines nothing draws the mesh above, and only that.
            Console.WriteLine($"PEBBLE LOD: {fine.Stones.Count} blocks with {PebbleLod.Levels} finer levels, {fine.Mesh.Count / 3} triangles in store; at most {PebbleLod.TriangleBudget} more drawn per frame.");
            return StageMesh.WithFiner(mesh, fine.Mesh, fine.Stones, PebbleLod.FixedLevel);
        }
        return new([.. mesh]);
    }

    /// <summary>
    /// Distant scenery from a coarse tile such as tools/CtxImport writes: one sample in <paramref name="stride"/> each
    /// way, with a hole wherever one of a cell's four corners has no data, so nothing is filled in. It is never part of
    /// a stage's ground: the camera does not walk on it.
    /// </summary>
    public Vertex[] BuildDistantMesh(int stride)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, 1);
        var mesh = new List<Vertex>();
        for (var row = 0; row + stride < _tile.Rows; row += stride)
        {
            for (var column = 0; column + stride < _tile.Columns; column += stride)
            {
                if (Corner(column, row) is { } a && Corner(column + stride, row) is { } b && Corner(column + stride, row + stride) is { } c && Corner(column, row + stride) is { } d)
                {
                    AddQuad(mesh, a, b, c, d);
                }
            }
        }

        if (mesh.Count == 0)
            throw new InvalidDataException("the distant tile has no drawable terrain");
        return [.. mesh];
    }

    /// <summary>The ground between some samples, with a hole wherever one of the four corners has no data.</summary>
    private void AddGround(List<Vertex> mesh, int firstColumn, int lastColumn, int firstRow, int lastRow)
    {
        for (var row = firstRow; row < lastRow; row++)
        {
            for (var column = firstColumn; column < lastColumn; column++)
            {
                if (Corner(column, row) is { } a && Corner(column + 1, row) is { } b && Corner(column + 1, row + 1) is { } c && Corner(column, row + 1) is { } d)
                {
                    AddQuad(mesh, a, b, c, d);
                }
            }
        }
    }

    /// <summary>The ground's height above the landing reference, between the four samples around a point.</summary>
    private float? Height(float east, float north)
    {
        var column = (east - _tile.LocalFrame.FirstPixelEast) / _tile.LocalFrame.EastPerColumn;
        var row = (north - _tile.LocalFrame.FirstPixelNorth) / _tile.LocalFrame.NorthPerRow;
        var (c, r) = ((int)Math.Floor(column), (int)Math.Floor(row));
        if (Up(c, r) is not { } a || Up(c + 1, r) is not { } b || Up(c, r + 1) is not { } d || Up(c + 1, r + 1) is not { } e)
        {
            return null;
        }

        var (x, y) = ((float)(column - c), (float)(row - r));
        return float.Lerp(float.Lerp(a, b, x), float.Lerp(d, e, x), y);
    }

    /// <summary>
    /// The height of the two triangles AddGround draws between four samples. It can differ from Height by millimetres
    /// to centimetres, enough to float or bury a pebble.
    /// </summary>
    private float? DrawnHeight(float east, float north)
    {
        var column = (east - _tile.LocalFrame.FirstPixelEast) / _tile.LocalFrame.EastPerColumn;
        var row = (north - _tile.LocalFrame.FirstPixelNorth) / _tile.LocalFrame.NorthPerRow;
        var (c, r) = ((int)Math.Floor(column), (int)Math.Floor(row));
        if (Up(c, r) is not { } a || Up(c + 1, r) is not { } b || Up(c + 1, r + 1) is not { } d || Up(c, r + 1) is not { } e)
        {
            return null;
        }

        var (x, y) = ((float)(column - c), (float)(row - r));
        return x >= y ? a + ((b - a) * x) + ((d - b) * y) : a + ((d - e) * x) + ((e - a) * y);
    }

    private Vertex? Corner(int column, int row)
    {
        if (Up(column, row) is not { } up)
        {
            return null;
        }

        // At the tile's edge the slope is taken from one side.
        var west = Up(column - 1, row) ?? up;
        var east = Up(column + 1, row) ?? up;
        var north = Up(column, row - 1) ?? up;
        var south = Up(column, row + 1) ?? up;
        var slopeEast = (east - west) / (2 * _tile.LocalFrame.EastPerColumn);
        var slopeNorth = (north - south) / (2 * -_tile.LocalFrame.NorthPerRow);
        return new Vertex(
            World((float)(_tile.LocalFrame.FirstPixelEast + (column * _tile.LocalFrame.EastPerColumn)), (float)(_tile.LocalFrame.FirstPixelNorth + (row * _tile.LocalFrame.NorthPerRow)), up),
            Vector3.Normalize(World((float)-slopeEast, (float)-slopeNorth, 1)),
            new Vector3(0.42f, 0.22f, 0.13f));
    }

    private float? Up(int column, int row)
    {
        if (column < 0 || column >= _tile.Columns || row < 0 || row >= _tile.Rows)
        {
            return _neighbor?.Up(column - _neighborColumn, row - _neighborRow);
        }

        var elevation = _elevations[(row * _tile.Columns) + column];
        return elevation == _tile.NoData ? null : elevation - _tile.Anchor.ElevationMeters;
    }

    private sealed record Description(int Columns, int Rows, float NoData, string Sha256, Source? Source, Anchor Anchor, Frame LocalFrame);

    private sealed record Source(string ProductId, int FirstColumn, int FirstRow);

    private sealed record Anchor(double LatitudeDeg, double LongitudeDegEast, float ElevationMeters);

    private sealed record Frame(double FirstPixelEast, double FirstPixelNorth, double EastPerColumn, double NorthPerRow);
}

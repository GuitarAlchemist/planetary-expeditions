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

    internal string SamplesSha256 => _tile.Sha256;
    public MarsLocation GeographicAnchor => new(_tile.Anchor.LatitudeDeg, _tile.Anchor.LongitudeDegEast);
    // Narrow opt-in capture domain: actual native 1 m Jezero landing product and anchor.
    internal bool IsNativeJezeroLandingTile =>_tile.Source?.ProductId=="JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40"
        &&_tile.VisualOnly is null&&Math.Abs(_tile.Anchor.LatitudeDeg-18.4447)<1e-7
        &&Math.Abs(_tile.Anchor.LongitudeDegEast-77.4508)<1e-7
        &&Math.Abs(_tile.LocalFrame.EastPerColumn-.9486294659548378)<.001
        &&Math.Abs(_tile.LocalFrame.NorthPerRow+1)<.001;

    /// <summary>
    /// The very tile the app opens on: all that is read of its description, to the last digit, and its samples. Another tile with an anchor
    /// of its own is not Jezero, and neither is this one with another mark for missing samples, which would open holes in it, or cut elsewhere.
    /// </summary>
    internal bool IsJezeroLanding => _tile == JezeroLanding;

    private static readonly Description JezeroLanding = new(512, 512, -3.4028227E+38f, "5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802",
        new("JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40", 13250, 13057), new(18.4447, 77.4508, -2569.8335f),
        new(-243.07960138455172, 256.4865918738095, .9486294659548378, -1.0000000000984528));

    /// <summary>Reads the tile's description and its samples, which must be the ones it was written with.</summary>
    public static TerrainTile Load(string descriptionPath) => Load(JsonSerializer.Deserialize<Description>(File.ReadAllText(descriptionPath), Names), () => File.ReadAllBytes(Path.ChangeExtension(descriptionPath, ".f32")));

    /// <summary>The same from bytes that somebody has already checked, so that nothing is read twice.</summary>
    public static TerrainTile Load(byte[] description, byte[] samples) => Load(JsonSerializer.Deserialize<Description>(description, Names), () => samples);

    private static TerrainTile Load(Description? tile, Func<byte[]> samples)
    {
        if (tile is not { Columns: > 1, Rows: > 1, Anchor: not null, LocalFrame: { EastPerColumn: > 0, NorthPerRow: < 0 } })
        {
            throw new InvalidDataException("not a terrain tile description");
        }

        var bytes = samples();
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
    public Stage Extend(Stage stage,bool allowCloseRockDetail = true) => stage with { ViewDistance = 1200, BuildMesh = marker=>BuildMesh(marker,allowCloseRockDetail), Ground = Height };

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
    public Stage GroundLevelStage(bool allowCloseRockDetail = true)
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
            marker => BuildMesh(marker,allowCloseRockDetail),
            Height,
            Gravity: 3.73f);
    }

    /// <summary>The center of the extracted native patch is the surveyed stop;
    /// its provisional horizon bearing comes from the documented Sol 4 candidate.</summary>
    internal Stage RidgePatchStage(int? rockSeed = null) => RidgePatchStage(
        (float)(_tile.LocalFrame.FirstPixelEast + (_tile.Columns - 1) * _tile.LocalFrame.EastPerColumn / 2),
        (float)(_tile.LocalFrame.FirstPixelNorth + (_tile.Rows - 1) * _tile.LocalFrame.NorthPerRow / 2),
        228.2f, rockSeed);

    /// <summary>A native-resolution CTX walking patch. No distant-grid blending,
    /// rover or flight. Optional procedural stones are visual-only; collision follows the native triangles.</summary>
    internal Stage RidgePatchStage(float east, float north, float bearingDegrees, int? rockSeed = null)
    {
        if (_tile.VisualOnly is not null || _tile.Source?.ProductId !=
            "JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0"
            || _tile.Columns > 128 || _tile.Rows > 128 ||
            Math.Abs(_tile.LocalFrame.EastPerColumn - 20 * Math.Cos(double.DegreesToRadians(_tile.Anchor.LatitudeDeg))) > 0.001 ||
            Math.Abs(_tile.LocalFrame.NorthPerRow + 20) > 0.001 ||
            !float.IsFinite(east) || !float.IsFinite(north) || !float.IsFinite(bearingDegrees))
            throw new InvalidDataException("a small, native CTX patch is required; distant scenery is not playable");
        var height = DrawnHeight(east, north) ?? throw new InvalidDataException("ridge pad has no native support");
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(bearingDegrees));
        var eye = World(east, north, height + WalkCamera.EyeHeight);
        return new Stage("Planetary Expeditions - provisional CTX ridge vicinity (20 m posts)",
            Eye: eye, Target: eye + World(sin, cos, 0), ViewDistance: 1000,
            ShadowCenter: World(east, north, height), ShadowRadius: 60,
            BuildMesh: _ => BuildRidgeGround(new(east, north), new(sin, cos), rockSeed), Ground: DrawnHeight,
            Gravity: 3.73f);
    }

    private StageMesh BuildRidgeGround(Vector2 origin, Vector2 forward, int? rockSeed)
    {
        var mesh = new List<Vertex>((_tile.Columns - 1) * (_tile.Rows - 1) * 6);
        AddGround(mesh, 0, _tile.Columns - 1, 0, _tile.Rows - 1);
        if (mesh.Count == 0) throw new InvalidDataException("ridge patch has no native cells");
        if (rockSeed is { } seed)
        {
            var before = mesh.Count;
            var count = ForegroundRocks.AddRidgeStudy(mesh, DrawnHeight, origin, forward, seed);
            Console.WriteLine($"RIDGE scale study: seed {seed}, {count} procedural rocks, {(mesh.Count - before) / 3} triangles; unmapped, no collision.");
        }
        return new StageMesh([.. mesh]);
    }

    /// <summary>Native CTX scenery surrounding a playable ridge patch. Excludes the patch's
    /// cells entirely; shares only measured boundary posts, never contributes collision.</summary>
    internal Vertex[] BuildRidgeContext(TerrainTile patch)
    {
        var (outer, inner) = (_tile, patch._tile);
        if (outer.VisualOnly is null || inner.VisualOnly is not null ||
            outer.Source is not { Sha256: not null } source || inner.Source is not { } pad ||
            source.ProductId != pad.ProductId || source.Sha256 != pad.Sha256 ||
            outer.NoData != inner.NoData || outer.Anchor != inner.Anchor ||
            outer.Rows > 401 || outer.Columns > 401)
            throw new InvalidDataException("ridge context must be visual-only native posts from the same source");

        var c = pad.FirstColumn - source.FirstColumn;
        var r = pad.FirstRow - source.FirstRow;
        var right = c + inner.Columns - 1;
        var bottom = r + inner.Rows - 1;
        var (a, b) = (outer.LocalFrame, inner.LocalFrame);
        const double tolerance = 0.001;
        if (c <= 0 || r <= 0 || right >= outer.Columns - 1 || bottom >= outer.Rows - 1 ||
            Math.Abs(a.FirstPixelEast + c * a.EastPerColumn - b.FirstPixelEast) > tolerance ||
            Math.Abs(a.FirstPixelNorth + r * a.NorthPerRow - b.FirstPixelNorth) > tolerance ||
            Math.Abs(a.EastPerColumn - b.EastPerColumn) * outer.Columns > tolerance ||
            Math.Abs(a.NorthPerRow - b.NorthPerRow) * outer.Rows > tolerance)
            throw new InvalidDataException("ridge context is not aligned to the native patch");

        // Full overlap must be the same native observations, not a blended or curvature-adjusted grid.
        for (var y = 0; y < inner.Rows; y++)
            for (var x = 0; x < inner.Columns; x++)
                if (_elevations[(r + y) * outer.Columns + c + x] != patch._elevations[y * inner.Columns + x])
                    throw new InvalidDataException("ridge context disagrees with native patch samples");

        var mesh = new List<Vertex>((outer.Rows - 1) * (outer.Columns - 1) * 6);
        // Four disjoint bands. AddGround skips every cell touching NoData.
        AddGround(mesh, 0, outer.Columns - 1, 0, r);
        AddGround(mesh, 0, outer.Columns - 1, bottom, outer.Rows - 1);
        AddGround(mesh, 0, c, r, bottom);
        AddGround(mesh, right, outer.Columns - 1, r, bottom);
        if (mesh.Count == 0) throw new InvalidDataException("ridge context has no native cells");
        return [.. mesh];
    }

    private StageMesh BuildMesh(LandingMarker marker,bool allowCloseRockDetail)
    {
        var mesh = new List<Vertex>((_tile.Columns - 1) * (_tile.Rows - 1) * 6);
        AddGround(mesh, 0, _tile.Columns - 1, 0, _tile.Rows - 1);

        var groundEnd=mesh.Count;
        if(GeologyPockets.Enabled && mesh.Any(v=>v.Color!=PebbleLayout.GroundColor))
            throw new InvalidDataException("Native ground no longer matches the geology material partition.");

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
        (List<Vertex> Mesh, List<LodStone> Stones)? finer = PebbleLod.Enabled || (allowCloseRockDetail && CloseRockDetail.Enabled) ? ([], []) : null;
        ForegroundRocks.AddTo(mesh, Height, allowCloseRockDetail ? finer : null);
        var rayExport = Environment.GetEnvironmentVariable("PLANETARY_ROCK_RAY_EXPORT");
        if (!string.IsNullOrWhiteSpace(rayExport))
            RockRayExport.Write(rayExport, mesh, firstRockVertex, Height);

        if (PebbleLayout.Enabled)
        {
            ClusteredRocks.AddReliefPebbles(mesh, DrawnHeight, PebbleShapes.Chosen, stocky: PebbleLayout.Stocky, finer: PebbleLod.Enabled ? finer : null);
        }

        // Append after all old coarse ranges; finer LOD starts after this additive tail.
        if (GeologyPockets.Enabled)
        {
            if (_tile.VisualOnly is not null || _tile.Source?.ProductId !=
                "JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40"
                || Math.Abs(_tile.Anchor.LatitudeDeg-18.4447)>.001 || Math.Abs(_tile.Anchor.LongitudeDegEast-77.4508)>.001)
                throw new InvalidDataException("Geology pockets require native Jezero landing-reference terrain.");
            GeologyPocketMaterial.CheckLegacy(mesh.Skip(groundEnd));
            if(finer is {} detail) GeologyPocketMaterial.CheckLegacy(detail.Mesh);
            var pockets=GeologyPockets.Append(mesh,DrawnHeight);
            Console.WriteLine($"GEOLOGY POCKETS: {pockets.Count} illustrative visual-only rocks, {pockets.Sum(p=>p.Count)/3} triangles; contact unchanged.");
        }

        // Every stone is in the mesh and no label yet.
        var rocks = SolidRocks.Enabled ? SolidRocks.From([.. mesh.Skip(firstRockVertex).Select(v => v.Position)], Height) : null;
        if (rocks is not null) Console.WriteLine($"SOLID ROCKS: {rocks.Rocks.Count} stones of {SolidRocks.LowestKept * 100:F0} cm or more listed for robots, {rocks.Rocks.Count(RoverDrive.Stops)} of them stop the rover, {rocks.Scenery} lower ones are scenery.");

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
            return StageMesh.WithFiner(mesh, fine.Mesh, fine.Stones, PebbleLod.FixedLevel, rocks);
        }
        return new([.. mesh]) { Rocks = rocks };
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

    /// <summary>How many of the mesh's first vertices are the ground itself: AddGround's cells, six each.</summary>
    internal int GroundVertices => Enumerable.Range(0, _tile.Rows - 1).Sum(row => Enumerable.Range(0, _tile.Columns - 1)
        .Count(column => Corner(column, row) is not null && Corner(column + 1, row) is not null && Corner(column + 1, row + 1) is not null && Corner(column, row + 1) is not null) * 6);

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
    internal long? DrawnPlane(Vector2 at)
    {
        var column = (at.X - _tile.LocalFrame.FirstPixelEast) / _tile.LocalFrame.EastPerColumn;
        var row = (at.Y - _tile.LocalFrame.FirstPixelNorth) / _tile.LocalFrame.NorthPerRow;
        var (c, r) = ((int)Math.Floor(column), (int)Math.Floor(row));
        if (c < 0 || r < 0 || c + 1 >= _tile.Columns || r + 1 >= _tile.Rows || DrawnHeight(at.X,at.Y) is null) return null;
        return ((long)r * _tile.Columns + c) * 2 + (column - c >= row - r ? 0 : 1);
    }

    internal IEnumerable<NativeBeautyTriangle> DrawnTriangles(Vector2 low, Vector2 high)
    {
        var c0 = Math.Max(0, (int)Math.Floor((low.X - _tile.LocalFrame.FirstPixelEast) / _tile.LocalFrame.EastPerColumn));
        var c1 = Math.Min(_tile.Columns-2, (int)Math.Floor((high.X - _tile.LocalFrame.FirstPixelEast) / _tile.LocalFrame.EastPerColumn));
        var r0 = Math.Max(0, (int)Math.Floor((high.Y - _tile.LocalFrame.FirstPixelNorth) / _tile.LocalFrame.NorthPerRow));
        var r1 = Math.Min(_tile.Rows-2, (int)Math.Floor((low.Y - _tile.LocalFrame.FirstPixelNorth) / _tile.LocalFrame.NorthPerRow));
        static Vector2 EN(Vertex v) => new(v.Position.X,-v.Position.Z);
        for (var r=r0;r<=r1;r++) for(var c=c0;c<=c1;c++)
        {
            if (Corner(c,r) is { } a && Corner(c+1,r) is { } b && Corner(c+1,r+1) is { } d && Corner(c,r+1) is { } e)
            {
                yield return new(EN(a),EN(b),EN(d));
                yield return new(EN(a),EN(d),EN(e));
            }
        }
    }

    // Exact visual stride of the distant renderer, used only as a virtual optical range estimate.
    internal float? OpticalRangeHeight(float east,float north,int stride)
    {
        if(stride<1||!float.IsFinite(east)||!float.IsFinite(north))return null;
        var column=(east-_tile.LocalFrame.FirstPixelEast)/_tile.LocalFrame.EastPerColumn;
        var row=(north-_tile.LocalFrame.FirstPixelNorth)/_tile.LocalFrame.NorthPerRow;
        var c=(int)Math.Floor(column/stride)*stride;var r=(int)Math.Floor(row/stride)*stride;
        if(c<0||r<0||c+stride>=_tile.Columns||r+stride>=_tile.Rows)return null;
        if(Up(c,r) is not { } a||Up(c+stride,r) is not { } b||
           Up(c+stride,r+stride) is not { } d||Up(c,r+stride) is not { } e)return null;
        var x=(float)((column-c)/stride);var y=(float)((row-r)/stride);
        return x>=y?a+(b-a)*x+(d-b)*y:a+(d-e)*x+(e-a)*y;
    }

    internal float? DrawnHeight(float east, float north)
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

    /// <summary>East and north of one sample.</summary>
    internal Vector2 Post(int column, int row) => column >= 0 && row >= 0 && column < _tile.Columns && row < _tile.Rows
        ? new((float)(_tile.LocalFrame.FirstPixelEast + (column * _tile.LocalFrame.EastPerColumn)), (float)(_tile.LocalFrame.FirstPixelNorth + (row * _tile.LocalFrame.NorthPerRow)))
        : throw new InvalidDataException("this tile has no such sample");

    // Regional expedition adapter only. The existing renderer/near stage is unchanged.
    // No rocks, labels or visually interpolated terrain in these native meshes.
    internal Vertex[] RegionalNativeGroundMesh()
    {
        if (_tile.VisualOnly is not null) throw new InvalidDataException("visual-only ground refused");
        var mesh = new List<Vertex>();
        AddGround(mesh, 0, _tile.Columns - 1, 0, _tile.Rows - 1);
        return [..mesh];
    }

    internal float? RegionalNativeGround(float east,float north)
    {
        if (_tile.VisualOnly is not null || !float.IsFinite(east) || !float.IsFinite(north)) return null;
        // Use the same actual float-position corners as the drawn mesh, including
        // closed boundary posts. There is no extrapolation past any outer post.
        var f=_tile.LocalFrame;
        float E(int c)=>(float)(f.FirstPixelEast+c*f.EastPerColumn);
        float N(int r)=>(float)(f.FirstPixelNorth+r*f.NorthPerRow);
        if(east<E(0)||east>E(_tile.Columns-1)||north>N(0)||north<N(_tile.Rows-1))return null;
        int c=Math.Clamp((int)Math.Floor((east-f.FirstPixelEast)/f.EastPerColumn),0,_tile.Columns-2),r=Math.Clamp((int)Math.Floor((north-f.FirstPixelNorth)/f.NorthPerRow),0,_tile.Rows-2);
        if (east<E(c)&&c>0)c--; else if(east>E(c+1)&&c<_tile.Columns-2)c++;
        if (north>N(r)&&r>0)r--;else if(north<N(r+1)&&r<_tile.Rows-2)r++;
        if (Up(c,r) is not {} a||Up(c+1,r) is not {} b||Up(c+1,r+1) is not {} d||Up(c,r+1) is not {} e)return null;
        float x=(east-E(c))/(E(c+1)-E(c)), y=(north-N(r))/(N(r+1)-N(r));
        if(x<0||x>1||y<0||y>1)return null;
        return x>=y?a+(b-a)*x+(d-b)*y:a+(d-e)*x+(e-a)*y;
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
            PebbleLayout.GroundColor);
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

    private sealed record Description(int Columns, int Rows, float NoData, string Sha256, Source? Source, Anchor Anchor, Frame LocalFrame, JsonElement? VisualOnly = null);

    private sealed record Source(string ProductId, int FirstColumn, int FirstRow, string? Sha256 = null);

    private sealed record Anchor(double LatitudeDeg, double LongitudeDegEast, float ElevationMeters);

    private sealed record Frame(double FirstPixelEast, double FirstPixelNorth, double EastPerColumn, double NorthPerRow);
}

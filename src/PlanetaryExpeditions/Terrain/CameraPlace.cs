using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlanetaryExpeditions;

/// <summary>
/// A measured square of Mars for a camera in the air, and coarser real relief around it. Its place is known by
/// the bytes of its files, and its frame is its own: metres east, north and up from its own anchor, never Jezero's.
/// It has no ground to give: nobody walks here, nothing drives, lands or flies here. The stage says so by having none.
/// </summary>
internal sealed partial class CameraPlace
{
    public const string Schema = "planetary.camera-place.v1";
    private const double SphereRadius = 3_396_190;
    private static readonly JsonSerializerOptions Names = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>The places the app opens. Hellas and Argyre are on hold and are not among them.</summary>
    public static ImmutableArray<CameraPlaceProfile> Known { get; } = [CameraPlaceProfile.Pangboche];

    private readonly TerrainTile _tile;
    private readonly ImmutableArray<PinnedGrid> _levels;
    private readonly float[][] _up; // per level, finest first

    private CameraPlace(CameraPlaceProfile place, TerrainTile tile, float[][] up)
    {
        (Place, _tile, _levels, _up) = (place, tile, place.Around, up);
        (West, East) = ((float)place.FirstEast, (float)(place.FirstEast + ((place.Columns - 1) * place.EastPerColumn)));
        (North, South) = ((float)place.FirstNorth, (float)(place.FirstNorth + ((place.Rows - 1) * place.NorthPerRow)));
        if (!(West < -100 && East > 100 && South < -100 && North > 100) || Math.Max(Math.Max(-West, East), Math.Max(-South, North)) > Half(0) - _levels[0].PostMeters)
        {
            throw new InvalidDataException("the square does not lie around its anchor and inside the finest grid");
        }

        if (!Near(ReliefUp(0, 0), 0) || !Near(ReliefUp((float)place.OpeningEast, (float)place.OpeningNorth), place.OpeningReliefElevation - place.ElevationMeters))
        {
            throw new InvalidDataException("the heights do not fit the anchor or the opening");
        }

        static bool Near(float? up, double known) => up is { } u && Math.Abs(u - known) < 0.02; // descriptions give centimetres
    }

    public CameraPlaceProfile Place { get; }

    /// <summary>The measured square's edges, in metres from the anchor.</summary>
    public float West { get; }

    public float East { get; }

    public float South { get; }

    public float North { get; }

    public static CameraPlace Load(string path, CancellationToken stop = default) => Load(path, Known, stop);

    // Private: the app has no way to hand the reader a place of its choosing. The checks add their own way in, in a part the app does not have.
    private static CameraPlace Load(string path, ImmutableArray<CameraPlaceProfile> known, CancellationToken stop = default)
    {
        // The place is known by the bytes of its description, and every file by its own, before anything in them is read. Lengths come
        // first, links are refused, and the files stay open until the last of them is decoded: none is read twice.
        stop.ThrowIfCancellationRequested();
        path = Path.GetFullPath(path);
        var first = PinnedFolder.ReadUpTo(path, 64 * 1024);
        var place = known.FirstOrDefault(k => Is(k.Description, first)) ?? throw new InvalidDataException("the app knows no camera-only place with this description");
        using var held = new PinnedFolder(Path.GetDirectoryName(path)!, place.Files.Skip(1).Select(f => f.Pinned), stop);
        var bytes = place.Files.Skip(1).ToDictionary(f => f.Name, f => held.Bytes(f.Name));

        Agree(place, first, bytes[place.SquareDescription.Name]);
        var up = place.Around.Select(g => Heights(g.Heights)).ToArray();
        foreach (var g in place.Around) if (bytes[g.Source.Name].Any(b => b > 1)) throw new InvalidDataException($"{g.Source.Name} names a source nobody knows");
        Refuse(place, up, [.. place.Around.Select(g => bytes[g.Source.Name])]);
        var tile = TerrainTile.Load(bytes[place.SquareDescription.Name], bytes[place.Square.Name]);
        return new CameraPlace(place, tile, up);

        float[] Heights(CameraPlaceFile file)
        {
            var values = MemoryMarshal.Cast<byte, float>(bytes[file.Name]).ToArray();
            return values.All(float.IsFinite) ? values : throw new InvalidDataException($"{file.Name} holds a sample that is not a number");
        }
    }

    private static bool Is(CameraPlaceFile file, byte[] bytes) => bytes.Length == file.Bytes && Convert.ToHexStringLower(SHA256.HashData(bytes)) == file.Sha256;

    /// <summary>The one guard for all places: a profile must hold together, and say what its own two descriptions say.</summary>
    private static void Agree(CameraPlaceProfile p, byte[] description, byte[] squareDescription)
    {
        var file = Read<Description>(description);
        var tile = Read<Square>(squareDescription);
        Must(file.Schema == Schema && file.Access == "camera-only" && tile.Access == "camera-only", "not a camera-only place");
        Must(file.Id == p.Id && file.Radius == SphereRadius && file.Tile == p.SquareDescription.Name && Path.ChangeExtension(file.Tile, ".f32") == p.Square.Name, "another place or another sphere");

        var (source, anchor, frame) = (tile.Source, tile.Anchor, tile.LocalFrame);
        Must(source.ProductId == p.Product && source.FirstColumn == p.FirstColumn && source.FirstRow == p.FirstRow, "another product or another window of it");
        Must(tile.Columns == p.Columns && tile.Rows == p.Rows && tile.Sha256 == p.Square.Sha256 && tile.NoDataPixels == 0 && p.Square.Bytes == (long)p.Columns * p.Rows * sizeof(float), "another square");
        Must(new MarsLocation(anchor.LatitudeDeg, anchor.LongitudeDegEast) == p.Anchor && anchor.ElevationMeters == p.ElevationMeters && anchor.PostColumn == p.AnchorColumn && anchor.PostRow == p.AnchorRow, "another anchor");
        Must(frame.FirstPixelEast == p.FirstEast && frame.FirstPixelNorth == p.FirstNorth && frame.EastPerColumn == p.EastPerColumn && frame.NorthPerRow == p.NorthPerRow, "another frame");

        // North up, posts closer together eastwards by the cosine of the latitude, the anchor at zero, the opening over its post.
        Must(p.NorthPerRow < 0 && Math.Abs(p.EastPerColumn + (p.NorthPerRow * Math.Cos(p.Anchor.Latitude * Math.PI / 180))) < 1e-9, "a frame that is not north up at this latitude");
        Must(Over(p.AnchorColumn, p.AnchorRow, 0, 0), "the anchor is not at zero");
        Must(Over(p.OpeningColumn, p.OpeningRow, p.OpeningEast, p.OpeningNorth), "the opening is not over its post");
        Must(float.IsFinite(p.StartUp) && float.IsFinite(p.Bearing) && float.IsFinite(p.Climb), "no opening view");

        // A place that opens away from its anchor must say so in its own description too.
        Must(file.Opening is not null || (p.OpeningColumn == p.AnchorColumn && p.OpeningRow == p.AnchorRow), "its description knows no such opening");
        Must(file.Opening is not { } o || (o.PostColumn == p.OpeningColumn && o.PostRow == p.OpeningRow && o.EastMeters == p.OpeningEast && o.NorthMeters == p.OpeningNorth
            && o.ReliefElevationMeters == p.OpeningReliefElevation && o.UpMeters == p.StartUp && o.BearingDeg == p.Bearing && o.ClimbDeg == p.Climb), "another opening");

        Must(!p.Around.IsDefaultOrEmpty && file.Levels.Length == p.Around.Length, "a grid is missing");
        for (var i = 0; i < p.Around.Length; i++)
        {
            var (outer, said) = (p.Around[i], file.Levels[i]);
            Must(said.File == outer.Heights.Name && said.Sha256 == outer.Heights.Sha256 && said.Posts == outer.Posts && said.PostMeters == outer.PostMeters, $"{outer.Heights.Name} is not the grid described");
            Must((said.Source ?? said.SourceMask?.File) == outer.Source.Name && (said.SourceSha256 ?? said.SourceMask?.Sha256) == outer.Source.Sha256, $"{outer.Source.Name} is not the mask described");
            Must(outer.Posts is >= 3 and <= 2001 && outer.Posts % 2 == 1 && outer.PostMeters > 0 && outer.Heights.Bytes == outer.Posts * outer.Posts * sizeof(float) && outer.Source.Bytes == outer.Posts * outer.Posts, "a grid of another size");
            if (i == 0) continue;
            var inner = p.Around[i - 1];
            var (ratio, cells) = (outer.PostMeters / inner.PostMeters, (inner.Posts - 1) / 2 * inner.PostMeters / outer.PostMeters);
            Must(ratio >= 2 && ratio == Math.Round(ratio) && cells == Math.Round(cells) && cells < (outer.Posts - 1) / 2, "a grid does not end on the posts of the next one");
        }

        // What may not be read is said by the profile and by the description, in the same terms. Silence is never taken for "nothing".
        var refused = file.Sources?.Refused;
        Must(p.Provenance is ProvenanceStatement.NothingRefused or ProvenanceStatement.Refuses && !p.Refused.IsDefault, "the place does not say what of its product is refused");
        Must(p.Refused.IsEmpty == (p.Provenance == ProvenanceStatement.NothingRefused), "the place contradicts itself on what is refused");
        Must((refused is null) == (p.Provenance == ProvenanceStatement.NothingRefused) && (refused?.Length ?? 0) == p.Refused.Length, "its description does not say the same of what is refused");
        for (var i = 0; i < p.Refused.Length; i++)
        {
            var (area, said) = (p.Refused[i], refused![i]);
            Must(said.ProductId == area.Product && said.FirstRow == area.FirstRow && said.LastRow == area.LastRow && said.FirstColumn == area.FirstColumn && said.LastColumn == area.LastColumn
                && said.Reason == area.Reason && said.Posts.AsSpan().SequenceEqual(area.Posts.AsSpan()), "another refused area");
            Must(area.Product == p.Product && !string.IsNullOrWhiteSpace(area.Reason), "a refused area of no known product or for no reason");
            Must(area.FirstRow >= 0 && area.FirstColumn >= 0 && area.LastRow >= area.FirstRow && area.LastColumn >= area.FirstColumn, "a refused area without a shape");
            Must(area.LastRow < p.FirstRow || area.FirstRow >= p.FirstRow + p.Rows || area.LastColumn < p.FirstColumn || area.FirstColumn >= p.FirstColumn + p.Columns, "the measured square lies in a refused area");
            Must(area.Posts.Length == p.Around.Length && area.Posts.All(n => n >= 0) && area.Posts.Any(n => n > 0), "a refused area that no grid meets");
        }

        static T Read<T>(byte[] json) where T : class
        {
            try { return JsonSerializer.Deserialize<T>(json, Names) ?? throw new InvalidDataException("an empty description"); }
            catch (JsonException e) { throw new InvalidDataException($"a description that cannot be read: {e.Message}", e); }
        }

        bool Over(int column, int row, double east, double north) => column >= 0 && row >= 0 && column < p.Columns && row < p.Rows
            && Math.Abs(p.FirstEast + (column * p.EastPerColumn) - east) < 1e-6 && Math.Abs(p.FirstNorth + (row * p.NorthPerRow) - north) < 1e-6;

        static void Must(bool ok, string why)
        {
            if (!ok) throw new InvalidDataException(why);
        }
    }

    /// <summary>
    /// The masks must keep what is refused out: no post in a refused area may claim the product, and as many posts must lie there
    /// as was said. Where a post lies in the product comes from the pinned anchor and step, not from another number to trust.
    /// </summary>
    private static void Refuse(CameraPlaceProfile p, float[][] up, byte[][] masks)
    {
        if (p.Refused.IsEmpty) return;
        var (sin, cos) = Math.SinCos(p.Anchor.Latitude * Math.PI / 180);
        for (var level = 0; level < up.Length; level++)
        {
            var (posts, step, half) = (p.Around[level].Posts, p.Around[level].PostMeters, (p.Around[level].Posts - 1) / 2);
            var inside = new int[p.Refused.Length];
            for (var i = 0; i < up[level].Length; i++)
            {
                var (east, north, down) = (((i % posts) - half) * step, (half - (i / posts)) * step, SphereRadius + p.ElevationMeters + up[level][i]);
                var (axis, outward) = ((north * cos) + (down * sin), (down * cos) - (north * sin));
                var latitude = Math.Atan2(axis, Math.Sqrt((outward * outward) + (east * east)));
                var row = p.FirstRow + p.AnchorRow + ((latitude - (p.Anchor.Latitude * Math.PI / 180)) * SphereRadius / p.NorthPerRow);
                var column = p.FirstColumn + p.AnchorColumn - (Math.Atan2(east, outward) * SphereRadius / p.NorthPerRow);
                for (var a = 0; a < inside.Length; a++)
                {
                    var area = p.Refused[a];
                    if (!(row >= area.FirstRow && row <= area.LastRow && column >= area.FirstColumn && column <= area.LastColumn)) continue;
                    inside[a]++;
                    if (masks[level][i] != 0) throw new InvalidDataException($"{p.Around[level].Source.Name} takes a post from a refused area");
                }
            }

            for (var a = 0; a < inside.Length; a++)
            {
                if (inside[a] != p.Refused[a].Posts[level]) throw new InvalidDataException($"{p.Around[level].Source.Name} does not meet the refused area where it was said to");
            }
        }
    }

    /// <summary>The opening view. Its ground is null on purpose: every walk, hop, robot and aircraft asks the stage for one.</summary>
    public Stage Stage()
    {
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(Place.Bearing));
        var (rise, level) = MathF.SinCos(float.DegreesToRadians(Place.Climb));
        var (east, north) = ((float)Place.OpeningEast, (float)Place.OpeningNorth);
        var eye = Geometry.World(east, north, ReliefUp(east, north)!.Value + Place.StartUp);
        return new Stage($"Planetary Expeditions - {Place.Title} (camera only)", eye, eye + Geometry.World(sin * level, cos * level, rise), ViewDistance: 1000,
            ShadowCenter: Vector3.Zero, ShadowRadius: MathF.Ceiling(new Vector2(MathF.Max(-West, East), MathF.Max(-South, North)).Length()), _ => BuildSquare(), Ground: null);
    }

    /// <summary>How high the drawn relief is, so that the camera stays above it. It is never handed to anything that stands.</summary>
    public float? ReliefUp(float east, float north) => _tile.DrawnHeight(east, north);

    /// <summary>Metres above the areoid of a point of this frame. The plane touches Mars at the anchor.</summary>
    public double Elevation(double east, double north, double up)
    {
        var down = SphereRadius + Place.ElevationMeters + up;
        return Math.Sqrt((east * east) + (north * north) + (down * down)) - SphereRadius;
    }

    /// <summary>The measured square: every post, two triangles a cell, nothing added.</summary>
    public StageMesh BuildSquare() => new([.. _tile.BuildDistantMesh(stride: 1)]);

    /// <summary>
    /// The coarser grids in one mesh, each with a hole where the finer one lies. A cell beside a finer grid is cut into a fan
    /// that shares its posts, so no sky shows through. The finest keeps two cells of overlap under the square.
    /// </summary>
    public Vertex[] BuildAround()
    {
        var mesh = new List<Vertex>();
        for (var level = 0; level < _up.Length; level++)
        {
            var (cells, post, half) = (_levels[level].Posts - 1, _levels[level].PostMeters, Half(level));
            var (west, east, south, north) = level == 0 ? (West + (2 * post), East - (2 * post), South + (2 * post), North - (2 * post)) : (-Half(level - 1), Half(level - 1), -Half(level - 1), Half(level - 1));
            for (var row = 0; row < cells; row++)
            {
                for (var column = 0; column < cells; column++)
                {
                    if (InHole(column, row)) continue;
                    if (level > 0 && (InHole(column, row - 1) || InHole(column + 1, row) || InHole(column, row + 1) || InHole(column - 1, row))) AddFan(mesh, level, column, row, InHole);
                    else Geometry.AddQuad(mesh, Post(level, column, row), Post(level, column + 1, row), Post(level, column + 1, row + 1), Post(level, column, row + 1));
                }
            }

            bool InHole(int column, int row) => (column * post) - half >= west && ((column + 1) * post) - half <= east && half - (row * post) <= north && half - ((row + 1) * post) >= south;
        }

        return [.. mesh];
    }

    /// <summary>The same scenery with metres added to its posts, for the eye only. This place keeps its own heights.</summary>
    public Vertex[] BuildAround(float[][] added) =>
        new CameraPlace(Place, _tile, [.. _up.Select((up, level) => up.Zip(added[level], (measured, more) => measured + more).ToArray())]).BuildAround();

    private void AddFan(List<Vertex> mesh, int level, int column, int row, Func<int, int, bool> fine)
    {
        var ratio = (int)(_levels[level].PostMeters / _levels[level - 1].PostMeters);
        var offset = (int)((Half(level) - Half(level - 1)) / _levels[level].PostMeters);
        var last = _levels[level - 1].Posts - 1;
        var around = new List<Vertex>();
        Side(fine(column, row - 1), column, row, 1, 0);
        Side(fine(column + 1, row), column + 1, row, 0, 1);
        Side(fine(column, row + 1), column + 1, row + 1, -1, 0);
        Side(fine(column - 1, row), column, row + 1, 0, -1);
        var (a, c) = (Post(level, column, row), Post(level, column + 1, row + 1));
        var middle = new Vertex((a.Position + c.Position) / 2, Vector3.Normalize(a.Normal + c.Normal), a.Color);
        for (var i = 0; i < around.Count; i++) mesh.AddRange([middle, around[i], around[(i + 1) % around.Count]]);

        void Side(bool shared, int c0, int r0, int stepColumn, int stepRow)
        {
            for (var i = 0; i < (shared ? ratio : 1); i++)
            {
                // A corner of this cell takes the finer grid's post wherever that grid has one: the two may differ in height.
                var (fc, fr) = (((c0 - offset) * ratio) + (i * stepColumn), ((r0 - offset) * ratio) + (i * stepRow));
                around.Add(fc >= 0 && fr >= 0 && fc <= last && fr <= last ? Post(level - 1, fc, fr) : Post(level, c0, r0));
            }
        }
    }

    private Vertex Post(int level, int column, int row)
    {
        // A post on the finer grid's border belongs to that grid, so that every triangle around it meets there.
        if (level > 0)
        {
            var (inner, outer) = (_levels[level - 1], _levels[level]);
            var (fc, fr) = (((column * outer.PostMeters) - Half(level) + Half(level - 1)) / inner.PostMeters, ((row * outer.PostMeters) - Half(level) + Half(level - 1)) / inner.PostMeters);
            if (fc >= 0 && fr >= 0 && fc <= inner.Posts - 1 && fr <= inner.Posts - 1) return Post(level - 1, (int)fc, (int)fr);
        }

        var (step, last) = (_levels[level].PostMeters, _levels[level].Posts - 1);
        var (w, e, n, s) = (Math.Max(0, column - 1), Math.Min(last, column + 1), Math.Max(0, row - 1), Math.Min(last, row + 1));
        var slopeEast = (Up(level, e, row) - Up(level, w, row)) / ((e - w) * step);
        var slopeNorth = (Up(level, column, n) - Up(level, column, s)) / ((s - n) * step);
        return new(Geometry.World((float)((column * step) - Half(level)), (float)(Half(level) - (row * step)), Up(level, column, row)),
            Vector3.Normalize(Geometry.World(-(float)slopeEast, -(float)slopeNorth, 1)), PebbleLayout.GroundColor);
    }

    private double Half(int level) => (_levels[level].Posts - 1) / 2 * _levels[level].PostMeters;

    private float Up(int level, int column, int row) => _up[level][(row * _levels[level].Posts) + column];

    private sealed record Description(string Schema, string Id, string Access, double Radius, string Tile, Level[] Levels, Opening? Opening = null, Provenance? Sources = null);

    // The description of Pangboche says other things of its sources, for people. Only this one is read here.
    private sealed record Provenance(Refused[]? Refused = null);

    // Whole or not at all: a field missing here, or one nobody knows, is refused.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record Refused(string ProductId, int FirstRow, int LastRow, int FirstColumn, int LastColumn, int[] Posts, string Reason);

    private sealed record Opening(int PostRow, int PostColumn, double EastMeters, double NorthMeters, double ReliefElevationMeters, float UpMeters, float BearingDeg, float ClimbDeg);

    // The two descriptions name the mask in two ways. Both are pinned, so neither is rewritten.
    private sealed record Level(string File, string Sha256, int Posts, double PostMeters, string? Source = null, string? SourceSha256 = null, Mask? SourceMask = null);

    private sealed record Mask(string File, string Sha256);

    private sealed record Square(string Access, int Columns, int Rows, string Sha256, int NoDataPixels, Source Source, Anchor Anchor, Frame LocalFrame);

    private sealed record Source(string ProductId, int FirstColumn, int FirstRow);

    private sealed record Anchor(double LatitudeDeg, double LongitudeDegEast, double ElevationMeters, int PostColumn, int PostRow);

    private sealed record Frame(double FirstPixelEast, double FirstPixelNorth, double EastPerColumn, double NorthPerRow);
}

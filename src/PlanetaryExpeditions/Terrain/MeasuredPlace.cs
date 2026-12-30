using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>A grid of real relief around a place, as the app knows it.</summary>
/// <param name="Up">Its heights.</param>
/// <param name="Tone">Its brightness, or null where no picture reaches.</param>
internal sealed record KnownGrid(int Posts, double PostMeters, KnownData Up, KnownData? Tone);

/// <summary>A file of samples, whose length follows from the grid.</summary>
internal sealed record KnownData(string File, string Sha256);

/// <summary>Where the first post of a tile lies, in metres from the anchor, and how far apart its posts are.</summary>
internal sealed record KnownFrame(double FirstPixelEast, double FirstPixelNorth, double EastPerColumn, double NorthPerRow);

/// <summary>What the app itself knows of a place on foot. A file cannot pass for a place it is not, even signed again.</summary>
/// <param name="Description">The file that describes the place.</param>
/// <param name="TileDescription">The file that describes the ground underfoot.</param>
/// <param name="Tile">The measured posts underfoot.</param>
/// <param name="Around">The grids around, finest first.</param>
/// <param name="Start">East, north and metres above the areoid.</param>
/// <param name="Sun">Stands where it stood when the picture that gives the brightness was taken, so both agree.</param>
internal sealed record KnownPlace(string Id, string Title, string Product, MarsLocation Anchor, double ElevationMeters, int Posts, KnownFrame Frame, PinnedFile Description, PinnedFile TileDescription, KnownData Tile, KnownData TileTone, KnownGrid[] Around,
    (double East, double North, double Elevation) Start, float Bearing, float Climb, float SteepestDegrees, LightingSettings Sun, string Relief, string Picture, string TitleFr, string ReliefFr, string PictureFr)
{
    /// <summary>Every file of the place, with its exact length.</summary>
    public PinnedFile[] Files =>
    [
        Description, TileDescription, Data(Tile, Posts, sizeof(float)), Data(TileTone, Posts, 1),
        .. Around.Select(g => Data(g.Up, g.Posts, sizeof(float))), .. Around.Where(g => g.Tone is not null).Select(g => Data(g.Tone!, g.Posts, 1)),
    ];

    private static PinnedFile Data(KnownData data, int posts, int size) => posts is >= 3 and <= 2001 ? new(data.File, new PinnedForm(posts * posts * size, data.Sha256)) : throw new InvalidDataException("a grid of an unlikely size");
}

/// <summary>
/// A measured square of Mars to walk on, and coarser real relief around it. Its frame is its own: metres east, north and up
/// from its own anchor, on the plane that touches Mars there. Nothing is smoothed, filled, stretched or added.
/// </summary>
internal sealed class MeasuredPlace
{
    public const string Schema = "planetary.measured-place.v1";
    public const float EdgeMeters = 20; // nobody walks closer to the end of the tile than this
    public const float ShadowRadius = 40;
    public const float AirMark = 3; // the length of a normal that asks the shader for the air at this height
    private const double SphereRadius = 3_396_190;
    private static readonly JsonSerializerOptions Names = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public static readonly KnownPlace Candor =
        new("valles-candor", "SOUTH-WEST CANDOR CHASMA", "DTEEC_001918_1735_001984_1735_U01", new(-6.503583433581389, 283.0715863503281), 924.22, 641,
            new(-321.96173542852085, 324.0470515379593, 1.0061304232141277, -1.0126470360561228),
            new("valles-candor-place.json", new PinnedForm(2304, "c31c93c280a0d2ffede0af33eb1116b24f9ef0c71da34a7ec60e6f2122ffd11e")),
            new("valles-candor.json", new PinnedForm(1592, "e8bd7ab583bdd7998d2b6bdb7904feb599d70c41dc31e68a916daa33b6211193")),
            new("valles-candor.f32", "06ce574e01d4d36d80d52cc6603c4c5e64c2bfaf930fc39284cbd1589a2e68fe"), new("valles-candor-teinte.u8", "0aa4199b88f989b8bbc3e8d62e1179d022282e34fe787bc7ce91288fae81f5f5"),
            [
                new(501, 4, new("valles-candor-n.f32", "3d9288442aa6f3b278c34271889dfb83ae650bbf597b405ab995b918a71a8c96"), new("valles-candor-n-teinte.u8", "6ad11ae78ccf39d05f38dd3a302619c06470bd3c075bc562769863174f2c9e16")),
                new(401, 20, new("valles-candor-a.f32", "7c0c2dbef59aba952de0ada27ec74513262ed46c01bc561604cfbd7a1ca41bc0"), new("valles-candor-a-teinte.u8", "7dcd7c6e5715145e8633e3bdf7ba444b681ef6fd3480408c364a5ccc69e085fb")),
                new(601, 100, new("valles-candor-b.f32", "8eacda35891328360d546f32d9f9940d3a3ff724f4cf11f37646ed7a79dc21fa"), new("valles-candor-b-teinte.u8", "dce9dfec697e8bd41319dc260cefed5b7da5ecc74fd8d3474fc206b800b560f3")),
                new(301, 1000, new("valles-candor-c.f32", "3f934f18f8d08beae527c96d36f9154a974b2b23e8772a74843014886e284b2f"), null),
            ],
            Start: (129.79082459462248, -123.54293839884699, 923.4), Bearing: 67, Climb: 6, SteepestDegrees: 30, new(288, 35),
            "HiRISE, 1 m underfoot; MOLA far away", "HiRISE, December 2006",
            "CANDOR CHASMA, SUD-OUEST", "HiRISE à 1 m sous les pieds ; MOLA au loin", "HiRISE, décembre 2006");

    private readonly Vertex[] _ground;
    private readonly float[][] _up; // per level, finest first
    private readonly byte[]?[] _tone; // brightness from a picture: the tile's, then each level's; 128 is the tile's mean, 0 is no picture
    private readonly float _halfEast, _halfNorth;

    private MeasuredPlace(KnownPlace place, Vertex[] ground, WalkGrid grid, float[][] up, byte[]?[] tone)
    {
        (Place, _ground, Grid, _up, _tone) = (place, ground, grid, up, tone);
        (_halfEast, _halfNorth) = (Reach(e => grid.At(e, 0)), Reach(n => grid.At(0, n)));
        if (_halfEast < 100 || _halfNorth < 100 || Math.Max(_halfEast, _halfNorth) > Half(0) - place.Around[0].PostMeters)
        {
            throw new InvalidDataException("the tile does not lie around its anchor and inside the finest grid");
        }

        // The last whole metre with ground, the same on both sides.
        static float Reach(Func<float, float?> ground)
        {
            var metres = 0;
            while (metres < 2000 && ground(metres + 1) is not null && ground(-metres - 1) is not null) metres++;
            return metres;
        }
    }

    public KnownPlace Place { get; }

    /// <summary>The triangles of the tile, to its very end.</summary>
    public WalkGrid Grid { get; }

    /// <summary>Reads a place the app knows, all of its files being beside one another in a folder.</summary>
    public static MeasuredPlace Load(string folder, KnownPlace place, CancellationToken stop = default)
    {
        using var held = new PinnedFolder(folder, place.Files, stop);
        var file = Json<Description>(place.Description);
        if (file.Schema != Schema || file.Access != "walk" || file.Id != place.Id) throw new InvalidDataException($"not the description of {place.Id} as a place on foot");
        if (file.Radius != SphereRadius || file.Anchor != new Anchor(place.Anchor.Latitude, place.Anchor.Longitude, place.ElevationMeters)) throw new InvalidDataException($"this ground is not where {place.Id} is");
        if (file.Start != new StartPoint(place.Start.East, place.Start.North, place.Start.Elevation)) throw new InvalidDataException($"another start than {place.Id}'s");
        if (file.Tile != place.TileDescription.Name || new KnownData(file.TileTone, file.TileToneSha256) != place.TileTone) throw new InvalidDataException($"{file.TileTone} is not {place.Id}'s");
        if (file.Levels.Length != place.Around.Length) throw new InvalidDataException($"other grids than {place.Id}'s");
        for (var i = 0; i < file.Levels.Length; i++)
        {
            var (level, grid) = (file.Levels[i], place.Around[i]);
            if (level.Posts != grid.Posts || level.PostMeters != grid.PostMeters || new KnownData(level.File, level.Sha256) != grid.Up || level.Tone != grid.Tone?.File || level.ToneSha256 != grid.Tone?.Sha256) throw new InvalidDataException($"{level.File} is not {place.Id}'s");
            if (grid.Posts % 2 == 0) throw new InvalidDataException("a grid has no post in its middle");
            if (i == 0) continue;
            var inner = place.Around[i - 1];
            var (ratio, cells) = (grid.PostMeters / inner.PostMeters, (inner.Posts - 1) / 2 * inner.PostMeters / grid.PostMeters);
            if (ratio < 2 || ratio != Math.Round(ratio) || cells != Math.Round(cells) || cells >= (grid.Posts - 1) / 2) throw new InvalidDataException("a grid does not end on the posts of the next one");
        }

        var square = Json<Square>(place.TileDescription);
        if (square.Columns != place.Posts || square.Rows != place.Posts || square.NoDataPixels != 0 || square.Sha256 != place.Tile.Sha256 || square.Source.ProductId != place.Product || square.Anchor != file.Anchor || square.LocalFrame != place.Frame)
        {
            throw new InvalidDataException($"the ground underfoot is not the one measured at {place.Id}");
        }

        var mesh = TerrainTile.Load(held.PathOf(place.TileDescription.Name)).RegionalNativeGroundMesh();
        var walk = WalkGrid.FromMesh(mesh);
        if (!SameGround(place, walk, Heights(place.Tile))) throw new InvalidDataException("the drawn ground is not the measured one");
        return new MeasuredPlace(place, mesh, walk, [.. place.Around.Select(g => Heights(g.Up))], [held.Bytes(place.TileTone.File), .. place.Around.Select(g => g.Tone is { } tone ? held.Bytes(tone.File) : null)]);

        T Json<T>(PinnedFile name) => JsonSerializer.Deserialize<T>(held.Bytes(name.Name), Names) ?? throw new InvalidDataException($"{name.Name} says nothing");

        float[] Heights(KnownData data)
        {
            var values = MemoryMarshal.Cast<byte, float>(held.Bytes(data.File)).ToArray();
            return values.All(float.IsFinite) ? values : throw new InvalidDataException($"{data.File} holds a sample that is not a number");
        }
    }

    /// <summary>Metres above the areoid of a point of this frame. The plane touches Mars at the anchor.</summary>
    public double Elevation(double east, double north, double up)
    {
        var down = SphereRadius + Place.ElevationMeters + up;
        return Math.Sqrt((east * east) + (north * north) + (down * down)) - SphereRadius;
    }

    /// <summary>The ground to walk on: the very triangles drawn, or null near the tile's end.</summary>
    public float? Ground(float east, float north) => Math.Abs(east) <= _halfEast - EdgeMeters && Math.Abs(north) <= _halfNorth - EdgeMeters ? Grid.At(east, north) : null;

    /// <summary>The height of the grids around, on the finest that holds the place.</summary>
    public double? Around(double east, double north)
    {
        for (var level = 0; level < _up.Length; level++)
        {
            var (post, cells) = (Place.Around[level].PostMeters, Place.Around[level].Posts - 1);
            var (x, y) = ((east + Half(level)) / post, (Half(level) - north) / post);
            if (!(x >= 0 && y >= 0 && x <= cells && y <= cells)) continue;
            var (c, r) = (Math.Min((int)x, cells - 1), Math.Min((int)y, cells - 1));
            (x, y) = (x - c, y - r);
            double a = Up(level, c, r), b = Up(level, c + 1, r), d = Up(level, c + 1, r + 1), e = Up(level, c, r + 1);
            return x >= y ? a + ((b - a) * x) + ((d - b) * y) : a + ((d - e) * x) + ((e - a) * y);
        }

        return null;
    }

    /// <summary>Whether a picture gives the brightness of the nearest post of the grids around.</summary>
    public bool Pictured(double east, double north)
    {
        for (var level = 0; level < _up.Length; level++)
        {
            var (post, last) = (Place.Around[level].PostMeters, Place.Around[level].Posts - 1);
            var (c, r) = ((int)Math.Round((east + Half(level)) / post), (int)Math.Round((Half(level) - north) / post));
            if (c >= 0 && r >= 0 && c <= last && r <= last) return _tone[level + 1] is { } picture && picture[(r * (last + 1)) + c] != 0;
        }

        return false;
    }

    /// <summary>The view the place opens on. The start must be on the ground itself.</summary>
    public Stage Stage(float walkSpeed, IWalkContact contact)
    {
        var (east, north) = ((float)Place.Start.East, (float)Place.Start.North);
        if (Ground(east, north) is not { } ground || !(Math.Abs(Elevation(east, north, ground) - Place.Start.Elevation) < 0.05)) throw new InvalidDataException("the start is not on the ground described");
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(Place.Bearing));
        var (rise, level) = MathF.SinCos(float.DegreesToRadians(Place.Climb));
        var eye = Geometry.World(east, north, ground + WalkCamera.EyeHeight);
        return new Stage($"Planetary Expeditions - {Place.Title}", eye, eye + Geometry.World(sin * level, cos * level, rise), ViewDistance: 1000,
            eye, ShadowRadius, _ => new StageMesh([.. BuildGround(tone: false)]), Ground, Gravity: 3.73f, WalkSpeed: walkSpeed, Contact: contact);
    }

    /// <summary>The tile as measured. The picture changes the brightness of a corner, never its place or its slope.</summary>
    public Vertex[] BuildGround(bool tone)
    {
        var mesh = new Vertex[_ground.Length];
        for (var i = 0; i < mesh.Length; i++)
        {
            var corner = _ground[i];
            mesh[i] = corner with { Normal = AirMark * corner.Normal, Color = tone ? Toned(corner.Color, _tone[0]![Grid.Post(corner.Position.X, -corner.Position.Z)]) : corner.Color };
        }

        return mesh;
    }

    /// <summary>
    /// The coarser grids in one mesh, each with a hole where the finer one lies. A cell beside a finer grid is cut into a fan
    /// that shares its posts, so no sky shows through. The finest keeps one cell of overlap under the tile.
    /// </summary>
    public Vertex[] BuildAround(bool tone)
    {
        var mesh = new List<Vertex>();
        for (var level = 0; level < _up.Length; level++)
        {
            var (cells, post, half) = (Place.Around[level].Posts - 1, Place.Around[level].PostMeters, Half(level));
            var (holeEast, holeNorth) = level == 0 ? (_halfEast - (2 * post), _halfNorth - (2 * post)) : (Half(level - 1), Half(level - 1));
            for (var row = 0; row < cells; row++)
            {
                for (var column = 0; column < cells; column++)
                {
                    if (InHole(column, row)) continue;
                    if (level > 0 && (InHole(column, row - 1) || InHole(column + 1, row) || InHole(column, row + 1) || InHole(column - 1, row))) AddFan(mesh, level, column, row, InHole, tone);
                    else Geometry.AddQuad(mesh, Post(level, column, row, tone), Post(level, column + 1, row, tone), Post(level, column + 1, row + 1, tone), Post(level, column, row + 1, tone));
                }
            }

            bool InHole(int column, int row) => (column * post) - half >= -holeEast && ((column + 1) * post) - half <= holeEast && half - (row * post) <= holeNorth && half - ((row + 1) * post) >= -holeNorth;
        }

        return [.. mesh];
    }

    /// <summary>
    /// The middle of the shadow map: near the walker, moved only by whole texels of the map. Otherwise the edges of the
    /// shadows would crawl at each step.
    /// </summary>
    public static Vector3 ShadowCenter(Vector3 eye, LightingSettings sun, int texels)
    {
        var view = Geometry.SunView(sun, Vector3.Zero, ShadowRadius); // a point's place in the map, from -1 to 1
        var texel = 2f / texels;
        var at = Vector3.Transform(eye, view);
        var snapped = new Vector3(MathF.Floor(at.X / texel) * texel, MathF.Floor(at.Y / texel) * texel, MathF.Floor(at.Z * 64) / 64);
        return Matrix4x4.Invert(view, out var back) ? Vector3.Transform(snapped, back) : throw new InvalidOperationException("the sun has no direction");
    }

    // Post by post: where each drawn corner is, and how high. A file changed between two readings would show here.
    private static bool SameGround(KnownPlace place, WalkGrid grid, float[] elevations)
    {
        if (grid.Columns != place.Posts || grid.Rows != place.Posts) return false;
        for (var i = 0; i < elevations.Length; i++)
        {
            var (column, row) = (i % place.Posts, i / place.Posts);
            if (grid.East(column) != (float)(place.Frame.FirstPixelEast + (column * place.Frame.EastPerColumn)) || grid.North(row) != (float)(place.Frame.FirstPixelNorth + (row * place.Frame.NorthPerRow))
                || !(Math.Abs(grid.Up(column, row) - (elevations[i] - place.ElevationMeters)) < 0.0005)) return false;
        }

        return true;
    }

    private void AddFan(List<Vertex> mesh, int level, int column, int row, Func<int, int, bool> fine, bool tone)
    {
        var ratio = (int)(Place.Around[level].PostMeters / Place.Around[level - 1].PostMeters);
        var offset = (int)((Half(level) - Half(level - 1)) / Place.Around[level].PostMeters);
        var last = Place.Around[level - 1].Posts - 1;
        var around = new List<Vertex>();
        Side(fine(column, row - 1), column, row, 1, 0);
        Side(fine(column + 1, row), column + 1, row, 0, 1);
        Side(fine(column, row + 1), column + 1, row + 1, -1, 0);
        Side(fine(column - 1, row), column, row + 1, 0, -1);
        var (a, c) = (Post(level, column, row, tone), Post(level, column + 1, row + 1, tone));
        var middle = new Vertex((a.Position + c.Position) / 2, AirMark * Vector3.Normalize(a.Normal + c.Normal), a.Color);
        for (var i = 0; i < around.Count; i++) mesh.AddRange([middle, around[i], around[(i + 1) % around.Count]]);

        void Side(bool shared, int c0, int r0, int stepColumn, int stepRow)
        {
            for (var i = 0; i < (shared ? ratio : 1); i++)
            {
                // A corner of this cell takes the finer grid's post wherever that grid has one: the two may differ in height.
                var (fc, fr) = (((c0 - offset) * ratio) + (i * stepColumn), ((r0 - offset) * ratio) + (i * stepRow));
                around.Add(fc >= 0 && fr >= 0 && fc <= last && fr <= last ? Post(level - 1, fc, fr, tone) : Post(level, c0, r0, tone));
            }
        }
    }

    private Vertex Post(int level, int column, int row, bool tone)
    {
        // A post on the finer grid's border belongs to that grid, so that every triangle around it meets there.
        if (level > 0)
        {
            var (inner, outer) = (Place.Around[level - 1], Place.Around[level]);
            var (fc, fr) = (((column * outer.PostMeters) - Half(level) + Half(level - 1)) / inner.PostMeters, ((row * outer.PostMeters) - Half(level) + Half(level - 1)) / inner.PostMeters);
            if (fc >= 0 && fr >= 0 && fc <= inner.Posts - 1 && fr <= inner.Posts - 1) return Post(level - 1, (int)fc, (int)fr, tone);
        }

        var (step, last) = (Place.Around[level].PostMeters, Place.Around[level].Posts - 1);
        var (w, e, n, s) = (Math.Max(0, column - 1), Math.Min(last, column + 1), Math.Max(0, row - 1), Math.Min(last, row + 1));
        var slopeEast = (Up(level, e, row) - Up(level, w, row)) / ((e - w) * step);
        var slopeNorth = (Up(level, column, n) - Up(level, column, s)) / ((s - n) * step);
        return new(Geometry.World((float)((column * step) - Half(level)), (float)(Half(level) - (row * step)), Up(level, column, row)),
            AirMark * Vector3.Normalize(Geometry.World(-(float)slopeEast, -(float)slopeNorth, 1)), Toned(PebbleLayout.GroundColor, tone && _tone[level + 1] is { } picture ? picture[(row * (last + 1)) + column] : (byte)0));
    }

    private double Half(int level) => (Place.Around[level].Posts - 1) / 2 * Place.Around[level].PostMeters;

    private float Up(int level, int column, int row) => _up[level][(row * Place.Around[level].Posts) + column];

    private static Vector3 Toned(Vector3 color, byte tone) => tone == 0 ? color : color * (tone / 128f);

    private sealed record Description(string Schema, string Id, string Access, double Radius, Anchor Anchor, StartPoint Start, string Tile, string TileTone, string TileToneSha256, Level[] Levels);

    private sealed record StartPoint(double EastMeters, double NorthMeters, double ElevationMeters);

    private sealed record Anchor(double LatitudeDeg, double LongitudeDegEast, double ElevationMeters);

    private sealed record Level(string File, string Sha256, int Posts, double PostMeters, string? Tone = null, string? ToneSha256 = null);

    private sealed record Square(int Columns, int Rows, string Sha256, int NoDataPixels, Source Source, Anchor Anchor, KnownFrame LocalFrame);

    private sealed record Source(string ProductId);
}

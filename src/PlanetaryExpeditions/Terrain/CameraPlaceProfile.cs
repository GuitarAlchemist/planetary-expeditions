using System.Collections.Immutable;

namespace PlanetaryExpeditions;

/// <summary>A file the app knows by its exact bytes, not by what the file says of itself.</summary>
internal sealed record CameraPlaceFile(string Name, int Bytes, string Sha256)
{
    public PinnedFile Pinned => new(Name, new PinnedForm(Bytes, Sha256));
}

/// <summary>A coarser grid around the square, and the mask that says where each of its posts comes from.</summary>
internal sealed record PinnedGrid(CameraPlaceFile Heights, CameraPlaceFile Source, int Posts, double PostMeters);

/// <summary>
/// What a place says of areas of its product that nobody may read. There is no default: <see cref="Unstated"/> is refused,
/// so that a place cannot forget to speak.
/// </summary>
internal enum ProvenanceStatement
{
    Unstated,

    /// <summary>Said by the profile for a description that has no such field. A description that has one is then refused.</summary>
    NothingRefused,

    /// <summary>Said by the profile and by the description, in the same terms.</summary>
    Refuses,
}

/// <summary>An area of the product, ends included, that is known to be wrong. Another source stands in for it, and every mask says so.</summary>
/// <param name="Posts">How many posts of each grid lie in it, finest grid first.</param>
internal sealed record RefusedArea(string Product, int FirstRow, int LastRow, int FirstColumn, int LastColumn, ImmutableArray<int> Posts, string Reason);

/// <summary>
/// What the app itself knows of a place that is only looked at: constants, and nothing that can change while it runs.
/// It is sealed: only its own parts, one file a place, can make one. Nobody else can build, copy with a change or alter one.
/// It has no limits to set: how close the camera may come belongs to <see cref="PlaceCamera"/>, the same everywhere.
/// </summary>
internal sealed partial class CameraPlaceProfile
{
    private CameraPlaceProfile()
    {
    }

    public string Id { get; private init; } = null!;

    public string Title { get; private init; } = null!;

    public string Product { get; private init; } = null!;

    public CameraPlaceFile Description { get; private init; } = null!;

    public CameraPlaceFile SquareDescription { get; private init; } = null!;

    public CameraPlaceFile Square { get; private init; } = null!;

    /// <summary>Finest first.</summary>
    public ImmutableArray<PinnedGrid> Around { get; private init; }

    /// <summary>Of the square, in the source product.</summary>
    public int FirstColumn { get; private init; }

    public int FirstRow { get; private init; }

    public int Columns { get; private init; }

    public int Rows { get; private init; }

    public int AnchorColumn { get; private init; }

    public int AnchorRow { get; private init; }

    public MarsLocation Anchor { get; private init; }

    public double ElevationMeters { get; private init; }

    /// <summary>Of the square's north-west post, in metres from the anchor. Rows go south.</summary>
    public double FirstEast { get; private init; }

    public double FirstNorth { get; private init; }

    public double EastPerColumn { get; private init; }

    public double NorthPerRow { get; private init; }

    /// <summary>The post under the opening view, in the square. It need not be the anchor.</summary>
    public int OpeningColumn { get; private init; }

    public int OpeningRow { get; private init; }

    public double OpeningEast { get; private init; }

    public double OpeningNorth { get; private init; }

    public double OpeningReliefElevation { get; private init; }

    /// <summary>Metres above the relief under the opening view.</summary>
    public float StartUp { get; private init; }

    /// <summary>Where the opening view faces, in degrees from north.</summary>
    public float Bearing { get; private init; }

    public float Climb { get; private init; }

    /// <summary>Every place must say one or the other of the last two.</summary>
    public ProvenanceStatement Provenance { get; private init; }

    public ImmutableArray<RefusedArea> Refused { get; private init; } = [];

    /// <summary>Every file this place may read. Anything else beside them is not part of it.</summary>
    public IEnumerable<CameraPlaceFile> Files => [Description, SquareDescription, Square, .. Around.SelectMany(g => (CameraPlaceFile[])[g.Heights, g.Source])];
}

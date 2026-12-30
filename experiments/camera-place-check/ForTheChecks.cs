// Parts of the app's two sealed classes that only this check compiles. The app has none of this.
using System.Collections.Immutable;

namespace PlanetaryExpeditions;

/// <summary>A profile laid open, so that the checks can falsify one.</summary>
internal sealed record Draft(
    string Id, string Title, string Product, CameraPlaceFile Description, CameraPlaceFile SquareDescription, CameraPlaceFile Square,
    ImmutableArray<PinnedGrid> Around, int FirstColumn, int FirstRow, int Columns, int Rows, int AnchorColumn,
    int AnchorRow, MarsLocation Anchor, double ElevationMeters, double FirstEast, double FirstNorth, double EastPerColumn,
    double NorthPerRow, int OpeningColumn, int OpeningRow, double OpeningEast, double OpeningNorth, double OpeningReliefElevation,
    float StartUp, float Bearing, float Climb, ProvenanceStatement Provenance, ImmutableArray<RefusedArea> Refused);

internal sealed partial class CameraPlaceProfile
{
    public Draft Open() => new(Id, Title, Product, Description, SquareDescription, Square, Around, FirstColumn, FirstRow, Columns, Rows, AnchorColumn, AnchorRow, Anchor, ElevationMeters, FirstEast, FirstNorth, EastPerColumn, NorthPerRow, OpeningColumn, OpeningRow, OpeningEast, OpeningNorth, OpeningReliefElevation, StartUp, Bearing, Climb, Provenance, Refused);

    public static CameraPlaceProfile Forge(Draft d) => new()
    {
        Id = d.Id, Title = d.Title, Product = d.Product, Description = d.Description,
        SquareDescription = d.SquareDescription, Square = d.Square, Around = d.Around, FirstColumn = d.FirstColumn,
        FirstRow = d.FirstRow, Columns = d.Columns, Rows = d.Rows, AnchorColumn = d.AnchorColumn,
        AnchorRow = d.AnchorRow, Anchor = d.Anchor, ElevationMeters = d.ElevationMeters, FirstEast = d.FirstEast,
        FirstNorth = d.FirstNorth, EastPerColumn = d.EastPerColumn, NorthPerRow = d.NorthPerRow, OpeningColumn = d.OpeningColumn,
        OpeningRow = d.OpeningRow, OpeningEast = d.OpeningEast, OpeningNorth = d.OpeningNorth, OpeningReliefElevation = d.OpeningReliefElevation,
        StartUp = d.StartUp, Bearing = d.Bearing, Climb = d.Climb, Provenance = d.Provenance, Refused = d.Refused,
    };
}

internal sealed partial class CameraPlace
{
    public static CameraPlace LoadForChecks(string path, params ImmutableArray<CameraPlaceProfile> known) => Load(path, known);
}

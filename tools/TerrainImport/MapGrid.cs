namespace PlanetaryExpeditions.TerrainImport;

/// <summary>
/// The mosaic's pixel grid: equirectangular on a sphere, true scale at the equator, planetocentric latitude, longitude
/// positive east. Column grows east and row grows south. Whole numbers are pixel corners, so a centre is at + 0.5.
/// </summary>
internal sealed record MapGrid(double Radius, double PixelSize, double WestEdge, double NorthEdge, int Columns, int Rows)
{
    private double MetersPerDegree => Radius * Math.PI / 180;

    public (double Column, double Row) ToPixel(double latitude, double longitude) =>
        (((longitude * MetersPerDegree) - WestEdge) / PixelSize, (NorthEdge - (latitude * MetersPerDegree)) / PixelSize);

    public (double Latitude, double Longitude) ToGeographic(double column, double row) =>
        ((NorthEdge - (row * PixelSize)) / MetersPerDegree, (WestEdge + (column * PixelSize)) / MetersPerDegree);

    public bool Contains(double column, double row) => column >= 0 && column < Columns && row >= 0 && row < Rows;
}

/// <summary>
/// Local metres east and north of an anchor. The map stretches east-west distances by 1 / cos(latitude), so a pixel
/// that is 1 m wide on the map is only about 0.95 m wide on the ground at Jezero.
/// </summary>
internal sealed record LocalFrame(double Radius, double AnchorLatitude, double AnchorLongitude)
{
    private double MetersPerDegree => Radius * Math.PI / 180;

    private double EastScale => MetersPerDegree * Math.Cos(double.DegreesToRadians(AnchorLatitude));

    public (double East, double North) ToLocal(double latitude, double longitude) =>
        ((longitude - AnchorLongitude) * EastScale, (latitude - AnchorLatitude) * MetersPerDegree);

    public (double Latitude, double Longitude) ToGeographic(double east, double north) =>
        (AnchorLatitude + (north / MetersPerDegree), AnchorLongitude + (east / EastScale));
}

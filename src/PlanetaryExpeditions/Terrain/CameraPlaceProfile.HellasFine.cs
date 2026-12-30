namespace PlanetaryExpeditions;

internal sealed partial class CameraPlaceProfile
{
    /// <summary>The same place as <see cref="Hellas"/>, with one more grid: a post every 2 m out to 600 m, so that the walls of the pit are
    /// drawn from the product's own heights and not from means 20 m apart. PROPOSAL, on hold: only the menu, off by default, and the checks open it.</summary>
    public static CameraPlaceProfile HellasFine { get; } = new()
    {
        Id = "hellas-rubans-2m", Title = "HELLAS, BANDED TERRAIN", Product = "DTEEC_025437_1410_025147_1410_U01",
        Description = new("hellas-rubans-2m-camera.json", 1697, "21506eaee30c5d135b4a02a76fbe8440de6244f0f9b49e35d89684ea9f124d82"),
        SquareDescription = new("hellas-rubans-512.json", 2003, "92cfe835b98b5e75d7f9decc5cd8b53bfcf1d332c51e9f67e26d601b63435d23"),
        Square = new("hellas-rubans-512.f32", 1048576, "79edd5d7a7b26c59b8a09d1f53e8860f66d1f5c3bfad4186377458ece6bc7129"),
        Around =
        [
            new(new("hellas-rubans-f.f32", 1444804, "90cc572ff423ad3e9e2b7c390164c6cf562d2b1f8654eb870aad4312d9a64fd8"),
                new("hellas-rubans-f-source.u8", 361201, "6d4509079554d9aa3dc222c5b7fe18e05df3d6031c989c1432aca1474ff5e12b"), 601, 2),
            new(new("hellas-rubans-a.f32", 643204, "b95ad8ce901a74241e478b4bfce2aa83f2347528c0ed595a2f7552677c23939a"),
                new("hellas-rubans-a-source.u8", 160801, "9d5f639df26d8453096d979ae78706f2764706d2dae48811d3c49542561cdd5d"), 401, 20),
            new(new("hellas-rubans-b.f32", 1444804, "74d1a652c28d9e36cfcab9b01fcd725e3b5aae1abede273433ec2f90b622c620"),
                new("hellas-rubans-b-source.u8", 361201, "fed1ac966dc2ebdc1799110a01fb3dba2cc751c5db9855e0eff43efdf440e410"), 601, 100),
            new(new("hellas-rubans-c.f32", 362404, "b5a05b1ce7ca4f919889c6e6a2809a3d1f2becee13463bd18dfd04df576e637a"),
                new("hellas-rubans-c-source.u8", 90601, "31a38ebdb0573cdfaca9d08be9ba04ffc027dd4cf4f99e7a3da7930731093d1e"), 301, 1000),
        ],
        FirstColumn = 3439, FirstRow = 6089, Columns = 512, Rows = 512, AnchorColumn = 256, AnchorRow = 256,
        Anchor = new(-38.36973598350032, 55.295559211084566), ElevationMeters = -7284.37,
        FirstEast = -204.6823468487532, FirstNorth = 261.067281802801, EastPerColumn = 0.7995404173779422, NorthPerRow = -1.0197940695421914,
        OpeningColumn = 424, OpeningRow = 78, OpeningEast = 134.3227901194943, OpeningNorth = 181.52334437851007, OpeningReliefElevation = -7288.57,
        StartUp = 14, Bearing = 140, Climb = -5,
        Provenance = ProvenanceStatement.NothingRefused
    };
}

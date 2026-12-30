namespace PlanetaryExpeditions;

internal sealed partial class CameraPlaceProfile
{
    /// <summary>Olympus Mons near Pangboche crater. The camera opens over the anchor.</summary>
    public static CameraPlaceProfile Pangboche { get; } = new()
    {
        Id = "olympus-pangboche", Title = "OLYMPUS MONS, NEAR PANGBOCHE CRATER", Product = "DTEEC_005533_1975_005388_1975_A01",
        Description = new("olympus-pangboche-camera.json", 1887, "99b65736f61ae2e0f4bd620bac860772f030d3d19221a97a6efd4256641f24a0"),
        SquareDescription = new("olympus-pangboche-512.json", 1659, "0e4448c9e7103fa14ae1c812d80de07e4f1c64f18de87fafbf092bfbae5e9ff6"),
        Square = new("olympus-pangboche-512.f32", 1048576, "fc1eb047a079cf82c5c8d24bada3912e4f323d6c8d455b6f3af1f2847906eabd"),
        Around =
        [
            new(new("olympus-pangboche-a.f32", 643204, "25fc3b61c111849b269e326120e9ea8cfad51447dd0c011dfd2f3f5f620f7373"),
                new("olympus-pangboche-a-source.u8", 160801, "5d9c49997bf55257743677317b89797edadba03ed55ec5a38249e651700f492c"), 401, 20),
            new(new("olympus-pangboche-b.f32", 1444804, "e75755c698421e6209a09f636c498224489dcde163e71c52063c5730e97f474d"),
                new("olympus-pangboche-b-source.u8", 361201, "0e754b272b63e1f6f29ebc39ad1be3383ae05a6d61b34d8ccbd4e943aabf5d34"), 601, 100),
            new(new("olympus-pangboche-c.f32", 362404, "f8a06f9fc3f579197917dd06b68d396c9bbb02b860ea26be7009d8f9f2683df5"),
                new("olympus-pangboche-c-source.u8", 90601, "dfaf6b15069a8af7349e67fd7edd1784e5cd9ffdd0f6494fad08c27374bbe706"), 301, 1000),
        ],
        FirstColumn = 4222, FirstRow = 9005, Columns = 512, Rows = 512, AnchorColumn = 256, AnchorRow = 256,
        Anchor = new(17.33666707337123, 226.68020481936415), ElevationMeters = 21173.56,
        FirstEast = -247.71820546640723, FirstNorth = 259.50755706407256, EastPerColumn = 0.9676492401031532, NorthPerRow = -1.0137013947815334,
        OpeningColumn = 256, OpeningRow = 256, OpeningEast = 0, OpeningNorth = 0, OpeningReliefElevation = 21173.56,
        StartUp = 14, Bearing = 334, Climb = -6,
        Provenance = ProvenanceStatement.NothingRefused
    };
}

namespace PlanetaryExpeditions;

internal sealed partial class CameraPlaceProfile
{
    /// <summary>The layered terrain of Galle crater, at the edge of Argyre. PROPOSAL, on hold: the app does not open it, only the checks do.
    /// Its product holds a hill that is not there, 6 km away: that area is refused, and MOLA stands in for it.</summary>
    public static CameraPlaceProfile Argyre { get; } = new()
    {
        Id = "argyre-galle", Title = "ARGYRE, GALLE CRATER", Product = "DTEEC_003156_1280_002655_1280_A01",
        Description = new("argyre-galle-camera.json", 1752, "2560a6dd4119bf3bab4d3415ca7bcafb89a236ccfc62e77efeca492afcfd65aa"),
        SquareDescription = new("argyre-galle-512.json", 2007, "cb825edcce1052c290336b3fa0ed0e3f93afec2fc1527633cdb7442dd1812ed2"),
        Square = new("argyre-galle-512.f32", 1048576, "ae63f768f3c3be8077ef130f7d18bb97628048bdfc811bbaf8a353a8f66230a0"),
        Around =
        [
            new(new("argyre-galle-a.f32", 643204, "a959cf60887195adb5b8fe5f8ad8174572b4b86bcc6d77d50d0c09c427a21546"),
                new("argyre-galle-a-source.u8", 160801, "c4492b464085bf8fa3cfd212fb0d256c8968705b3738ab28e96bb1f2882e4b29"), 401, 20),
            new(new("argyre-galle-b.f32", 1444804, "37efeb632ff492e622013701ce7d73b4dd8b12f1c9fbf0f7e4991a0b9ee97f24"),
                new("argyre-galle-b-source.u8", 361201, "452ee7e196c1ef37fc6fb5690182a0c0efe5a240fe32c760eb6d2fd4fadf674d"), 601, 100),
            new(new("argyre-galle-c.f32", 362404, "7d59130b06af1be0dd4aa71dc60ee5295c1f70f287e8c9c1ebfb420541564a69"),
                new("argyre-galle-c-source.u8", 90601, "c0f633dffa1e1c6f946b7f48003a76ffa610afe2bc0ce0f10a226997e432541f"), 301, 1000),
        ],
        FirstColumn = 4504, FirstRow = 1504, Columns = 512, Rows = 512, AnchorColumn = 256, AnchorRow = 256,
        Anchor = new(-51.69050314340277, 329.9967004300025), ElevationMeters = -2623.8,
        FirstEast = -180.3694334087773, FirstNorth = 290.96109912859254, EastPerColumn = 0.7045680992530363, NorthPerRow = -1.1365667934710646,
        OpeningColumn = 214, OpeningRow = 316, OpeningEast = -29.591860168627523, OpeningNorth = -68.19400760826387, OpeningReliefElevation = -2631.05,
        StartUp = 14, Bearing = 285, Climb = 3,
        Provenance = ProvenanceStatement.Refuses,
        Refused =
        [
            new("DTEEC_003156_1280_002655_1280_A01", 6816, 7999, 7584, 8127, [0, 52, 2], "false hill of the producer, absent from the photo and from MOLA: never read, MOLA instead, mask 0"),
        ]
    };
}

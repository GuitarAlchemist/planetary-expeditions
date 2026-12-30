using System.Collections.Immutable;

namespace PlanetaryExpeditions;

internal sealed partial class CameraPlace
{
    // Three sealed profiles, and no way to hand it a fourth. The ordinary door, Load, still opens Pangboche alone.
    private static readonly ImmutableArray<CameraPlaceProfile> OnTheMenu = [CameraPlaceProfile.Pangboche, CameraPlaceProfile.Hellas, CameraPlaceProfile.Argyre, CameraPlaceProfile.ArgyreFine, CameraPlaceProfile.HellasFine];

    /// <summary>For the menu of the places, which is off by default: Hellas and Argyre are on hold.</summary>
    internal static CameraPlace LoadForTheMenu(string path, CancellationToken stop = default) => Load(path, OnTheMenu, stop);
}

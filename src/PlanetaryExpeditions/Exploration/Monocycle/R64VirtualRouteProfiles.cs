using System.Numerics;
namespace PlanetaryExpeditions;

// Immutable, exact R6.4 local virtual route profile. No arbitrary coordinates,
// physics admission, live relocation, speed increase or implicit opt-in.
internal enum R64VirtualRouteProfile { Park2, South10 }
internal static class R64VirtualRouteProfiles
{
    // Local G-only opt-in, not a manual/remote speed setting.
    internal const string AutoSpeedFlag="PLANETARY_MONOWHEEL_R64_SOUTH10_AUTO_SPEED";
    internal static bool ReadAuto2(string? value)=>value switch
    {
        null or "" or "1"=>false,
        "2"=>true,
        _=>throw new InvalidDataException("R6.4 HOLD unknown SOUTH10 VIRTUAL AUTO speed")
    };
    internal const string Flag="PLANETARY_MONOWHEEL_R64_VIRTUAL_ROUTE";
    internal static R64VirtualRouteProfile Read(string? value)=>value switch
    {
        null or "" or "park2"=>R64VirtualRouteProfile.Park2,
        "south10"=>R64VirtualRouteProfile.South10,
        _=>throw new InvalidDataException("R6.4 HOLD unknown virtual route profile")
    };
    internal static Vector2 Center(R64VirtualRouteProfile profile)=>profile switch
    {
        R64VirtualRouteProfile.Park2=>new(42,34),
        // Reverse traversal of independently screened north strip, yaw 0.
        // Full 10m reservation remains inside native atlas (0.412m north margin).
        R64VirtualRouteProfile.South10=>new(50.0469017f,-244.5f),
        _=>throw new InvalidDataException("R6.4 unknown route profile")
    };
    internal static float Radius(R64VirtualRouteProfile profile)=>profile switch
    {
        R64VirtualRouteProfile.Park2=>2f,
        R64VirtualRouteProfile.South10=>10f,
        _=>throw new InvalidDataException("R6.4 unknown route profile")
    };
}

using System.Numerics;
using PlanetaryExpeditions;

// Synthetic parser/identity checks only. Does not admit geometry, terrain or a pilot.
internal static class R64VirtualRouteProfileCheck
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var value in new string?[] { null, "", "park2" })
            check(R64VirtualRouteProfiles.Read(value) == R64VirtualRouteProfile.Park2, "R64 explicit default stays Park2");
        check(R64VirtualRouteProfiles.Read("south10") == R64VirtualRouteProfile.South10, "R64 exact South10 opt-in");
        check(R64VirtualRouteProfiles.Center(R64VirtualRouteProfile.Park2) == new Vector2(42,34) &&
              R64VirtualRouteProfiles.Radius(R64VirtualRouteProfile.Park2) == 2f, "R64 Park2 immutable local centre and radius");
        check(R64VirtualRouteProfiles.Center(R64VirtualRouteProfile.South10) == new Vector2(50.0469017f,-244.5f) &&
              R64VirtualRouteProfiles.Radius(R64VirtualRouteProfile.South10) == 10f, "R64 South10 immutable local centre and radius");
        foreach (var value in new[] { "South10", "park2 ", "10", "../../other", "true" })
            check(Refused(() => R64VirtualRouteProfiles.Read(value)), "R64 refuses unknown route value");
        foreach (var value in new string?[] { null, "", "1" })
            check(!R64VirtualRouteProfiles.ReadAuto2(value), "R64 higher local auto cap default off");
        check(R64VirtualRouteProfiles.ReadAuto2("2"), "R64 exact higher local auto request");
        foreach (var value in new[] { "0", "2.0", "2 ", "20", "-1", "NaN", "true" })
            check(Refused(() => R64VirtualRouteProfiles.ReadAuto2(value)), "R64 refuses unknown auto speed value");
        check(Refused(() => R64VirtualRouteProfiles.Center((R64VirtualRouteProfile)99)) &&
              Refused(() => R64VirtualRouteProfiles.Radius((R64VirtualRouteProfile)99)), "R64 invalid typed route cannot fabricate placement");
        check(R64VirtualRouteProfiles.Flag == "PLANETARY_MONOWHEEL_R64_VIRTUAL_ROUTE" &&
              R64VirtualRouteProfiles.AutoSpeedFlag == "PLANETARY_MONOWHEEL_R64_SOUTH10_AUTO_SPEED", "R64 stable setting ids");
    }

    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }
}

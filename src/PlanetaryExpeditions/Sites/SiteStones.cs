using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The stones the bricks stand on Jezero's ground, for robots and the walker to stop at like at any other. They are invented, as the
/// ordinary scene's own rocks are; what is seen stops them. Without bricks this gives back the mesh's rocks as they are.
/// </summary>
internal static class SiteStones
{
    private static Vector3[]? _corners, _dunes;
    private static SolidRocks? _listed;

    /// <summary>Whether the small dunes are in the list too, for whoever stops at rocks. Off, everybody goes through them.</summary>
    public const string DunesVariable = "PLANETARY_DUNE_CONTACT";
    internal static bool Dunes => RobotSwitches.On(DunesVariable);

    public static void Found(SiteBricks site) => (_corners, _dunes, _listed) = (SolidRocks.Enabled ? [.. site.Stones.Select(v => v.Position)] : null, SolidRocks.Enabled && Dunes ? [.. site.Dunes.Select(v => v.Position)] : null, null);

    public static SolidRocks? With(SolidRocks? ofTheMesh, Func<float, float, float?>? ground)
    {
        if (ofTheMesh is null || ground is null) return ofTheMesh;
        if (_corners is { Length: > 0 } corners)
        {
            _corners = null;
            _listed = SolidRocks.From(corners, ground);
            Console.WriteLine($"SOLID ROCKS of the bricks: {_listed.Rocks.Count} listed, {_listed.Rocks.Count(RoverDrive.Stops)} of them stop the rover, {_listed.Scenery} lower ones are scenery.");
            if (_dunes is { Length: > 0 } dunes)
            {
                var sand = SolidRocks.Dunes(dunes, ground);
                _listed = _listed.And(sand);
                Console.WriteLine($"SOLID DUNES: {sand.Rocks.Count} square metres of small dunes carry the wheels and the walker, {sand.Rocks.Max(r => r.Height) * 100:F0} cm high at most.");
            }

            _dunes = null;
        }

        return _listed is null ? ofTheMesh : ofTheMesh.And(_listed);
    }
}

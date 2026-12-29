using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The stones the bricks stand on Jezero's ground, for the rover to stop at like at any other. They are invented, as the
/// ordinary scene's own rocks are; what is seen stops the wheel. Without bricks this gives back the mesh's rocks as they are.
/// </summary>
internal static class SiteStones
{
    private static Vector3[]? _corners;
    private static SolidRocks? _listed;

    public static void Found(SiteBricks site) => (_corners, _listed) = (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS")) ? null : [.. site.Stones.Select(v => v.Position)], null);

    public static SolidRocks? With(SolidRocks? ofTheMesh, Func<float, float, float?>? ground)
    {
        if (ofTheMesh is null || ground is null) return ofTheMesh;
        if (_corners is { Length: > 0 } corners)
        {
            _corners = null;
            _listed = SolidRocks.From(corners, ground);
            Console.WriteLine($"SOLID ROCKS of the bricks: {_listed.Rocks.Count} listed, {_listed.Rocks.Count(RoverDrive.Rocky.Stops)} of them stop the rover, {_listed.Scenery} lower ones are scenery.");
        }

        return _listed is null ? ofTheMesh : ofTheMesh.And(_listed);
    }
}

using System.Numerics;
using PlanetaryExpeditions.SceneReload;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>
/// A made-up 40 m ground patch that receives the shadows of one rock and a marker post, with a label saying what it
/// is. No planetary data.
/// </summary>
internal static class TestScene
{
    private const int HalfSize = 20;
    private const float Cell = 0.5f;

    public static Stage Stage { get; } = new(
        "Planetary Expeditions - synthetic test patch, not Mars terrain",
        Eye: World(east: 11, north: -15, up: 9),
        Target: World(east: 0, north: 0, up: 0.5f),
        ViewDistance: 200,
        ShadowCenter: Vector3.Zero,
        ShadowRadius: 30, // encloses the patch, corner to corner, and what stands on it
        Build);

    private static StageMesh Build(LandingMarker marker)
    {
        var mesh = new List<Vertex>();
        AddGround(mesh);

        AddBlock(mesh, east: 3, north: 5, GroundHeight(3, 5), new Vector3(2.4f, 2.2f, 2f), yaw: 0.4f, new Vector3(0.45f, 0.45f, 0.47f));
        AddMarkerPost(mesh, marker, GroundHeight((float)marker.East, (float)marker.North));

        AddLabel(mesh, "SYNTHETIC TEST PATCH", row: 0);
        AddLabel(mesh, "NOT MARS TERRAIN", row: 1);
        return new([.. mesh]);
    }

    private static float GroundHeight(float east, float north) =>
        (0.18f * MathF.Sin(0.55f * east) * MathF.Cos(0.45f * north)) + (0.06f * MathF.Sin((1.3f * east) + (0.9f * north)));

    /// <summary>The bumpy ground, in a 2 m checker so nobody takes it for measured terrain.</summary>
    private static void AddGround(List<Vertex> mesh)
    {
        const int steps = (int)(2 * HalfSize / Cell);
        for (var i = 0; i < steps; i++)
        {
            for (var j = 0; j < steps; j++)
            {
                var east = -HalfSize + (i * Cell);
                var north = -HalfSize + (j * Cell);
                var shade = ((i / 4) + (j / 4)) % 2 == 0 ? 0.30f : 0.38f;
                var color = new Vector3(shade);
                AddQuad(mesh,
                    GroundVertex(east, north, color),
                    GroundVertex(east + Cell, north, color),
                    GroundVertex(east + Cell, north + Cell, color),
                    GroundVertex(east, north + Cell, color));
            }
        }
    }

    private static Vertex GroundVertex(float east, float north, Vector3 color)
    {
        const float d = 0.05f;
        var slopeEast = (GroundHeight(east + d, north) - GroundHeight(east - d, north)) / (2 * d);
        var slopeNorth = (GroundHeight(east, north + d) - GroundHeight(east, north - d)) / (2 * d);
        var normal = Vector3.Normalize(World(-slopeEast, -slopeNorth, 1));
        return new Vertex(World(east, north, GroundHeight(east, north)), normal, color);
    }
}

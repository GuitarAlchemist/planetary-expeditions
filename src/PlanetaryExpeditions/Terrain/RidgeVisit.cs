using System.Globalization;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>One independent walking-only ridge startup. The context and optional procedural rock
/// study are visual features, not collision or a Jezero mission teleport. This module keeps
/// provenance, stage preparation and the CPU preflight on the same startup path.</summary>
internal sealed class RidgeVisit
{
    private readonly Vertex[]? _context;
    private readonly bool _proceduralRocks;

    private RidgeVisit(TerrainTile tile, Stage stage, Vertex[]? context, bool proceduralRocks)
        => (Tile, Stage, _context, _proceduralRocks) = (tile, stage, context, proceduralRocks);

    internal TerrainTile Tile { get; }
    internal Stage Stage { get; }

    internal static string? MissionConflict()
    {
        // Existing mission assets and procedural dust paths are anchored at Jezero, not the ridge.
        foreach (var name in new[] { "PLANETARY_ROBOT_ASSETS", "PLANETARY_MOON_FIXTURE" })
            if (Environment.GetEnvironmentVariable(name) is not null) return name;
        foreach (var name in new[] { "PLANETARY_MOON_DESTINATIONS", "PLANETARY_TELESCOPE",
            "PLANETARY_TELESCOPE_SMOKE", "PLANETARY_DRONE_SMOKE", "PLANETARY_MOON_DESTINATION_SMOKE",
            "PLANETARY_EXPLORE_SMOKE", DustDevil.Variable, DroneRecipe.Variable, DroneVideo.Variable })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value && value != "0") return name;
        return null;
    }

    // Load and validate everything before opening GLFW, including the visual-only native context.
    internal static RidgeVisit Load(string patchPath, string? contextPath, int? rockSeed)
    {
        var tile = TerrainTile.Load(patchPath);
        var stage = tile.RidgePatchStage(rockSeed);
        var context = contextPath is null ? null : TerrainTile.Load(contextPath).BuildRidgeContext(tile);
        var location = tile.GeographicAnchor.Offset(stage.Eye.X, -stage.Eye.Z);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"RIDGE provisional CTX 20m posts; approx {location.Latitude:F6} N {location.Longitude:F6} E; walking only, R reset, F2 capture, Escape exit; {(context is null ? "no distant terrain" : "native CTX visual-only context")}; no flight."));
        return new RidgeVisit(tile, stage, context, rockSeed is not null);
    }

    /// <summary>Use the real prepared stage, but build its mesh without opening a window.</summary>
    internal void Preflight(LandingMarker marker)
    {
        var mesh = Stage.BuildMesh(marker);
        Console.WriteLine(!_proceduralRocks
            ? $"RIDGE preflight: {mesh.Vertices.Length / 3} native triangles, no window."
            : $"RIDGE preflight: {mesh.Vertices.Length / 3} total triangles (native and procedural), no window.");
        ReportContext();
    }

    /// <summary>The existing distant renderer receives the native context once; walking stays on Stage.Ground.</summary>
    internal void UploadContext(VulkanRenderer renderer)
    {
        if (_context is null) return;
        renderer.SetDistant(renderer.Upload(_context));
        ReportContext();
    }

    private void ReportContext()
    {
        if (_context is not null)
            Console.WriteLine($"RIDGE context: {_context.Length / 3} visual-only native triangles, no collision.");
    }
}

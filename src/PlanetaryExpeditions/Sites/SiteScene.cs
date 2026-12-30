using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>What gives the ground of a place its light and its air.</summary>
internal enum SiteLook
{
    /// <summary>The ordinary ground under the plain sky: no dust in the air, for the places whose air nobody chose.</summary>
    Plain,

    /// <summary>The air of Mars at the place's own height.</summary>
    ThinAir,

    /// <summary>The site bricks, in the dusty air they were judged in.</summary>
    Bricks,
}

/// <summary>
/// One place, read and checked, before the graphics card knows of it. It holds nothing of Jezero's scene. A place of
/// another kind needs only this: triangles, a sun, an eye and what to say.
/// </summary>
internal sealed class SiteScene
{
    public required string Id { get; init; }

    /// <summary>The ground near the eye, in metres east, up and south of the place's own anchor.</summary>
    public required Vertex[] Near { get; init; }

    /// <summary>What lies beyond, drawn first with its own depth. Null: the ground ends with the tile.</summary>
    public Vertex[]? Around { get; init; }

    public required ISiteView View { get; init; }

    public required LightingSettings Sun { get; init; }

    /// <summary>The middle and the radius of the shadow map for an eye and a map of so many texels.</summary>
    public required Func<Vector3, int, (Vector3 Center, float Radius)> Shadow { get; init; }

    public SiteLook Look { get; init; }

    /// <summary>With <see cref="SiteLook.Bricks"/>: no dust drawn in the air. For a place far above the dust, where Jezero's haze would be false.</summary>
    public bool ClearAir { get; init; }

    /// <summary>Metres above the areoid of the anchor. Only <see cref="SiteLook.ThinAir"/> asks.</summary>
    public double AnchorElevation { get; init; }

    public SiteBricks? Bricks { get; init; }

    /// <summary>With <see cref="Bricks"/>: a square measured from the ground, drawn where <see cref="Near"/> has none.</summary>
    public MeasuredGround? Measured { get; init; }

    /// <summary>Where the settings of the bricks are, for the live tuner.</summary>
    public string? BricksFolder { get; init; }

    /// <summary>What the ground wears beyond its relief, or null. Its ground is then <see cref="Near"/>.</summary>
    public SiteDress? Dress { get; init; }

    /// <summary>What the picture must say of itself, in English or in French: where, what one may do, what is real, what is not.</summary>
    public required Func<bool, string[]> Lines { get; init; }

    /// <summary>What it opened without, though it was delivered with it. Null: it wears everything.</summary>
    public MissingDress? Missing { get; init; }
}

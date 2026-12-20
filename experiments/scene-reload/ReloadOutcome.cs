namespace PlanetaryExpeditions.SceneReload;

/// <summary>The result of one check: exactly one of the three cases below.</summary>
internal union ReloadOutcome(Applied, Rejected, Unchanged);

internal sealed record Applied(int Revision);
internal sealed record Rejected(string Reason);
internal sealed record Unchanged;

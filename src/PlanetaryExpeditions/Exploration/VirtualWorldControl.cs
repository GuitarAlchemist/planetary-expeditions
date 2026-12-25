namespace PlanetaryExpeditions;

/// <summary>Explicit destination command through the same existing scene transition, never desktop input.</summary>
internal sealed class VirtualWorldControl(Func<string,bool> select,Func<VirtualWorldControl.Observation> observe)
{
    internal sealed record Observation(string World,WalkCamera Camera,string Provenance,string? ShapeManifestSha256=null);
    internal Observation Observe()=>observe();
    internal (string Status,string Reason) Command(string? target,bool allowed)
    {
        if(!allowed||target is not ("mars" or "phobos" or "deimos"))return ("REFUSED","destination change unavailable or local mode active");
        if(Observe().World.Equals(target,StringComparison.OrdinalIgnoreCase))return ("APPLIED","already at requested environment; no reset");
        if(!select(target)||!Observe().World.Equals(target,StringComparison.OrdinalIgnoreCase))return ("REFUSED","existing destination or measured assets unavailable");
        return ("APPLIED","existing environment transition; rendered pixels not measured");
    }
}

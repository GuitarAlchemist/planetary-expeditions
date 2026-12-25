using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Mailbox adapter for the existing stationary virtual optical camera; no physical telescope or network.</summary>
internal sealed class VirtualTelescopeControl(TelescopePilot scope,Func<bool> open,Action close,Func<string,(Vector3 Direction,string Provenance)?> resolveTarget)
{
    internal sealed record Observation(bool Active,float[]? StationEyeM,float[]? Direction,float? Power,float? EffectivePower,float? VerticalFovRad,string? RequestedTarget,string? TargetProvenance);
    private string? requested,provenance;
    private Vector3? commandedDirection;
    internal Observation Observe()
    {
        if(!scope.Active||commandedDirection is {} direction&&direction!=scope.OpticalDirection)
        {requested=null;provenance=null;commandedDirection=null;}
        return scope.Active?new(true,Xyz(scope.StationEye!.Value),Xyz(scope.OpticalDirection),scope.Power,scope.EffectivePower,scope.OpticalField,requested,provenance):
            new(false,null,null,null,null,null,null,null);
        static float[] Xyz(Vector3 v)=>[v.X,v.Y,v.Z];
    }

    internal (string Status,string Reason) Command(string action,bool allowed,bool canOpen,float? heading=null,float? pitch=null,float? power=null,string? target=null)
    {
        static (string,string) Ok(string reason)=>("APPLIED",reason);
        static (string,string) No(string reason)=>("REFUSED",reason);
        if(!allowed)return No("local controls or another scene mode has priority");
        switch(action)
        {
            case "scope-open":
                if(scope.Active)return Ok("virtual scope already open");
                return canOpen&&open()&&scope.Active?Ok("stationary virtual telescope opened"):No("existing scope context refused");
            case "scope-close":
                if(!scope.Active)return Ok("virtual scope already closed");
                close();return scope.Active?No("existing scope close refused"):Ok("walking view restored");
            case "scope-power":
                return power is {} value&&scope.TrySetPower(value)?Ok("optical zoom target set; effective power eases normally"):No("scope inactive or power outside 6..1000");
            case "scope-aim":
                if(heading is not (>=0 and <360)||pitch is not (>=-89 and <=89)||!scope.Active)return No("scope inactive or invalid bearing");
                float yaw=float.DegreesToRadians(heading.Value),p=float.DegreesToRadians(pitch.Value);
                var (sin,cos)=MathF.SinCos(yaw);
                if(!scope.TryPointAt(Geometry.World(sin*MathF.Cos(p),cos*MathF.Cos(p),MathF.Sin(p))))return No("invalid optical direction");
                requested=null;provenance=null;commandedDirection=null;
                return Ok("absolute virtual optical bearing");
            case "scope-target":
                if(!scope.Active||target is null||resolveTarget(target) is not {} known||!scope.TryPointAt(known.Direction))return No("scope or explicitly loaded target unavailable");
                requested=target;provenance=known.Provenance;commandedDirection=scope.OpticalDirection;
                return Ok("known virtual target aim; visibility not verified");
            default:return No("unknown scope action");
        }
    }

    internal static (Vector3 Direction,string Provenance)? ModelTarget(TelescopePilot scope,string target,Vector3? rover,Vector3? heli)
    {
        if(scope.StationEye is not {} eye)return null;
        // Same staged chassis and solar aim offsets as the existing replay. This is an aim point,
        // not a guarantee the surface is visible from the operator's current station.
        Vector3? point=target switch
        {
            "rover" when rover is {} p=>p+new Vector3(0,.95f,0),
            "ingenuity" when heli is {} p=>p+new Vector3(.045f*1.08f,.47964f*1.08f,.09f*1.08f),
            _=>null
        };
        return point is {} known?(known-eye,"illustrative staged virtual robot; not registered NASA position or confirmed visibility"):null;
    }
}

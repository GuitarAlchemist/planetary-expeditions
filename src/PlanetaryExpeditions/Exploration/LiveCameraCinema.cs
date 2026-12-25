using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>Bounded, terrain-checked world-space camera rails. The same film spline, existing rover framing,
/// and native ground govern both presets. No scene, light or robot changes.</summary>
internal sealed class LiveCameraCinema
{
    internal const string Preset="rover-sweep-v1",TraversePreset="jezero-traverse-v1",MoonPreset="moon-panorama-v1", Sol91Preset="jezero-sol91-v1";
    internal const int TotalTicks=12*60,TraverseTicks=42*60;
    private readonly Func<int,ExploreView> sample;
    private readonly Vector3? rover,heli;
    private float remainder;
    public string PresetName {get;}
    public int DurationTicks {get;}
    public int Tick {get;private set;}
    public string State {get;private set;}="RUNNING";
    public string RouteSha256 {get;}
    public bool Active=>State=="RUNNING";
    private LiveCameraCinema(string preset,int duration,Func<int,ExploreView> sample,Vector3? rover,Vector3? heli,string hash)
        =>(PresetName,DurationTicks,this.sample,this.rover,this.heli,RouteSha256)=(preset,duration,sample,rover,heli,hash);

    private static bool Available(WalkCamera camera)=>camera.Ground is not null&&camera.Grounded&&
        CameraRailClearance.Finite(camera.Eye)&&CameraRailClearance.Finite(camera.Target)&&CameraRailClearance.Finite(camera.Direction);
    internal static LiveCameraCinema? Prepare(WalkCamera camera,Vector3 rover,Vector3? heli)
    {
        if(!Available(camera)||!CameraRailClearance.Finite(rover))return null;
        var ground=camera.Ground!;
        var keys=new List<ExploreView>{new(camera.Eye,camera.Target)};
        var radial=camera.Eye-rover;
        var bearing=MathF.Atan2(radial.X,-radial.Z);
        foreach(float seconds in new[]{0f,2.5f,5f,7.5f})
        {
            if(RoverCinema.View(ExploreAction.Sweep,seconds,rover,ground,bearing) is not {} shot)return null;
            keys.Add(shot);
        }
        var last=keys[^1];
        if(ground(last.Eye.X,-last.Eye.Z) is not {} h||!float.IsFinite(h))return null;
        keys[^1]=last with {Eye=last.Eye with {Y=h+WalkCamera.EyeHeight}};
        if(Vector3.Distance(keys[0].Eye,keys[1].Eye)>18)return null;
        var eye=new CameraRailCurve(keys.Select(k=>k.Eye).ToArray());
        var focus=keys[^1].Target;var initial=keys[0];
        if(eye.Length>36)return null;
        return Approve(Preset,TotalTicks,Sample,rover,heli,ground);
        ExploreView Sample(int tick)
        {
            var u=Math.Clamp(tick/(float)TotalTicks,0,1);
            var s=u*u*(3-2*u);
            if(tick<=0)return initial;
            var position=eye.At(s);
            var blend=Math.Clamp(tick/240f,0,1);blend=blend*blend*(3-2*blend);
            if(blend>=1)return new(position,focus);
            var from=initial.Target-initial.Eye;var to=focus-position;
            var aim=Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(from),Vector3.Normalize(to),blend));
            return new(position,position+aim*float.Lerp(from.Length(),to.Length(),blend));
        }
    }

    /// <summary>Original local terrain tour. A deterministic left/right corridor, not an orbit.
    /// Key heights come from the native terrain, with illustrative camera clearances and framing.</summary>
    internal static LiveCameraCinema? PrepareTraverse(WalkCamera camera,Vector3? rover,Vector3? heli)
    {
        if(!Available(camera))return null;
        var ground=camera.Ground!;
        var initial=new ExploreView(camera.Eye,camera.Target);
        var dir=camera.Direction;
        var horizontal=new Vector3(dir.X,0,dir.Z);
        if(horizontal.LengthSquared()<.1f)return null;
        var initialBearing=MathF.Atan2(dir.X,-dir.Z);
        var stops=new (float Forward,float Cross,float Clearance)[]
        {
            (5,7,1.10f),(17,11,1.35f),(30,14,2.20f),
            (44,9,4.8f),(57,2,5.5f),(65,-1,WalkCamera.EyeHeight)
        };
        var corridors=new List<(float Bearing,int Side,Vector3[] Keys,float Relief)>();
        // Rank a small deterministic set of headings by actual native elevation range;
        // this chooses a more varied known corridor, not a guessed geological label.
        foreach(float offset in new[]{0f,-35f,35f,-65f,65f})
            foreach(int sign in new[]{-1,1})
            {
                var bearing=initialBearing+float.DegreesToRadians(offset);
                var (sin,cos)=MathF.SinCos(bearing);
                var ahead=Geometry.World(sin,cos,0);var right=new Vector3(-ahead.Z,0,ahead.X);
                var keys=new List<Vector3>{initial.Eye};
                var elevations=new List<float>();
                bool supported=true;
                foreach(var stop in stops)
                {
                    var p=initial.Eye+ahead*stop.Forward+right*(sign*stop.Cross);
                    if(ground(p.X,-p.Z) is not {} h||!float.IsFinite(h)){supported=false;break;}
                    var middle=Vector3.Lerp(keys[^1],p,.5f);
                    if(ground(middle.X,-middle.Z) is not {} mid||!float.IsFinite(mid)){supported=false;break;}
                    elevations.Add(h);elevations.Add(mid);
                    keys.Add(p with {Y=h+stop.Clearance});
                }
                if(supported)corridors.Add((bearing,sign,[..keys],elevations.Max()-elevations.Min()));
            }
        foreach(var corridor in corridors.OrderByDescending(c=>c.Relief))
        {
            var bearing=corridor.Bearing;var side=corridor.Side;
            var eye=new CameraRailCurve(corridor.Keys);
            if(eye.Length is <60 or >100)continue;
            // Look directions follow scenery, not any actor: near-ground study, cross-field view,
            // rising horizon reveal, and a quiet return to standing-level framing.
            var aimKeys=new Vector3[]
            {
                dir,Aim(side*20,-11),Aim(-side*12,-9),Aim(side*13,-4),
                Aim(0,2),Aim(-side*18,4),Aim(0,-2)
            };
            var candidate=Approve(TraversePreset,TraverseTicks,Sample,rover,heli,ground);
            if(candidate is not null)return candidate;

            Vector3 Aim(float degrees,float pitch)
            {
                var yaw=bearing+float.DegreesToRadians(degrees);
                var p=float.DegreesToRadians(pitch);
                var (sin,cos)=MathF.SinCos(yaw);
                return Geometry.World(sin*MathF.Cos(p),cos*MathF.Cos(p),MathF.Sin(p));
            }
            ExploreView Sample(int tick)
            {
                if(tick<=0)return initial;
                var u=Math.Clamp(tick/(float)TraverseTicks,0,1);
                var s=u*u*(3-2*u);
                var position=eye.At(s);
                var segment=Math.Min((int)(u*(aimKeys.Length-1)),aimKeys.Length-2);
                var blend=u*(aimKeys.Length-1)-segment;blend=blend*blend*(3-2*blend);
                var direction=Vector3.Normalize(Vector3.Lerp(aimKeys[segment],aimKeys[segment+1],blend));
                var intro=Math.Clamp(u*6,0,1);intro=intro*intro*(3-2*intro);
                var target=position+direction*float.Lerp(Vector3.Distance(initial.Eye,initial.Target),2f,intro);
                return new(position,target);
            }
        }
        return null;
    }

    // Historical rover waypoint from scenes/mars/jezero/control-points.json (NASA M20 waypoints).
    // Only its geographic position is known; no claim of replaying Perseverance's historical track.
    internal static MarsLocation Sol91 => MarsLocation.JezeroSol91;
    internal static LiveCameraCinema? PrepareSol91(WalkCamera camera, MarsLocation anchor, Vector3? rover, Vector3? heli)
    {
        if (!Available(camera) || Math.Abs(anchor.Latitude-18.4447) > 1e-7 || Math.Abs(anchor.Longitude-77.4508) > 1e-7) return null;
        var ground = camera.Ground!;
        var initial = new ExploreView(camera.Eye,camera.Target);
        var offset = anchor.LocalOffsetTo(Sol91);
        float east = offset.X, north = offset.Y;
        var destination = Geometry.World(east,north,0);
        var horizontal = destination-(initial.Eye with {Y=0});
        float distance = horizontal.Length();
        if (distance < 1 || distance > 300 || ground(east,north) is not {} endHeight || !float.IsFinite(endHeight)) return null;
        if (ground(initial.Eye.X,-initial.Eye.Z) is not {} startHeight) return null;
        var heading = MathF.Atan2(horizontal.X,-horizontal.Z);
        var oldYaw = MathF.Atan2(camera.Direction.X,-camera.Direction.Z);
        var oldPitch = MathF.Asin(camera.Direction.Y);
        var yawDelta = MathF.IEEERemainder(heading-oldYaw,MathF.Tau);
        const int turnTicks = 480;
        int travelTicks = (int)MathF.Ceiling(distance/1.4f*1.5f*60);
        int duration = turnTicks+travelTicks;
        // Nominal walking-eye path over the actual native mesh. A missing sample fails preflight.
        return Approve(Sol91Preset,duration,Sample,rover,heli,ground);
        ExploreView Sample(int tick)
        {
            if(tick<=0) return initial;
            float t = Math.Clamp(tick/(float)turnTicks,0,1); t=t*t*(3-2*t);
            float u = Math.Clamp((tick-turnTicks)/(float)travelTicks,0,1); u=u*u*(3-2*u);
            var p = Vector3.Lerp(initial.Eye,destination,u);
            var height = ground(p.X,-p.Z) ?? float.NaN;
            p.Y = height+float.Lerp(initial.Eye.Y-startHeight,WalkCamera.EyeHeight,t);
            var pitch = float.Lerp(oldPitch,0,t); var yaw = oldYaw+yawDelta*t;
            var (sin,cos)=MathF.SinCos(yaw); var aim=Geometry.World(sin*MathF.Cos(pitch),cos*MathF.Cos(pitch),MathF.Sin(pitch));
            return new(p,p+aim*float.Lerp(Vector3.Distance(initial.Eye,initial.Target),2,t));
        }
    }
    internal static LiveCameraCinema? PrepareMoon(WalkCamera camera)
    {
        if(!Available(camera))return null;
        var initial=new ExploreView(camera.Eye,camera.Target);
        var dir=camera.Direction;var startYaw=MathF.Atan2(dir.X,-dir.Z);
        var startPitch=MathF.Asin(Math.Clamp(dir.Y,-1,1));
        // Existing moon display places Mars north at 22 degrees elevation (illustrative direction).
        // Sweep to the west then east of that view, return to a ground-and-Mars framing.
        const int duration=12*60;
        var north=startYaw-MathF.IEEERemainder(startYaw,MathF.Tau);
        var headings=new[]{startYaw,north-float.DegreesToRadians(40),north+float.DegreesToRadians(40),north};
        var pitches=new[]{startPitch,float.DegreesToRadians(8),float.DegreesToRadians(22),float.DegreesToRadians(12)};
        return Approve(MoonPreset,duration,Sample,null,null,camera.Ground!);
        ExploreView Sample(int tick)
        {
            if(tick<=0)return initial;
            float u=Math.Clamp(tick/(float)duration,0,1);
            // First and last segments are eased; duration is fixed and all angular steps preflight checked.
            var k=Math.Min((int)(u*3),2);var t=u*3-k;t=t*t*(3-2*t);
            var yaw=float.Lerp(headings[k],headings[k+1],t);var pitch=float.Lerp(pitches[k],pitches[k+1],t);
            var (sin,cos)=MathF.SinCos(yaw);var direction=Geometry.World(sin*MathF.Cos(pitch),cos*MathF.Cos(pitch),MathF.Sin(pitch));
            return new(initial.Eye,initial.Eye+direction);
        }
    }
    private static LiveCameraCinema? Approve(string preset,int duration,Func<int,ExploreView> sample,Vector3? rover,Vector3? heli,Func<float,float,float?> ground)
    {
        var provisional=new LiveCameraCinema(preset,duration,sample,rover,heli,"");
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> bytes=stackalloc byte[24];
        ExploreView? previous=null;
        for(int tick=0;tick<=duration;tick++)
        {
            var view=provisional.At(tick);
            if(!provisional.Clear(view,ground,previous))return null;
            BinaryPrimitives.WriteSingleLittleEndian(bytes,view.Eye.X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes[4..],view.Eye.Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes[8..],view.Eye.Z);
            BinaryPrimitives.WriteSingleLittleEndian(bytes[12..],view.Target.X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes[16..],view.Target.Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes[20..],view.Target.Z);
            digest.AppendData(bytes);
            previous=view;
        }
        return new(preset,duration,sample,rover,heli,Convert.ToHexStringLower(digest.GetHashAndReset()));
    }

    internal ExploreView At(int tick)=>sample(Math.Clamp(tick,0,DurationTicks));
    private bool Clear(ExploreView view,Func<float,float,float?> ground,ExploreView? previous)
    {
        if(!CameraRailClearance.Clear(view.Eye,view.Target,ground))return false;
        if(!EyeSupported(view.Eye))return false;
        var direction=Vector3.Normalize(view.Target-view.Eye);
        if(MathF.Abs(direction.Y)>MathF.Sin(float.DegreesToRadians(75)))return false;
        if(previous is {} prior)
        {
            if(Vector3.Distance(prior.Eye,view.Eye)>.12f||!EyeSupported(Vector3.Lerp(prior.Eye,view.Eye,.5f)))return false;
            if(Vector3.Dot(direction,Vector3.Normalize(prior.Target-prior.Eye))<MathF.Cos(float.DegreesToRadians(.65f)))return false;
        }
        return true;
        bool EyeSupported(Vector3 p)
        {
            if(ground(p.X,-p.Z) is not {} h||!float.IsFinite(h)||p.Y<h+.65f)return false;
            Vector2 xz=new(p.X,p.Z);
            // Conservative keep-out for the two placed models; not general mesh collision.
            if(rover is {} r&&Vector2.Distance(xz,new(r.X,r.Z))<2.5f)return false;
            return heli is not {} other||Vector2.Distance(xz,new(other.X,other.Z))>=1.25f;
        }
    }
    internal void Advance(WalkCamera camera,float seconds,bool canContinue)
    {
        if(!Active)return;
        if(!canContinue||camera.Ground is not {} ground||!float.IsFinite(seconds)||seconds<0){Stop("LOCAL_STOP");return;}
        remainder+=Math.Min(seconds,.1f)*60;
        int steps=Math.Min((int)remainder,6);
        remainder-=steps;
        for(int i=0;i<steps&&Tick<DurationTicks;i++)
        {
            var next=At(Tick+1);
            if(!Clear(next,ground,new(camera.Eye,camera.Target))){Stop("BLOCKED");return;}
            camera.SetView(next.Eye,next.Target);Tick++;
        }
        if(Tick==DurationTicks)State="COMPLETED";
    }
    internal void Stop(string reason){if(Active)State=reason;}
}

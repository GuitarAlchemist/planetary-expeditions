using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Bounded virtual sticks through the existing game simulation only.
/// One active command pulse, no desktop key injection, real vehicle connection, boost or persistent autopilot mutation.</summary>
internal sealed class VirtualRobotControl(RoverDrive? rover,DroneFlight? drone,Action enterRover,Action leaveRover)
{
    internal sealed record Vehicle(string Mode,float[] PositionM,float HeadingRad,string? Blocked=null,bool? Onboard=null);
    internal sealed record Pulse(string Kind,string State,int Tick,int TotalTicks,float[] StartPositionM,float[] LastCommandPositionM,float HorizontalDeltaM,float HorizontalTravelM,float VerticalDeltaM,string Outcome,IReadOnlyDictionary<string,int> Limits);
    internal sealed record Tour(float HeadingDegrees,float RequestedDistanceM,float PlannedDistanceM,float[] GoalXZ,float RemainingDistanceM,string PlanningLimit,string State,float HoldSecondsRemaining);
    internal sealed record Observation(Vehicle? Rover,Vehicle? Ingenuity,Pulse? Pulse,Tour? Traverse=null);
    private static string BlockedLanding=>SolidRocks.ForDrone?"virtual landing blocked above rover or rocks; move clear first":"virtual landing blocked above rover; move clear first";
    private string? kind;
    private string state="IDLE";
    private int tick,total;
    private double pending;
    private Vector3 startPosition,lastCommandPosition;
    private float horizontalTravel;
    private static readonly DroneFlight.MotionLimit[] DroneLimits=Enum.GetValues<DroneFlight.MotionLimit>();
    private readonly SortedDictionary<string,int> limits=new(StringComparer.Ordinal);
    private RoverDrive.Stick roverStick;
    private DroneFlight.Stick droneStick;
    private DroneFlight.TraversePlan? traverse;
    private float holdSeconds;
    private const int TourTicks=1800;
    private const float HoldSeconds=20;
    internal bool ActivePulse=>state=="RUNNING";
    internal Observation Observe()
    {
        if(ActivePulse&&(kind=="rover"&&rover?.Active!=true||kind=="drone"&&(drone?.Active!=true||drone.Mode==DroneFlight.FlightMode.Landing)))
            Cancel("MODE_CHANGED");
        return new(rover is null?null:new(rover.Active?"DRIVING":"PARKED",Xyz(rover.Position),rover.Heading,rover.Blocked.ToString()),
            drone is null?null:new(drone.Mode.ToString().ToUpperInvariant(),Xyz(drone.Position),drone.Yaw,Onboard:drone.Onboard),
            kind is null?null:PulseEvidence(),traverse is {} t&&drone is not null?new(t.HeadingDegrees,t.RequestedDistanceM,t.PlannedDistanceM,[t.Goal.X,t.Goal.Y],Vector2.Distance(t.Goal,new(drone.Position.X,drone.Position.Z)),t.Limit,state,holdSeconds):null);
        Pulse PulseEvidence()
        {
            var delta=lastCommandPosition-startPosition;var horizontal=new Vector2(delta.X,delta.Z).Length();
            bool horizontalRequested=kind=="rover"?roverStick.Forward!=0:traverse is not null||droneStick.Forward!=0||droneStick.Side!=0;
            var outcome=tick==0?"NO_COMMAND_TICKS":horizontalRequested&&horizontalTravel<.025f?"NO_HORIZONTAL_MOTION":
                horizontalTravel>.025f?"HORIZONTAL_MOTION":MathF.Abs(delta.Y)>.025f?"VERTICAL_MOTION":"NO_NET_TRANSLATION";
            return new(kind!,state,tick,total,Xyz(startPosition),Xyz(lastCommandPosition),horizontal,horizontalTravel,delta.Y,outcome,new SortedDictionary<string,int>(limits,StringComparer.Ordinal));
        }
        static float[] Xyz(Vector3 v)=>[v.X,v.Y,v.Z];
    }
    internal void Cancel(string reason){if(ActivePulse)state=reason;pending=0;holdSeconds=0;}
    private void FinishTraverse(string reason){Cancel(reason);holdSeconds=HoldSeconds;}
    private void Arm(string vehicle,int ticks,Vector3 position)
    {
        (kind,state,tick,total,pending)=(vehicle,"RUNNING",0,ticks,0);
        startPosition=lastCommandPosition=position;horizontalTravel=0;limits.Clear();traverse=null;holdSeconds=0;
    }
    private void Position(Vector3 p){horizontalTravel+=Vector2.Distance(new(p.X,p.Z),new(lastCommandPosition.X,lastCommandPosition.Z));lastCommandPosition=p;}
    private void Record(string reason){limits[reason]=limits.GetValueOrDefault(reason)+1;}

    internal (string Status,string Reason) Command(string action,bool allowed,bool canEnter,int forward=0,int side=0,int up=0,int turn=0,int ticks=0,string? view=null,float? heading=null,float? distance=null)
    {
        static (string,string) Ok(string reason)=>("APPLIED",reason);
        static (string,string) No(string reason)=>("REFUSED",reason);
        if(!allowed)return No("local input or scene mode has priority");
        switch(action)
        {
            case "rover-enter":
                if(!canEnter||rover is null||rover.Active||drone?.Active==true||ActivePulse)return No("virtual rover unavailable");
                enterRover();
                return rover.Active?Ok("virtual rover driving mode"):No("existing rover mode guard refused");
            case "rover-drive":
                if(rover?.Active!=true||drone?.Active==true||ActivePulse||forward is <-1 or >1||turn is <-1 or >1||(forward==0&&turn==0)||ticks is <1 or >120)return No("virtual rover must be driving without another pulse and bounded axes");
                roverStick=new(forward,turn);Arm("rover",ticks,rover.Position);
                return Ok("virtual rover pulse armed; progress via status");
            case "rover-leave":
                if(rover?.Active!=true)return No("rover not in driving mode");
                Cancel("STOPPED");leaveRover();return rover.Active?No("existing leave guard refused"):Ok("walking view restored");
            case "drone-launch":
                if(!canEnter||drone is null||drone.Active||rover?.Active==true||ActivePulse)return No("virtual drone unavailable");
                return drone.Launch()?Ok("virtual Ingenuity launch; existing survey mode"):No("existing drone launch guard refused");
            case "drone-fly":
                if(drone?.Active!=true||drone.Mode==DroneFlight.FlightMode.Landing||rover?.Active==true||ActivePulse||forward is <-1 or >1||side is <-1 or >1||up is <-1 or >1||turn is <-1 or >1||(forward==0&&side==0&&up==0&&turn==0)||ticks is <1 or >240)return No("virtual drone must be active without another pulse and bounded axes");
                droneStick=new(forward,side,up,turn);Arm("drone",ticks,drone.Position);
                return Ok("virtual drone pulse armed; progress via status");
            case "drone-traverse":
                if(drone?.Active!=true||rover?.Active==true||ActivePulse||heading is not {} bearing||distance is not {} length||
                    drone.PlanTraverse(bearing,length) is not {} plan)return No("no supported bounded virtual scenic route from current airborne position");
                Arm("drone",TourTicks,drone.Position);traverse=plan;droneStick=default;return Ok("continuous virtual scenic route armed; planned distance capped by existing radius/support");
            case "drone-view":
                if(drone?.Active!=true||view is not ("onboard" or "chase"))return No("virtual drone not active or invalid view");
                if(drone.Onboard!=(view=="onboard"))drone.ToggleView();
                return Ok("virtual camera view selected");
            case "drone-land":
                if(drone?.Active!=true)return No("virtual drone not active");
                Cancel("STOPPED");return drone.Land()?Ok("virtual landing requested"):No(BlockedLanding);
            case "robot-stop":
                var had=ActivePulse;Cancel("STOPPED");
                if(drone?.Active==true)return drone.Land()?Ok("virtual drone landing requested"):No(BlockedLanding);
                return had||rover?.Active==true?Ok("virtual rover stick released"):No("no active virtual robot");
            default:return No("unknown virtual robot action");
        }
    }
    private bool Control(string vehicle,bool allowed,bool localInteracting,float dt,int hz)
    {
        if(!ActivePulse||kind!=vehicle)return false;
        if(!allowed||localInteracting){Cancel("LOCAL_STOP");return false;}
        if(!float.IsFinite(dt)||dt<=0)return true;
        pending+=Math.Min(dt,.1f)*hz;
        return true;
    }
    internal void UpdateRover(float dt,RoverDrive.Stick local,bool allowed,bool localInteracting)
    {
        if(rover is null)return;
        if(!Control("rover",allowed,localInteracting||local.Forward!=0||local.Turn!=0,dt,60))
        {rover.Update(dt,local);return;}
        while(pending>=1&&tick<total&&rover.Active)
        {
            pending-=1;rover.Tick(roverStick);tick++;Position(rover.Position);
            if(rover.Blocked!=RoverBlock.None)Record(rover.Blocked.ToString());
            if(rover.Blocked!=RoverBlock.None){Cancel("BLOCKED_"+rover.Blocked);return;}
        }
        if(tick>=total)Cancel("COMPLETED");
        else if(!rover.Active)Cancel("MODE_CHANGED");
    }
    internal void UpdateDrone(float dt,DroneFlight.Stick local,bool allowed,bool localInteracting)
    {
                if(drone is null)return;
        if(drone.Mode==DroneFlight.FlightMode.Landing&&kind=="drone")Cancel("MODE_CHANGED");
        if(holdSeconds>0&&!ActivePulse)
        {
            if(!allowed||localInteracting||local.Engaged||drone.Mode!=DroneFlight.FlightMode.Manual){holdSeconds=0;}
            else
            {
                var seconds=float.IsFinite(dt)?Math.Clamp(dt,0,.1f):0;
                holdSeconds=Math.Max(0,holdSeconds-seconds);drone.HoldVirtualViewpoint(seconds);
                if(holdSeconds==0){state=drone.Land()?"HOLD_EXPIRED_LANDING":"HOLD_EXPIRED_LANDING_REFUSED";}
                return;
            }
        }
        if(!Control("drone",allowed,localInteracting||local.Engaged,dt,120))
        {drone.Update(dt,local);return;}
        while(pending>=1&&tick<total&&drone.Active)
        {
                        pending-=1;
            if(traverse is {} route)
            {
                var delta=route.Goal-new Vector2(drone.Position.X,drone.Position.Z);
                var length=delta.Length();
                var speed=Math.Min(2.4f,length*1.5f);
                var velocity=length>1e-5f?delta/length*speed:Vector2.Zero;
                var forward=new Vector2(MathF.Sin(drone.Yaw),-MathF.Cos(drone.Yaw));
                var side=new Vector2(-forward.Y,forward.X);
                var error=MathF.IEEERemainder(float.DegreesToRadians(route.HeadingDegrees)-drone.Yaw,MathF.Tau);
                // Existing virtual sticks, no boost and no positional writes.
                droneStick=new(Vector2.Dot(velocity,forward)/3.2f,Vector2.Dot(velocity,side)/2.4f,0,Math.Clamp(error*1.8f,-1,1));
                var before=drone.Position;
                drone.Update(1f/120,droneStick);tick++;Position(drone.Position);
                foreach(var limit in DroneLimits)
                    if(limit!=DroneFlight.MotionLimit.None&&drone.LastMotionLimit.HasFlag(limit))Record(limit.ToString());
                if((drone.LastMotionLimit&(DroneFlight.MotionLimit.Radius|DroneFlight.MotionLimit.RoverKeepOut|DroneFlight.MotionLimit.UnknownCurrentGround|DroneFlight.MotionLimit.UnknownNextGround|DroneFlight.MotionLimit.Rock|DroneFlight.MotionLimit.UnknownRocks))!=0)
                {
                    // The original guard stops horizontal velocity. A bounded initial recovery permits
                    // the prevalidated away-from-obstacle direction to take effect; never crosses the guard.
                    bool initialRecovery=tick<=12&&horizontalTravel<.15f&&drone.LastMotionLimit is DroneFlight.MotionLimit.RoverKeepOut or DroneFlight.MotionLimit.Radius&&
                        Vector2.DistanceSquared(new(before.X,before.Z),new(drone.Position.X,drone.Position.Z))==0&&!limits.ContainsKey("InitialGuardRecovery");
                    if(initialRecovery){Record("InitialGuardRecovery");continue;}
                    FinishTraverse("BLOCKED_"+drone.LastMotionLimit);return;
                }
                if(Vector2.Distance(route.Goal,new(drone.Position.X,drone.Position.Z))<.30f&&Vector2.Distance(new(before.X,before.Z),new(drone.Position.X,drone.Position.Z))<.35f/120)
                {FinishTraverse("COMPLETED");return;}
                continue;
            }
            drone.Update(1f/120,droneStick);tick++;Position(drone.Position);
            foreach(var limit in DroneLimits)
                if(limit!=DroneFlight.MotionLimit.None&&drone.LastMotionLimit.HasFlag(limit))Record(limit.ToString());
        }
        if(tick>=total){if(traverse is not null)FinishTraverse("TIMED_OUT");else Cancel("COMPLETED");} // ordinary pulses retain the existing handover
        else if(!drone.Active)Cancel("MODE_CHANGED");
    }
}

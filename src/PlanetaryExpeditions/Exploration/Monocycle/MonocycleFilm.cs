using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Exact fixed-tick film of the existing input model, no invented motion
/// or frame interpolation. A bounded finite list of programs is preflighted
/// against the same native ground and actor keepouts.</summary>
internal sealed record MonocycleFilm(int ThrottleTicks,int TurnStart,int TurnTicks,int TurnDirection,int JumpTick=-1)
{
    public const string Variable="PLANETARY_MONOCYCLE_PILOT_FILM";
    public const int FramesPerSecond=15,TicksPerFrame=4,FrameCount=120,FinalTick=(FrameCount-1)*TicksPerFrame;
    public (int Throttle,int Turn) Input(int tick)
    {
        if(tick is <0 or >=FinalTick)throw new ArgumentOutOfRangeException(nameof(tick));
        return (tick<ThrottleTicks?1:0,tick>=TurnStart&&tick<TurnStart+TurnTicks?TurnDirection:0);
    }
    public void Advance(MonocyclePilot pilot,int start,int count)
    {
        if(start<0||count<0||start+count>FinalTick)throw new ArgumentOutOfRangeException();
        for(int tick=start;tick<start+count;tick++)
        {
            var input=Input(tick);pilot.Step(input.Throttle,input.Turn,tick==JumpTick);
            if(tick==JumpTick&&pilot.JumpRefused)throw new InvalidDataException($"Film jump refused at tick {tick+1}");
            if(pilot.Blocked)throw new InvalidDataException($"Film native contact refused at tick {tick+1}");
        }
    }
    public static MonocycleFilm Select(MonocycleRoute.Pose start,Func<float,float,float?> ground,Vector3? rover=null,Vector3? heli=null,bool offroad=false)
    {
        if(offroad)return SelectOffroad(start,ground,rover,heli);
        // Preferences: long continuous drive, modest heading change, brake to rest.
        // No randomized search, no teleport or fallback to unmeasured terrain.
        foreach(int throttle in new[]{210,180,150,120})
        foreach(int steer in new[]{1,-1})
        {
            var film=new MonocycleFilm(throttle,60,48,steer);
            var pilot=new MonocyclePilot(start,ground,rover,heli);pilot.Enter();pilot.ToggleView();
            try
            {
                for(int frame=0;frame<FrameCount;frame++)
                {
                    if(frame>0)film.Advance(pilot,(frame-1)*TicksPerFrame,TicksPerFrame);
                    var camera=pilot.Camera();
                    var pose=pilot.Pose;
                    // Do not silently substitute the forward view at a missing chase support.
                    if(Vector3.Distance(camera.Eye,pose.Centre)<4||!float.IsFinite(camera.Eye.Y))
                        throw new InvalidDataException("Film chase camera unsupported.");
                }
                if(pilot.Speed!=0||pilot.Pose.Distance-start.Distance<3||Math.Abs(Math.IEEERemainder(pilot.Pose.Yaw-start.Yaw,Math.Tau))<.3)
                    throw new InvalidDataException("Film lacks a turn, motion or a complete stop.");
                return film;
            }
            catch(InvalidDataException){/* Try next enumerated profile only. */}
        }
        throw new InvalidDataException("No bounded film controls fit this known native ground + chase support.");
    }
    private static MonocycleFilm SelectOffroad(MonocycleRoute.Pose start,Func<float,float,float?> ground,Vector3? rover,Vector3? heli)
    {
        // An explicit jump and a complete stop must both fit the same 120 real sampled frames. Enumerate a bounded
        // profile list, never change the native ground or camera to rescue a failed candidate. Straight is admissible.
        foreach(int jump in new[]{155,138,118,91})
        foreach(int throttle in new[]{255,235,210})
        foreach(int steer in new[]{0,1,-1})
        {
            var film=new MonocycleFilm(throttle,35,35,steer,jump);
            try
            {
                var pilot=new MonocyclePilot(start,ground,rover,heli,offroad:true);pilot.Enter();pilot.ToggleView();
                int airFrames=0;float fastest=0;
                for(int frame=0;frame<FrameCount;frame++)
                {
                    if(frame>0)film.Advance(pilot,(frame-1)*TicksPerFrame,TicksPerFrame);
                    fastest=Math.Max(fastest,pilot.Speed);if(pilot.Airborne)airFrames++;
                    var view=pilot.Camera();
                    if(Vector3.Distance(view.Eye,pilot.Pose.Centre)<4||!float.IsFinite(view.Eye.Y))throw new InvalidDataException("Offroad chase camera unsupported.");
                }
                if(pilot.Airborne||pilot.Speed!=0||pilot.JumpCount!=1||pilot.LandCount!=1||airFrames<8||fastest<6||pilot.Pose.Distance-start.Distance<12)
                    throw new InvalidDataException("Offroad film lacks a complete visible jump, faster drive or stop.");
                return film;
            }
            catch(InvalidDataException){/* Try the next predeclared profile on the same known support. */}
        }
        throw new InvalidDataException("No preflighted offroad jump/landing film fits the native support, speed and 120-frame budget.");
    }
}

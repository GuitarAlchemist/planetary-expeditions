using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Virtual civilian monowheel kinematic pilot; no torque, traction or balance simulation.
/// Native ground contact and actor exclusion are shared with the fixed exhibit.</summary>
internal sealed class MonocyclePilot
{
    public const string Variable="PLANETARY_MONOCYCLE_PILOT",Capture="PLANETARY_MONOCYCLE_PILOT_CAPTURE";
    public const float ForwardLimit=4,ReverseLimit=1.5f,Acceleration=2,YawRate=.70f,StepSeconds=1/60f;
    public const float MarsGravity=3.71f; // used by the opt-in virtual leap, not a real vehicle solver.
    public const string OffroadVariable="PLANETARY_MONOCYCLE_OFFROAD";
    public const float OffroadForwardLimit=9,OffroadAcceleration=4,JumpMinimumSpeed=4.5f,LaunchVertical=2.4f;
    public const float HillSpeedLimit=6,HillGradeSampleOffset=3;
    private const float OffroadMaxLift=.11f,OffroadMaxRelief=.48f,OffroadMaxGrade=.24f;
    private const int MaxFlightTicks=120;
    private readonly record struct JumpFrame(Vector3 Centre,float Vertical,bool Landed);
    private JumpFrame[]? airPlan; private int airTick; private bool brakeOnLand,exitOnLand;
    public bool Offroad{get;}
    public bool HillClimb{get;}
    public float SpeedLimit=>HillClimb?HillSpeedLimit:Offroad?OffroadForwardLimit:ForwardLimit;
    public bool Airborne=>airPlan is not null;
    public float VerticalVelocity{get;private set;}
    public bool JumpRefused{get;private set;}
    public int JumpCount{get;private set;}
    public int LandCount{get;private set;}
    private readonly Func<float,float,float?> ground;
    private readonly Vector3? rover,heli;
    private Vector3 centre; private float yaw;
    private double distance;
    public bool Active{get;private set;}
    public bool Cockpit{get;private set;}
    public float Speed{get;private set;}
    public bool Blocked{get;private set;}
    public MonocycleRoute.Pose Pose
    {
        get
        {
            var body=Matrix4x4.CreateRotationY(yaw)*Matrix4x4.CreateTranslation(centre);
            var spin=(float)Math.IEEERemainder(distance/MonocyclePrototype.OuterRadius,Math.Tau);
            var wheel=Matrix4x4.CreateRotationX(spin)*body;
            var (f,r)=Axes(yaw);
            Matrix4x4? dust=!Airborne&&MathF.Abs(Speed)>.2f&&Speed>0&&MonocycleRoute.DustSupport(ground,new(centre.X,centre.Z),f,r) is {} d?Matrix4x4.CreateRotationY(yaw)*Matrix4x4.CreateTranslation(d):null;
            return new(centre,yaw,spin,body,wheel,dust,distance);
        }
    }
    public MonocyclePilot(MonocycleRoute.Pose start,Func<float,float,float?> knownGround,Vector3? rover=null,Vector3? heli=null,bool offroad=false,bool hillClimb=false)
    {
        ground=knownGround;this.rover=rover;this.heli=heli;Offroad=offroad;HillClimb=hillClimb;
        if(hillClimb&&!offroad)throw new InvalidDataException("Hill film requires explicit offroad pilot.");
        centre=start.Centre;yaw=start.Yaw;distance=start.Distance;
        if(Support(new(centre.X,centre.Z),yaw) is not {} h||MathF.Abs(h-centre.Y)>.002f)throw new InvalidDataException("Monocycle pilot start has no known safe support.");
    }
    internal static MonocycleRoute.Pose? HillStart(Vector2 xz,float angle,Func<float,float,float?> ground,Vector3? rover,Vector3? heli)
    {
        var(f,r)=Axes(angle);
        if(MonocycleRoute.Contact(ground,xz,f,r,OffroadMaxLift,OffroadMaxRelief) is not {} h)return null;
        var centre=new Vector3(xz.X,h,xz.Y);var body=Matrix4x4.CreateRotationY(angle)*Matrix4x4.CreateTranslation(centre);
        var pose=new MonocycleRoute.Pose(centre,angle,0,body,body,null,0);
        try{_=new MonocyclePilot(pose,ground,rover,heli,true,true);return pose;}
        catch(InvalidDataException){return null;}
    }    public void Enter(){if(Airborne)return;Active=true;Cockpit=true;Speed=0;Blocked=false;JumpRefused=false;}
    public void Exit(){if(Airborne){exitOnLand=true;brakeOnLand=true;return;}Active=false;Cockpit=false;Speed=0;Blocked=false;JumpRefused=false;}
    public void ToggleView(){if(Active)Cockpit=!Cockpit;}
    public void Brake(){if(Airborne){brakeOnLand=true;return;}Speed=0;}
    public void Step(int throttle,int turn,bool jump=false)
    {
        if(throttle is < -1 or >1||turn is < -1 or >1)throw new ArgumentOutOfRangeException();
        if(!Active)return;
        if(Offroad){StepOffroad(throttle,turn,jump);return;}
        var target=throttle>0?ForwardLimit:throttle<0?-ReverseLimit:0;
        Speed+=Math.Clamp(target-Speed,-Acceleration*StepSeconds,Acceleration*StepSeconds);
        var nextYaw=(float)Math.IEEERemainder(yaw+turn*YawRate*StepSeconds,Math.Tau);
        var (f,_)=Axes(nextYaw);
        var xz=new Vector2(centre.X,centre.Z)+Speed*StepSeconds*f;
        // Check the bounded incremental candidate, including the tire footprint, actor keepout and feed camera support.
        if(Support(xz,nextYaw) is not {} h){Speed=0;Blocked=true;return;}
        var next=new Vector3(xz.X,h,xz.Y);
        distance+=Math.Sign(Speed)*Vector3.Distance(next,centre);
        centre=next;yaw=nextYaw;Blocked=false;
    }
    // Native-ground virtual motocross. A jump is an explicit user edge, not an automatic teleport at every crest.
    // During any leap the original heading and horizontal speed stay fixed; every frame including a midpoint
    // receives contact/actor/lens support. Land only on descending ballistic motion, with a bounded correction.
    private void StepOffroad(int throttle,int turn,bool jump)
    {
        JumpRefused=false;
        if(Airborne){JumpRefused=jump;AdvanceAir();return;}
        var target=throttle>0?SpeedLimit:throttle<0?-ReverseLimit:0;
        Speed+=Math.Clamp(target-Speed,-OffroadAcceleration*StepSeconds,OffroadAcceleration*StepSeconds);
        var yawRate=YawRate/(1+MathF.Abs(Speed)*.20f);
        var nextYaw=(float)Math.IEEERemainder(yaw+turn*yawRate*StepSeconds,Math.Tau);
        if(jump)
        {
            if(!HillClimb&&turn==0&&Speed>=JumpMinimumSpeed&&TryJump() is {} plan)
            {
                airPlan=plan;airTick=0;JumpCount++;AdvanceAir();return;
            }
            JumpRefused=true;
        }
        var (f,_)=Axes(nextYaw);var xz=new Vector2(centre.X,centre.Z)+Speed*StepSeconds*f;
        var mid=Vector2.Lerp(new(centre.X,centre.Z),xz,.5f);
        if(Support(mid,nextYaw) is not {} m||Support(xz,nextYaw) is not {} h||
            !WithinGrade(m-centre.Y,MathF.Abs(Speed)*StepSeconds*.5f)||!WithinGrade(h-m,MathF.Abs(Speed)*StepSeconds*.5f))
        {Speed=0;Blocked=true;return;}
        var next=new Vector3(xz.X,h,xz.Y);
        distance+=Math.Sign(Speed)*Vector3.Distance(next,centre);centre=next;yaw=nextYaw;Blocked=false;
    }

    private static bool WithinGrade(float rise,float run)=>MathF.Abs(rise)<=OffroadMaxGrade*run+.006f;

    private JumpFrame[]? TryJump()
    {
        if(Support(new(centre.X,centre.Z),yaw) is not {} originSupport||MathF.Abs(originSupport-centre.Y)>.003f)return null;
        var (forward,_)=Axes(yaw);var origin=centre;float lastSupport=originSupport;
        var plan=new List<JumpFrame>(MaxFlightTicks);
        for(int half=1;half<=MaxFlightTicks*2;half++)
        {
            float t=half*.5f*StepSeconds;var horizontal=new Vector2(origin.X,origin.Z)+forward*(Speed*t);
            if(Support(horizontal,yaw) is not {} support||!WithinGrade(support-lastSupport,Speed*.5f*StepSeconds))return null;
            lastSupport=support;
            float vertical=LaunchVertical-MarsGravity*t;
            float height=origin.Y+LaunchVertical*t-.5f*MarsGravity*t*t;
            if(height<=support)
            {
                // If contact is between two integration ticks, consume the remaining horizontal half tick on support.
                // A wall, rising collision, excessive impact, or more than 9 cm correction never becomes a landing.
                if(vertical>=0||vertical< -3.2f||support-height>.09f)return null;
                if((half&1)!=0)
                {
                    horizontal+=forward*(Speed*.5f*StepSeconds);
                    if(Support(horizontal,yaw) is not {} following||!WithinGrade(following-support,Speed*.5f*StepSeconds))return null;
                    support=following;
                }
                plan.Add(new(new(horizontal.X,support,horizontal.Y),0,true));return [..plan];
            }
            if((half&1)==0)plan.Add(new(new(horizontal.X,height,horizontal.Y),vertical,false));
        }
        return null;
    }

    private void AdvanceAir()
    {
        var p=airPlan![airTick];var mid=Vector3.Lerp(centre,p.Centre,.5f);
        // Ground is immutable in the admitted scene. Recheck the planned supports anyway; on changed/unknown input
        // retain the last valid pose and mark Blocked rather than inventing a replacement landing.
        if(Support(new(mid.X,mid.Z),yaw) is not {} middle||Support(new(p.Centre.X,p.Centre.Z),yaw) is not {} end||
            middle>mid.Y+.006f||end>p.Centre.Y+.006f||(p.Landed&&MathF.Abs(end-p.Centre.Y)>.006f))
        {Blocked=true;return;}
        var horizontal=Vector2.Distance(new(centre.X,centre.Z),new(p.Centre.X,p.Centre.Z));
        distance+=horizontal;centre=p.Centre;VerticalVelocity=p.Vertical;airTick++;Blocked=false;
        if(!p.Landed)return;
        airPlan=null;LandCount++;airTick=0;
        if(brakeOnLand)Speed=0;
        bool exit=exitOnLand;brakeOnLand=exitOnLand=false;
        if(exit)Exit();
    }
    private float? Support(Vector2 xz,float angle)
    {
        if(Near(rover)||Near(heli))return null;
        bool Near(Vector3? actor)=>actor is {} p&&Vector2.DistanceSquared(xz,new(p.X,p.Z))<MonocycleRoute.KeepOut*MonocycleRoute.KeepOut;
        var (f,r)=Axes(angle);
        if(MonocycleRoute.Contact(ground,xz,f,r,Offroad?OffroadMaxLift:MonocycleRoute.MaximumContactLift,Offroad?OffroadMaxRelief:.30f) is not {} h)return null;
        if(HillClimb&&GradeAt(ground,xz,angle) is null)return null;
        var front=xz+f*1.65f;
        if(ground(front.X,-front.Y) is not {} g||!float.IsFinite(g)||h+.35f-g<.7f)return null;
        return h;
    }
    private static (Vector2 Forward,Vector2 Right) Axes(float angle)
    {var (sin,cos)=MathF.SinCos(angle);return(new(sin,cos),new(cos,-sin));}
    public float? GroundGrade=>GradeAt(ground,new(centre.X,centre.Z),yaw);
    internal static float? GradeAt(Func<float,float,float?> g,Vector2 xz,float angle)
    {
        var (f,_)=Axes(angle);var before=xz-HillGradeSampleOffset*f;var after=xz+HillGradeSampleOffset*f;
        if(g(before.X,-before.Y) is not {} a||g(after.X,-after.Y) is not {} b||!float.IsFinite(a)||!float.IsFinite(b))return null;
        return (b-a)/(2*HillGradeSampleOffset);
    }
    public float HeadingDegrees=>(360+float.RadiansToDegrees(MathF.Atan2(MathF.Sin(yaw),-MathF.Cos(yaw))))%360;
    public ExploreView Camera()
    {
        var body=Pose.Cabin;
        var eye=Vector3.Transform(new(0,.35f,1.65f),body); // render feed lens outside wheel envelope, not an interior mesh hole.
        var target=Vector3.Transform(new(0,.25f,18f),body);
        if(Cockpit&&HillClimb)
        {
            if(GroundGrade is not {} grade)throw new InvalidDataException("Native hill camera chord unsupported.");
            var (forward,_)=Axes(yaw);const float lookAhead=18;
            return new(eye,eye+new Vector3(forward.X,grade,forward.Y)*lookAhead);
        }
        if(Cockpit)return new(eye,target);
        // Chase may not read outside the authoritative ground. Fall back to the forward feed rather than invent terrain.
        var chase=Vector3.Transform(new(2.8f,1.6f,-5.1f),body);
        if(ground(chase.X,-chase.Z) is not {} g||!float.IsFinite(g))return new(eye,target);
        chase.Y=Math.Max(chase.Y,g+1.7f);
        return new(chase,centre+Vector3.TransformNormal(new(0,.35f,2.0f),body));
    }
}

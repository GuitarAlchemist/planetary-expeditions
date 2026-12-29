using System.Numerics;

namespace PlanetaryExpeditions;

// Pick-up, handover and chase/onboard interaction adapted from Observatory's virtual drone (learn 89abc5f0).
// This is deterministic animation for the game, not a model of Mars rotorcraft flight.
internal sealed partial class DroneFlight
{
    internal const float HandoverSeconds = 1.2f;
    internal const float Radius = 35f;
    internal const float Ceiling = 14f;
    private const float Clearance = .28f;
    private const float MaxStep = 1f / 120f;
    private const float SurveyHeight = 3.4f;
    internal const float MinimumRoverKeepOut = 1.9f;
    internal const float MinimumRoverClearanceHeight = 2.6f;
    private readonly float _roverKeepOut, _roverClearanceHeight;
    private float _roverY;
    private readonly Vector3 _start;
    private Vector2 _rover;
    // In the scene the rover and drone are mutually exclusive. Sample the current virtual rover on every takeoff.
    internal Func<Vector3>? RoverPositionAtLaunch { get; set; }
    private float _idle;
    private Vector3 _velocity;
    private float _orbitYaw, _orbitPitch = .36f;
    // Camera-only orientation, relative to the aircraft heading. It never drives the stick or physics.
    private const float MaxLookPitch = 85f * MathF.PI / 180f;
    private static readonly float NeutralLookPitch = MathF.Atan2(-1.05f, 6f);
    private static readonly float LookDistance = MathF.Sqrt(6f*6f + 1.05f*1.05f);
    private float _lookYaw, _lookPitch = NeutralLookPitch;
    private Vector3? _chaseEye;
    private bool _takingOff;
    private float _desiredAltitude;
    public Func<float, float, float?> Ground { get; set; }
    public Vector3 Position { get; private set; }
    public float Yaw { get; private set; }
    // Measured simulated horizontal displacement per update, not requested stick speed.
    internal float HorizontalSpeedMps { get; private set; }
    public float RotorTime { get; private set; }
    public bool Onboard { get; private set; }
    public FlightMode Mode { get; private set; }
    public bool Active => Mode != FlightMode.Parked;
    [Flags] internal enum MotionLimit { None=0, UnknownCurrentGround=1, Radius=2, RoverKeepOut=4, UnknownNextGround=8, Floor=16, Ceiling=32, Rock=64, UnknownRocks=128 }
    internal MotionLimit LastMotionLimit {get;private set;}

    internal enum FlightMode { Parked, Survey, Manual, Landing }
    internal readonly record struct Stick(float Forward, float Side, float Up, float Turn, bool Fast = false)
    {
        public bool Engaged => Forward != 0 || Side != 0 || Up != 0 || Turn != 0;
    }
    internal readonly record struct View(Vector3 Eye, Vector3 Target, float? FieldOfViewDegrees=null);
    public DroneFlight(Vector3 start, Vector3 rover, Func<float,float,float?> ground,
        float roverKeepOut=MinimumRoverKeepOut,float roverClearanceHeight=MinimumRoverClearanceHeight)
    {
        Position = _start = start;
        _rover = new Vector2(rover.X, rover.Z);
        _roverY=rover.Y;
        if(!float.IsFinite(roverKeepOut)||!float.IsFinite(roverClearanceHeight)||roverKeepOut<MinimumRoverKeepOut||roverClearanceHeight<MinimumRoverClearanceHeight)
            throw new ArgumentOutOfRangeException(nameof(roverKeepOut),"Invalid virtual rover envelope.");
        (_roverKeepOut,_roverClearanceHeight)=(roverKeepOut,roverClearanceHeight);
        Ground = ground;
    }

    public bool Launch()
    {
        if (Active || Height(Position) is null) return false;
        var current=RoverPositionAtLaunch?.Invoke()??new Vector3(_rover.X,_roverY,_rover.Y);
        // The rover cannot drive while the virtual aircraft is active. Pin its full 3D origin at takeoff.
        var middle=new Vector2(current.X,current.Z);
        var here=new Vector2(Position.X,Position.Z);
        if(!float.IsFinite(current.Y)||!float.IsFinite(middle.X)||!float.IsFinite(middle.Y)||
            Vector2.DistanceSquared(here,middle)<_roverKeepOut*_roverKeepOut)
        {
            Console.WriteLine("DRONE launch refused: rover location unavailable or too close.");
            return false;
        }
        (_rover,_roverY)=(middle,current.Y);
        HorizontalSpeedMps=0;
        _takingOff = true;
        _desiredAltitude = 2.5f;
        _velocity = Vector3.Zero;
        _idle = 0;
        _orbitYaw = 0;
        _orbitPitch = .36f;
        _chaseEye = null;
        ResetOnboardLook();
        Onboard = false;
        (Rock, _clearPlace) = (null, null);
        NoteRocksItStandsIn();
        Mode = FlightMode.Survey;
        return true;
    }

    public bool Land()
    {
        if (!Active) return false;
        if(InsideRoverFootprint(Position))
        {
            Console.WriteLine("DRONE landing refused above rover: move clear first.");
            return false;
        }
        if (PlaceToLand() is not { } place)
        {
            if (!CanStand(new(Position.X, Position.Z), out var under)) Rock = under;
            LastMotionLimit |= Rock is null ? MotionLimit.UnknownRocks : MotionLimit.Rock;
            _sinceRock = -2.5f; // three seconds to read it
            Console.WriteLine($"DRONE landing refused: no place clear of rocks within {LandingReach:F0} m; move on first.");
            return false;
        }
        _clearPlace = place == new Vector2(Position.X, Position.Z) ? null : place;
        if (_clearPlace is not null)
        {
            CanStand(new(Position.X, Position.Z), out var under);
            Rock = under;
            Console.WriteLine($"DRONE landing {Vector2.Distance(place, new(Position.X, Position.Z)):F2} m aside: {Reason()}.");
        }
        _takingOff = false;
        Mode = FlightMode.Landing;
        return true;
    }

    public void ToggleView()
    {
        if (!Active) return;
        Onboard = !Onboard;
        _chaseEye = null;
        ResetOnboardLook();
    }

    /// <summary>Recenter the onboard view without changing the aircraft or its chase orbit.</summary>
    public void ResetOnboardLook() => (_lookYaw, _lookPitch) = (0, NeutralLookPitch);

    public void Orbit(float horizontal, float vertical)
    {
        if (!Active || !float.IsFinite(horizontal) || !float.IsFinite(vertical)) return;
        if (Onboard)
        {
            _lookYaw = Wrap(_lookYaw + Wrap(horizontal));
            // Stop short of vertical, where the view's horizontal right direction is undefined.
            _lookPitch = Math.Clamp(_lookPitch + vertical, -MaxLookPitch, MaxLookPitch);
            return;
        }
        _orbitYaw = MathF.IEEERemainder(_orbitYaw + horizontal, MathF.Tau);
        _orbitPitch = Math.Clamp(_orbitPitch + vertical, .09f, 1.10f);
    }

    public void Update(float dt, Stick stick)=>Update(dt,stick,false);
    // Existing velocity/ground integration with zero sticks but no automatic circle until the bounded controller releases it.
    internal void HoldVirtualViewpoint(float dt)=>Update(dt,default,true);
    private void Update(float dt,Stick stick,bool holdManual)
    {
        if (dt <= 0 || !float.IsFinite(dt)) return;
        dt = Math.Min(dt, .10f);
        int steps = (int)MathF.Ceiling(dt / MaxStep);
        var before=Position;
        for (int i = 0; i < steps && Active; i++)
            Tick(dt / steps, stick,holdManual);
        HorizontalSpeedMps=Active ? Vector2.Distance(new(before.X,before.Z),new(Position.X,Position.Z))/dt : 0;
    }

    private void Tick(float dt, Stick stick,bool holdManual)
    {
        LastMotionLimit=MotionLimit.None;
        // Shown a little longer than it lasts: at a rock the craft comes to rest in many small steps.
        if (_clearPlace is null && (_sinceRock += dt) > .5f) Rock = null;
        var yawBefore = Yaw;
        if (Height(Position) is not { } floor){LastMotionLimit=MotionLimit.UnknownCurrentGround;return;}
        RotorTime += dt;
        if (Mode == FlightMode.Landing)
        {
            _velocity = Vector3.Zero;
            if (_clearPlace is { } aside) { MoveAside(aside, dt); return; }
            var y = Math.Max(floor+.006f, Position.Y - .95f*dt);
            Position = Position with { Y = y };
            if (y <= floor + .0061f)
            {
                Mode = FlightMode.Parked;
                return;
            }
            return;
        }

        if (stick.Engaged)
        {
            _takingOff = false;
            Mode = FlightMode.Manual;
            _idle = 0;
        }
        else if (!holdManual && Mode == FlightMode.Manual && (_idle += dt) >= HandoverSeconds)
            Mode = FlightMode.Survey;

        Vector3 desired;
        float rise;
        if (Mode == FlightMode.Manual)
        {
            float boost = stick.Fast ? 1.8f : 1f;
            Yaw = Wrap(Yaw + Math.Clamp(stick.Turn,-1,1)*1.5f*boost*dt);
            var axes = new Vector2(Math.Clamp(stick.Side,-1,1), Math.Clamp(stick.Forward,-1,1));
            if (axes.LengthSquared() > 1) axes = Vector2.Normalize(axes);
            var forward = Forward(Yaw);
            var right = new Vector3(-forward.Z,0,forward.X);
            desired = boost*(forward*(3.2f*axes.Y) + right*(2.4f*axes.X));
            rise = Math.Clamp(stick.Up,-1,1)*1.8f*boost;
        }
        else if (_takingOff)
        {
            desired = Vector3.Zero;
            float change = floor + _desiredAltitude - Position.Y;
            rise = Math.Clamp(change*2f,-1.4f,1.4f);
            if (change <= .12f) _takingOff = false;
        }
        else
        {
            // Tangent and radial correction join the tour from the current position instead of teleporting.
            var radial = new Vector2(Position.X-_start.X,Position.Z-_start.Z);
            float length = radial.Length();
            var unit = length < .01f ? Vector2.UnitX : radial/length;
            var tangent = new Vector2(-unit.Y,unit.X);
            var survey = tangent*2.2f + unit*Math.Clamp((9f-length)*.6f,-1.7f,1.7f);
            desired = new Vector3(survey.X,0,survey.Y);
            var desiredYaw = MathF.Atan2(desired.X,-desired.Z);
            Yaw = Wrap(Yaw + Math.Clamp(Wrap(desiredYaw-Yaw), -1.15f*dt, 1.15f*dt));
            rise = Math.Clamp((floor+SurveyHeight-Position.Y)*1.8f,-1.6f,1.6f);
        }
        desired.Y = rise;
        _velocity = Vector3.Lerp(_velocity, desired, 1-MathF.Exp(-2.4f*dt));
        var proposed = Position + _velocity*dt;
        var offset = new Vector2(proposed.X-_start.X, proposed.Z-_start.Z);
        // Only enter the rover footprint at sufficient altitude. Use the known destination ceiling
        // as well: a lower local ceiling must not clamp an otherwise valid proposal into the rover.
        var nextGround=Height(proposed);
        var crosses=CrossesRoverFootprint(Position,proposed);
        var wasInside=InsideRoverFootprint(Position);
        float clearY=_roverY+_roverClearanceHeight;
        var horizontalLimit=offset.LengthSquared()>Radius*Radius?MotionLimit.Radius:
            crosses&&((!wasInside&&Math.Min(Position.Y,proposed.Y)<clearY)||nextGround is {} supported&&supported+Ceiling<clearY)?MotionLimit.RoverKeepOut:
            nextGround is null?MotionLimit.UnknownNextGround:MotionLimit.None;
        if(horizontalLimit!=MotionLimit.None)
        {
            LastMotionLimit=horizontalLimit;
            proposed = proposed with { X=Position.X, Z=Position.Z };
            _velocity = _velocity with { X=0,Z=0 };
        }
        if (Height(proposed) is not { } ground){LastMotionLimit|=MotionLimit.UnknownNextGround;_velocity=Vector3.Zero;return;}
        var min = ground+Clearance;
        if (_takingOff) min = Math.Min(min,Position.Y);
        if(CrossesRoverFootprint(Position,proposed))
        {
            min=Math.Max(min,clearY);
            // If the terrain changed and now has no feasible safe altitude, freeze instead of descending.
            if(min>ground+Ceiling){LastMotionLimit|=MotionLimit.RoverKeepOut;_velocity=Vector3.Zero;return;}
            if(proposed.Y<clearY)LastMotionLimit|=MotionLimit.RoverKeepOut;
        }
        if (proposed.Y<min || proposed.Y>ground+Ceiling)
        {
            LastMotionLimit|=proposed.Y<min?MotionLimit.Floor:MotionLimit.Ceiling;
            _velocity = _velocity with { Y=0 };
        }
        MoveAmongRocks(proposed with { Y=Math.Clamp(proposed.Y,min,ground+Ceiling) }, yawBefore, ground+Ceiling, dt);
    }

    private bool InsideRoverFootprint(Vector3 position)=>Vector2.DistanceSquared(new(position.X,position.Z),_rover)<_roverKeepOut*_roverKeepOut;

    private bool CrossesRoverFootprint(Vector3 from,Vector3 to)
    {
        var start=new Vector2(from.X,from.Z)-_rover;
        var direction=new Vector2(to.X-from.X,to.Z-from.Z);
        var lengthSquared=direction.LengthSquared();
        var t=lengthSquared>0? Math.Clamp(-Vector2.Dot(start,direction)/lengthSquared,0,1):0;
        return (start+t*direction).LengthSquared()<_roverKeepOut*_roverKeepOut;
    }

    public View Camera(float dt) => Camera(dt, Onboard, ref _chaseEye);

    /// <summary>The same rig with the caller's own view choice and chase smoothing: reads the flight, never changes it.</summary>
    public View Camera(float dt, bool onboard, ref Vector3? chaseEye)
    {
        var forward = Forward(Yaw);
        if (onboard)
        {
            // Approximate nose mount, with a stabilized horizon independent of visual rotor spin.
            var eye = Position + forward*.35f + Vector3.UnitY*.22f;
            // Preserve the original neutral shot exactly, including recorded replay poses.
            if (_lookYaw == 0 && _lookPitch == NeutralLookPitch)
                return new View(eye, eye+forward*6f-Vector3.UnitY*1.05f);
            var aim = Forward(Wrap(Yaw + _lookYaw))*MathF.Cos(_lookPitch)
                + Vector3.UnitY*MathF.Sin(_lookPitch);
            return new View(eye, eye + aim*LookDistance);
        }

        var focus = Position + Vector3.UnitY*.23f;
        float horizontal = 3.8f*MathF.Cos(_orbitPitch);
        var wanted = focus - Forward(Yaw+_orbitYaw)*horizontal
                          + Vector3.UnitY*(3.8f*MathF.Sin(_orbitPitch));
        var smoothed = chaseEye.HasValue
            ? Vector3.Lerp(chaseEye.Value,wanted,1-MathF.Exp(-6f*Math.Clamp(dt,0,.10f)))
            : wanted;
        // Keep the camera's sightline over known terrain, shorten it when a ridge threatens to occlude the craft.
        var eyeSafe = focus;
        for (int i=1;i<=8;i++)
        {
            var probe = Vector3.Lerp(focus,smoothed,i/8f);
            if (Height(probe) is not { } floor || probe.Y<floor+.24f) break;
            eyeSafe=probe;
        }
        if (Vector3.DistanceSquared(eyeSafe,focus)<.01f)
            eyeSafe = focus + Vector3.UnitY*.75f - forward*.10f;
        chaseEye = eyeSafe;
        return new View(eyeSafe,focus);
    }

    internal record TraversePlan(float HeadingDegrees,float RequestedDistanceM,float PlannedDistanceM,Vector2 Start,Vector2 Goal,string Limit);
    /// <summary>A short scenic virtual route. Never changes state, never extends the existing guard.</summary>
    internal TraversePlan? PlanTraverse(float heading,float requestedDistance)
    {
        if(!Active||Mode==FlightMode.Landing||_takingOff||!float.IsFinite(heading)||heading<0||heading>=360||
            !float.IsFinite(requestedDistance)||requestedDistance<2||requestedDistance>10000||
            Height(Position) is not {} ground||Position.Y-ground<1.1f)return null;
        var start=new Vector2(Position.X,Position.Z);
        var dir=Forward(float.DegreesToRadians(heading));var axis=new Vector2(dir.X,dir.Z);
        var fromRover=start-_rover;
        var escape=fromRover.Length()<_roverKeepOut;
        if(fromRover.Length()<_roverKeepOut+.45f&&
            (fromRover.LengthSquared()<1e-7f||Vector2.Dot(Vector2.Normalize(fromRover),axis)<.4f))return null;
        if(escape&&Position.Y<_roverY+_roverClearanceHeight)return null;
        var cap=Math.Min(requestedDistance,25f);
        var limit=requestedDistance>cap?"SCENIC_SEGMENT_CAP":"REQUESTED_DISTANCE";
        float available=0;
        for(float d=.25f;d<=cap+.0001f;d+=.25f)
        {
            var point=start+axis*d;
            if(Vector2.DistanceSquared(point,new(_start.X,_start.Z))>(Radius-.65f)*(Radius-.65f)){limit="EXISTING_RADIUS";break;}
            bool within=Vector2.DistanceSquared(point,_rover)<(_roverKeepOut+(d>.5f?.20f:0))*(_roverKeepOut+(d>.5f?.20f:0));
            if(within&&!escape){limit="ROVER_KEEP_OUT";break;}
            if(!within)escape=false;
            if(Height(new(point.X,Position.Y,point.Y)) is not {} floor||Position.Y-floor<Clearance+.10f){limit="GROUND_SUPPORT_OR_CLEARANCE";break;}
            if(_rocks is not null&&Underside is not null&&At(new(point.X,Position.Y,point.Y),float.DegreesToRadians(heading),_leaving,out _)!=MotionLimit.None){limit="ROCKS";break;}
            available=d;
        }
        // Never end a bounded route above the rover, where automatic landing would be refused.
        if(available<2||escape)return null;
        return new(heading,requestedDistance,available,start,start+axis*available,limit);
    }
    private float? Height(Vector3 p) => Ground(p.X,-p.Z) is float h && float.IsFinite(h) ? h : null;
    private static float Wrap(float a) => MathF.IEEERemainder(a,MathF.Tau);
    private static Vector3 Forward(float yaw) => new(MathF.Sin(yaw),0,-MathF.Cos(yaw));
}

using System.Numerics;

namespace PlanetaryExpeditions;

// Pick-up, handover and chase/onboard interaction adapted from Observatory's virtual drone (learn 89abc5f0).
// This is deterministic animation for the game, not a model of Mars rotorcraft flight.
internal sealed class DroneFlight
{
    internal const float HandoverSeconds = 1.2f;
    internal const float Radius = 35f;
    internal const float Ceiling = 14f;
    private const float Clearance = .28f;
    private const float MaxStep = 1f / 120f;
    private const float SurveyHeight = 3.4f;
    private const float RoverKeepOut = 1.9f;
    private readonly Vector3 _start;
    private readonly Vector2 _rover;
    private float _idle;
    private Vector3 _velocity;
    private float _orbitYaw, _orbitPitch = .36f;
    private Vector3? _chaseEye;
    private bool _takingOff;
    private float _desiredAltitude;
    public Func<float, float, float?> Ground { get; set; }
    public Vector3 Position { get; private set; }
    public float Yaw { get; private set; }
    public float RotorTime { get; private set; }
    public bool Onboard { get; private set; }
    public FlightMode Mode { get; private set; }
    public bool Active => Mode != FlightMode.Parked;

    internal enum FlightMode { Parked, Survey, Manual, Landing }
    internal readonly record struct Stick(float Forward, float Side, float Up, float Turn, bool Fast = false)
    {
        public bool Engaged => Forward != 0 || Side != 0 || Up != 0 || Turn != 0;
    }
    internal readonly record struct View(Vector3 Eye, Vector3 Target);
    public DroneFlight(Vector3 start, Vector3 rover, Func<float,float,float?> ground)
    {
        Position = _start = start;
        _rover = new Vector2(rover.X, rover.Z);
        Ground = ground;
    }

    public bool Launch()
    {
        if (Active || Height(Position) is null) return false;
        _takingOff = true;
        _desiredAltitude = 2.5f;
        _velocity = Vector3.Zero;
        _idle = 0;
        _orbitYaw = 0;
        _orbitPitch = .36f;
        _chaseEye = null;
        Onboard = false;
        Mode = FlightMode.Survey;
        return true;
    }

    public void Land()
    {
        if (!Active) return;
        _takingOff = false;
        Mode = FlightMode.Landing;
    }

    public void ToggleView()
    {
        if (!Active) return;
        Onboard = !Onboard;
        _chaseEye = null;
    }

    public void Orbit(float horizontal, float vertical)
    {
        if (!Active || Onboard) return;
        _orbitYaw = MathF.IEEERemainder(_orbitYaw + horizontal, MathF.Tau);
        _orbitPitch = Math.Clamp(_orbitPitch + vertical, .09f, 1.10f);
    }

    public void Update(float dt, Stick stick)
    {
        if (dt <= 0 || !float.IsFinite(dt)) return;
        dt = Math.Min(dt, .10f);
        int steps = (int)MathF.Ceiling(dt / MaxStep);
        for (int i = 0; i < steps && Active; i++)
            Tick(dt / steps, stick);
    }

    private void Tick(float dt, Stick stick)
    {
        if (Height(Position) is not { } floor) return;
        RotorTime += dt;
        if (Mode == FlightMode.Landing)
        {
            _velocity = Vector3.Zero;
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
        else if (Mode == FlightMode.Manual && (_idle += dt) >= HandoverSeconds)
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
        var nearRover = new Vector2(proposed.X,proposed.Z)-_rover;
        if (offset.LengthSquared()>Radius*Radius || nearRover.LengthSquared()<RoverKeepOut*RoverKeepOut
            || Height(proposed) is null)
        {
            proposed = proposed with { X=Position.X, Z=Position.Z };
            _velocity = _velocity with { X=0,Z=0 };
        }
        if (Height(proposed) is not { } ground) return;
        var min = ground+Clearance;
        if (_takingOff) min = Math.Min(min,Position.Y);
        if (proposed.Y<min || proposed.Y>ground+Ceiling)
            _velocity = _velocity with { Y=0 };
        Position = proposed with { Y=Math.Clamp(proposed.Y,min,ground+Ceiling) };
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
            return new View(eye, eye+forward*6f-Vector3.UnitY*1.05f);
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

    private float? Height(Vector3 p) => Ground(p.X,-p.Z) is float h && float.IsFinite(h) ? h : null;
    private static float Wrap(float a) => MathF.IEEERemainder(a,MathF.Tau);
    private static Vector3 Forward(float yaw) => new(MathF.Sin(yaw),0,-MathF.Cos(yaw));
}

using System.Numerics;
using PlanetaryExpeditions;

/// <summary>CPU checks for the game's onboard camera, not hardware or live GLFW input.</summary>
internal static class DroneLookCheck
{
    public static void Run()
    {
        var flight = NewFlight();
        Require(flight.Launch(), "launch");
        for(var i=0;i<360;i++) flight.Update(1f/120f,default);
        flight.ToggleView();
        var neutral = LegacyNeutral(flight);
        Require(flight.Camera(1f/60f) == neutral, "neutral onboard no longer matches the original shot");
        flight.Orbit(MathF.PI/2, .5f);
        var turned = flight.Camera(1f/60f);
        Require(turned.Eye == neutral.Eye, "looking moved the camera mount");
        var direction = Vector3.Normalize(turned.Target-turned.Eye);
        var pitch = MathF.Atan2(-1.05f,6f)+.5f;
        var heading = flight.Yaw+MathF.PI/2;
        var expected = new Vector3(MathF.Sin(heading)*MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(heading)*MathF.Cos(pitch));
        Require(Vector3.Distance(direction,expected)<1e-5f && direction.Y>0, "right-drag did not aim above the horizon and to the side");
        Require(MathF.Abs(Vector3.Distance(turned.Eye,turned.Target)-Vector3.Distance(neutral.Eye, neutral.Target))<1e-5f,"focus distance changed");
        flight.ResetOnboardLook();
        Require(flight.Camera(1f/60f)==neutral,"explicit recenter failed");
        Console.WriteLine("PASS onboard: +90deg yaw and +28.65deg pitch offset aim above horizon; camera mount/focus distance unchanged; Home recenters exact neutral shot");

        flight.Orbit(0,100);
        CheckPitch(flight,85);
        flight.Orbit(0,-100);
        CheckPitch(flight,-85);
        flight.Orbit(0,10);
        CheckPitch(flight,85);
        var limited = flight.Camera(1f/60f);
        flight.Orbit(float.NaN,1);
        flight.Orbit(1,float.PositiveInfinity);
        Require(flight.Camera(1f/60f)==limited,"nonfinite drag changed camera");
        flight.Orbit(float.MaxValue,0);
        Require(float.IsFinite(flight.Camera(1f/60f).Target.X),"finite large yaw corrupted the aim");
        CheckPitch(flight,85);
        flight.ResetOnboardLook();
        flight.Orbit(20*MathF.Tau+.2f,0);
        var wrapped = Vector3.Normalize(flight.Camera(1f/60f).Target-neutral.Eye);
        flight.ResetOnboardLook();
        flight.Orbit(.2f,0);
        Require(Vector3.Distance(wrapped,Vector3.Normalize(flight.Camera(1f/60f).Target-neutral.Eye))<1e-5f,"yaw wrap mismatch");
        Console.WriteLine("PASS camera guard: ±85deg pitch, no vertical singularity, recovery from clamp, finite yaw wrap and nonfinite drag refusal");

        flight.ToggleView();
        flight.Orbit(.4f,.1f);
        // The chase orbit is unchanged; switching back to it preserves its earlier orientation.
        var chase = FreshChase(flight);
        flight.ToggleView();
        Require(flight.Camera(1f/60f)==LegacyNeutral(flight),"onboard transition retained stale look");
        flight.Orbit(.5f,.8f);
        flight.ToggleView();
        Require(FreshChase(flight)==chase,"onboard drag modified the chase orbit");
        flight.ToggleView();
        Require(flight.Camera(1f/60f)==LegacyNeutral(flight),"re-entering onboard did not recenter");
        Console.WriteLine("PASS V transitions: independent chase and onboard orientation, recentered neutral onboard view");

        CompareReplay();
    }

    private static void CompareReplay()
    {
        var plain=NewFlight(); var looking=NewFlight();
        Require(plain.Launch() && looking.Launch(), "replay launch");
        var count=0;
        for(var i=0;i<720;i++)
        {
            if(i==120 || i==480 || i==600) { plain.ToggleView(); looking.ToggleView(); }
            if(i%3==0) looking.Orbit(.031f,-.027f);
            if(i==300) looking.ResetOnboardLook();
            var stick = i is >=240 and <480 ? new DroneFlight.Stick(.7f,.5f,.4f,.2f) : default;
            plain.Update(1f/120f,stick);looking.Update(1f/120f,stick);
            _=plain.Camera(1f/120f);_=looking.Camera(1f/120f);
            SameFlight(plain,looking); count++;
        }
        plain.Land();looking.Land();
        for(var i=0;i<2400 && plain.Active;i++)
        {
            looking.Orbit(-.05f,.03f);
            plain.Update(1f/120f,default);looking.Update(1f/120f,default);
            SameFlight(plain,looking); count++;
        }
        Require(!plain.Active && !looking.Active,"replay did not land");
        Require(plain.Launch() && looking.Launch(),"relaunch");
        Require(!looking.Onboard,"relaunch must start in chase");
        looking.ToggleView();
        Require(looking.Camera(1f/60f)==LegacyNeutral(looking), "relaunch did not clear look");
        Console.WriteLine($"PASS flight isolation: exact public flight state at all {count} ticks (survey, manual, landing), same landing, neutral next launch");
    }

    private static DroneFlight NewFlight() => new(Vector3.Zero,new Vector3(25,0,0),(_,_)=>0f);
    private static DroneFlight.View FreshChase(DroneFlight flight)
    {
        Vector3? previous = null;
        return flight.Camera(1f/60f,false,ref previous);
    }
    private static DroneFlight.View LegacyNeutral(DroneFlight flight)
    {
        var forward = new Vector3(MathF.Sin(flight.Yaw),0,-MathF.Cos(flight.Yaw));
        var eye = flight.Position + forward*.35f + Vector3.UnitY*.22f;
        return new(eye, eye+forward*6f-Vector3.UnitY*1.05f);
    }
    private static void CheckPitch(DroneFlight flight,float degrees)
    {
        var view=flight.Camera(1f/60f);
        var aim=Vector3.Normalize(view.Target-view.Eye);
        Require(MathF.Abs(MathF.Asin(aim.Y)*180f/MathF.PI-degrees)<.001f &&
            new Vector2(aim.X,aim.Z).Length()>.08f,"invalid pitch clamp");
    }
    private static void SameFlight(DroneFlight a,DroneFlight b) => Require(a.Position==b.Position && a.Yaw==b.Yaw && a.RotorTime==b.RotorTime && a.Mode==b.Mode && a.Onboard==b.Onboard,"camera altered simulation");
    private static void Require(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
}

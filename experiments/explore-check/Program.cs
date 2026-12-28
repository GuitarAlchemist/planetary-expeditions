using System.Numerics;
using PlanetaryExpeditions;

var wheel = new ExploreWheel();
ExploreAction[] picks = [ExploreAction.Walk,ExploreAction.Orbit,ExploreAction.Sweep,ExploreAction.Drone];
void Check(bool passed, string name)
{
    if (!passed) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
wheel.PressTab(picks);
Check(wheel.ReleaseTab() is null && wheel.Open, "neutral release latches");
wheel.Point(new(100,0));
Check(wheel.Pick() == ExploreAction.Orbit && !wheel.Open, "click selects right action");
for (int i = 0; i < picks.Length; i++)
{
    wheel.PressTab(picks);
    wheel.Point(100 * ExploreWheel.Spoke(i,picks.Length));
    Check(wheel.ReleaseTab() == picks[i] && !wheel.Open, $"press-point-release {picks[i]}");
}
wheel.PressTab(picks);
wheel.Point(new(100,0));
wheel.Cancel();
Check(wheel.ReleaseTab() is null && !wheel.Open, "cancel disarms release");
wheel.PressTab(picks);
wheel.PressTab(picks);
Check(!wheel.Open, "Tab toggles a latched menu");
var rover = new Vector3(1, 0, 2);
float? Flat(float _, float __) => 0;
float? Hill(float _, float __) => 2;
var orbit = RoverCinema.View(ExploreAction.Orbit, 0, rover, Flat)!.Value;
Check(RoverCinema.View(ExploreAction.Orbit, 0, rover, Flat) == orbit, "deterministic for same time");
Check(Vector3.Distance(orbit.Eye,RoverCinema.View(ExploreAction.Orbit,30,rover,Flat)!.Value.Eye) < 1e-5f,"orbit closes");
Check(RoverCinema.View(ExploreAction.Sweep, 0, rover, Flat) != orbit,"sweep and orbit are different");
Check(RoverCinema.View(ExploreAction.Sweep, 0, rover, Hill)!.Value.Eye.Y > 2.65f,"ground clearance over raised samples");
Check(RoverCinema.View(ExploreAction.Sweep, 0, rover, (_,_)=>null) is null,"no-data refuses shot");


var ring = ExploreRing.For(1280,720);
Check(Math.Abs(ring.Outer - 259.2f)<.001f && Math.Abs(ring.Inner/ring.Outer-.44f)<.0001f,
    "Observatory landscape outer radius and annular inner ratio");
Check(Math.Abs(ExploreRing.For(600,800).Outer-264)<.001f,"Observatory portrait radius");
for (int n=2;n<=7;n++)
for (int i=0;i<n;i++)
{
    var (a,b)=ExploreRing.Sector(i,n);
    Check(Math.Abs((b-a)-(MathF.Tau/n-2*ExploreRing.AngularGap))<.0001f,
        $"annular angular gap {n}/{i}");
    var actions=Enum.GetValues<ExploreAction>()[..n];
    wheel.Latch(actions);
    wheel.Point(ring.LabelRadius*ExploreWheel.Spoke(i,n), ring.Inner);
    Check(wheel.Pick()==actions[i],$"visible sector/hit agreement {n}/{i}");
}
var hidpi = ExploreRing.PointerOffset(new(350,180),new(600,360),new(1200,720));
Check(Vector2.Distance(hidpi,new Vector2(100,0))<.001f,"HiDPI cursor maps to framebuffer pixels");
wheel.Latch(picks);
wheel.Point(ExploreWheel.Spoke(0,picks.Length)*(ring.Inner-.1f),ring.Inner);
Check(wheel.Pick() is null && wheel.Open,"entire visual inner disc is neutral");
wheel.Step(1);
Check(wheel.Selected==0,"scroll starts selection");
wheel.Step(-1);
Check(wheel.Selected==picks.Length-1,"scroll wraps selection");
Check(wheel.ReleaseTab() is null && wheel.Open,"latched scroll wheel ignores stale Tab release");
wheel.FocusChanged(false);
Check(!wheel.Open && wheel.Pick() is null && wheel.ReleaseTab() is null,"focus loss cancels latch and disarms pick");
wheel.PressTab(picks);
wheel.Point(new(100,0));
wheel.FocusChanged(false);
Check(wheel.ReleaseTab() is null && !wheel.Open,"focus loss cancels held Tab release");
wheel.Latch([ExploreAction.Jezero,ExploreAction.Phobos]);
wheel.Point(100*ExploreWheel.Spoke(0,2));
Check(wheel.Pick()==ExploreAction.Jezero,"moon return is a selectable action");

ExploreScrollAction Scroll(double step,bool scope=false,bool allowed=true,bool open=false,bool moon=false,
    bool available=true,bool focus=true,bool minimum=false) => ExploreInput.Scroll(step,focus,scope,allowed,open,moon,available,minimum);
Check(Scroll(1)==ExploreScrollAction.EnterScope,"scroll up enters Scope directly from ground");
Check(Scroll(-1)==ExploreScrollAction.OpenWheel,"scroll down opens radial wheel");
Check(Scroll(1,scope:true,allowed:false)==ExploreScrollAction.ZoomScope &&
      Scroll(-1,scope:true,allowed:false)==ExploreScrollAction.ZoomScope,"Scope owns both scroll directions");
Check(Scroll(-1,scope:true,minimum:true)==ExploreScrollAction.ExitScope &&
      Scroll(-10,scope:true,minimum:true)==ExploreScrollAction.ExitScope &&
      Scroll(1,scope:true,minimum:true)==ExploreScrollAction.ZoomScope,"down at minimum exits scope exactly once, up retains zoom");
Check(Scroll(-10,scope:true,minimum:false)==ExploreScrollAction.ZoomScope,"multi-notch reaching minimum does not also exit");
var named=ExploreLabels.JezeroChoices(true,true,true,true);
Check(!named.Contains(ExploreAction.Scope) && named.Contains(ExploreAction.Rover) && named.Contains(ExploreAction.Drone) &&
      ExploreLabels.Name(ExploreAction.Rover)=="Perseverance" && ExploreLabels.Name(ExploreAction.Drone)=="Ingenuity" &&
      ExploreLabels.Name(ExploreAction.Phobos)=="Phobos" && ExploreLabels.Name(ExploreAction.Deimos)=="Deimos",
    "wheel has exact proper names, distinct robot actions, no Scope");
Check(!ExploreLabels.JezeroChoices(false,false,false,false).Contains(ExploreAction.Rover),"unavailable rover never selectable");
foreach(var pair in new[]{ExploreAction.Rover,ExploreAction.Drone,ExploreAction.Phobos,ExploreAction.Deimos})
{
    wheel.Latch(named); wheel.Point(ring.LabelRadius*ExploreWheel.Spoke(named.IndexOf(pair),named.Count),ring.Inner);
    Check(wheel.Pick()==pair,$"named sector selects correct action {ExploreLabels.Name(pair)}");
}
Check(Scroll(1,open:true)==ExploreScrollAction.StepWheel,"open wheel owns scroll without entering Scope");
Check(Scroll(1,moon:true)==ExploreScrollAction.OpenWheel &&
      Scroll(-1,moon:true)==ExploreScrollAction.OpenWheel,"both scroll directions open moon wheel, not Scope");
Check(Scroll(1,available:false)==ExploreScrollAction.OpenWheel,"without Scope availability scroll opens wheel");
Check(Scroll(1,allowed:false)==ExploreScrollAction.Ignore &&
      Scroll(-1,allowed:false)==ExploreScrollAction.Ignore,"flight or hop blocks both scroll directions");
Check(Scroll(1,focus:false)==ExploreScrollAction.Ignore &&
      Scroll(-1,focus:false,scope:true)==ExploreScrollAction.Ignore,"unfocused input ignored in both modes");
Check(Scroll(0)==ExploreScrollAction.Ignore && Scroll(double.NaN)==ExploreScrollAction.Ignore,
    "zero or nonfinite wheel input ignored");


var telescope = new TelescopePilot();
var eye = new Vector3(3,2,4);
var target = eye + Vector3.UnitZ;
const float wideFov = 1.1f;
Check(Scroll(1)==ExploreScrollAction.EnterScope && telescope.Open(eye,target,wideFov,Flat)
    && telescope.Power==TelescopePilot.InitialPower,"first upward scroll opens actual optics at initial 12x only");
Check(Scroll(1,scope:telescope.Active,allowed:false)==ExploreScrollAction.ZoomScope,
    "next upward scroll belongs only to active optics");
telescope.AdjustPower(1);
Check(telescope.Power==15,"one actual zoom notch is 12x to 15x, not two steps");
telescope.AdjustPower(-1);
Check(telescope.Power==12,"one downward notch returns to 12x");
var returnPose = telescope.Close();
Check(!telescope.Active && returnPose.Eye==eye && returnPose.Target==target && returnPose.VerticalFov==wideFov,
    "closing actual optics restores the exact walking pose and FOV");
RoverCheck.Run(Check);
R64VirtualRouteProfileCheck.Run(Check);

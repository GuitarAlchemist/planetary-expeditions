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

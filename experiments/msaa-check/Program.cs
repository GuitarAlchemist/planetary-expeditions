// No arguments runs CPU checks; only the explicit "ab" command may run the measurement.
using PlanetaryExpeditions.MsaaCheck;

if (args is []) return CpuChecks.Run();
if (args is ["ab", .. var options]) return GpuAb.Run(options);
if (args is ["score", .. var captures]) return CapturedWalkScore.Run(captures);
Console.Error.WriteLine("Usage: MsaaCheck [ab <options> | score <off> <on> <reference> <output.csv>]");
return 2;
using System.Globalization;
using System.Numerics;
using YamlDotNet.Serialization;

namespace PlanetaryExpeditions;

internal sealed class DroneRecipe
{
    internal const string Variable = "PLANETARY_DRONE_RECIPE";
    private readonly Step[] steps;
    private DroneRecipe(Step[] steps) => this.steps=steps;
    private readonly record struct Step(string Name, int Seconds);

    public static bool Enabled(string? value) => value=="1";

    public static void ValidateContext(bool hidden, bool neighbor, bool capture, bool drone, bool conflictingSmoke)
    {
        if (!hidden || !neighbor || !capture || !drone || conflictingSmoke)
            throw new InvalidDataException("Drone recipe requires hidden drone mode, neighbor terrain, capture directory, and no competing smoke.");
    }

    public static DroneRecipe Parse(string yaml)
    {
        if (yaml.Length > 4096) throw new InvalidDataException("Recipe exceeds 4096 characters");
        List<Dictionary<string,string>> commands;
        try { commands = new DeserializerBuilder().WithDuplicateKeyChecking().Build().Deserialize<List<Dictionary<string,string>>>(yaml); }
        catch(YamlDotNet.Core.YamlException e) { throw new InvalidDataException("Invalid YAML",e); }
        if(commands is null || commands.Count is < 5 or > 20) throw new InvalidDataException("Invalid recipe length");
        var result = new List<Step>();
        int state=0;
        foreach(var command in commands)
        {
            if(command is null || command.Count!=1) throw new InvalidDataException("Exactly one command per step");
            var (name,value)=command.Single();
            int seconds=0;
            switch(name)
            {
                case "launch" when state==0: seconds=Seconds(value);state=1;break;
                case "forward" when state is 1 or 2: seconds=Seconds(value);state=2;break;
                case "camera" when state==2 && value=="onboard":state=3;break;
                case "capture" when state==3 && value=="panorama":state=4;break;
                case "land" when state==4:seconds=Seconds(value);state=5;break;
                default: throw new InvalidDataException($"Unknown or out-of-order recipe command: {name}");
            }
            result.Add(new(name,seconds));
        }
        if(state!=5) throw new InvalidDataException("Recipe must launch, move, capture and land.");
        return new(result.ToArray());
    }

    public List<Sample> Replay(DroneFlight flight, Action<DroneFlight.View>? capture=null)
    {
        if(flight.Active) throw new InvalidDataException("Recipe requires a parked simulated drone.");
        var start=flight.Position;
        var samples=new List<Sample>();var tick=0;
        foreach(var step in steps)
        {
            switch(step.Name)
            {
                case "launch":
                    if(!flight.Launch()) throw new InvalidDataException("Missing launch terrain.");
                    Advance(step.Seconds,default);break;
                case "forward":Advance(step.Seconds,new DroneFlight.Stick(1,0,0,0));break;
                case "camera":flight.ToggleView();break;
                case "land":flight.Land();Advance(step.Seconds,default);break;
            }
            var view=step.Name=="capture" ? flight.Camera(1f/120f) : (DroneFlight.View?)null;
            var pose=view is {} v ? new CameraPose(v.Eye.X,v.Eye.Y,v.Eye.Z,v.Target.X,v.Target.Y,v.Target.Z) : null;
            if(view is {} shot) capture?.Invoke(shot);
            samples.Add(new(tick,step.Name,flight.Position.X,flight.Position.Y,flight.Position.Z,flight.Mode.ToString(),flight.Onboard,view is not null ? capture is null?"intent-only-not-rendered":"callback-completed":null,pose));
        }
        if(flight.Active || flight.Mode!=DroneFlight.FlightMode.Parked)
            throw new InvalidDataException("Recipe did not land within its duration.");
        return samples;

        void Advance(int seconds, DroneFlight.Stick stick)
        {
            for(var i=0;i<seconds*120;i++)
            {
                if(!flight.Active) break;
                flight.Update(1f/120f,stick);tick++;
                var p=flight.Position;
                var d=new Vector2(p.X-start.X,p.Z-start.Z);
                var floor=flight.Ground(p.X,-p.Z);
                if(!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z)||floor is not {} h||!float.IsFinite(h)||p.Y<h-.001f||p.Y>h+DroneFlight.Ceiling+.001f||d.LengthSquared()>DroneFlight.Radius*DroneFlight.Radius+.001f)
                    throw new InvalidDataException("Simulated bounds or terrain exceeded.");
            }
        }
    }
    private static int Seconds(string s) => int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var v) && v is >=1 and <=16 ? v : throw new InvalidDataException("Seconds must be 1..16");
    internal sealed record Sample(int Tick,string Command,float X,float Y,float Z,string Mode,bool Onboard,string? Capture,CameraPose? Camera);
    internal sealed record CameraPose(float EyeX,float EyeY,float EyeZ,float TargetX,float TargetY,float TargetZ);
}

using System.Globalization;
using System.Numerics;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace PlanetaryExpeditions;

internal sealed class DroneRecipe
{
    internal const string Variable = "PLANETARY_DRONE_RECIPE";
    internal const int TicksPerSecond = 120;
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
        List<(string Name, string Value)> commands;
        try { commands = ReadCommands(yaml); }
        catch(YamlDotNet.Core.YamlException e) { throw new InvalidDataException("Invalid YAML",e); }
        if(commands.Count is < 5 or > 20) throw new InvalidDataException("Invalid recipe length");
        var result = new List<Step>();
        int state=0;
        foreach(var (name,value) in commands)
        {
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

    /// <summary>Consume the YAML library's syntax events, not a general object graph. Our recipe is exactly one
    /// document containing a sequence of single-entry scalar mappings; aliases, anchors, tags and nested values
    /// are outside that language. Keep structural validation separate from flight command ordering.</summary>
    private static List<(string Name, string Value)> ReadCommands(string yaml)
    {
        var parser = new Parser(new StringReader(yaml));
        parser.Consume<StreamStart>();
        parser.Consume<DocumentStart>();
        RequirePlainNode(parser.Consume<SequenceStart>());
        var commands = new List<(string, string)>();
        while (!parser.TryConsume<SequenceEnd>(out _))
        {
            if (commands.Count == 20) throw new InvalidDataException("Recipe exceeds 20 steps");
            RequirePlainNode(parser.Consume<MappingStart>());
            var name = parser.Consume<Scalar>();
            var value = parser.Consume<Scalar>();
            RequirePlainNode(name);
            RequirePlainNode(value);
            parser.Consume<MappingEnd>();
            commands.Add((name.Value, value.Value));
        }
        parser.Consume<DocumentEnd>();
        parser.Consume<StreamEnd>();
        return commands;
    }

    private static void RequirePlainNode(NodeEvent node)
    {
        if (!node.Anchor.IsEmpty || !node.Tag.IsEmpty)
            throw new InvalidDataException("Recipe does not support YAML anchors or explicit tags");
    }

    /// <summary>The longest this recipe can fly. It lands sooner if the ground comes first.</summary>
    public int MaxTicks => steps.Sum(step => step.Seconds)*TicksPerSecond;

    /// <param name="onTick">Observes tick 0, just after launch, then each simulated tick. It must only read the flight.</param>
    public List<Sample> Replay(DroneFlight flight, Action<DroneFlight.View>? capture=null, Action<int>? onTick=null)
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
                    onTick?.Invoke(tick);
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
                onTick?.Invoke(tick);
            }
        }
    }
    private static int Seconds(string s) => int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var v) && v is >=1 and <=16 ? v : throw new InvalidDataException("Seconds must be 1..16");
    internal sealed record Sample(int Tick,string Command,float X,float Y,float Z,string Mode,bool Onboard,string? Capture,CameraPose? Camera);
    internal sealed record CameraPose(float EyeX,float EyeY,float EyeZ,float TargetX,float TargetY,float TargetZ);
}

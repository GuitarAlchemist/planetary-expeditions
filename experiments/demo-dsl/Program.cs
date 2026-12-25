using System.Numerics;
using System.Globalization;
using System.Text.Json;
using PlanetaryExpeditions;
using YamlDotNet.Serialization;

var recipe = args.Length == 0 ? File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"jezero.yaml")) : File.ReadAllText(args[0]);
var first = Replay(recipe);
if (JsonSerializer.Serialize(first) != JsonSerializer.Serialize(Replay(recipe)))
    throw new InvalidOperationException("Replay differed");
Reject("- forward: 5");
Reject("- launch: 3\n- launch: 3");
Reject("- launch: 3\n- forward: 999");
Reject("- launch: 3\n- camera: wrong");
Reject("- launch: 3\n- capture: wrong");
Reject("- launch: 3\n- land: 16\n- capture: panorama");
Reject("- launch: 3\n- unknown: 1");
Reject("- launch: 3\n- land: 16");
Reject("- launch: 3\n  launch: 2");
Reject("- launch: 3\n  camera: onboard");
// Valid YAML forms are still handled by the library, not a hand-written line parser.
var compact = "[{launch: '3'}, {forward: 5}, {camera: onboard}, {capture: panorama}, {land: 16}]";
if (JsonSerializer.Serialize(Replay(compact)) != JsonSerializer.Serialize(Replay("- launch: 3\n- forward: 5\n- camera: onboard\n- capture: panorama\n- land: 16")))
    throw new InvalidOperationException("Equivalent YAML forms differ");
Reject("- launch: &seconds 3\n- forward: *seconds\n- camera: onboard\n- capture: panorama\n- land: 16");
Reject("- launch: [3]\n- forward: 5\n- camera: onboard\n- capture: panorama\n- land: 16");
Reject("- launch: !!str 3\n- forward: 5\n- camera: onboard\n- capture: panorama\n- land: 16");
Reject("- launch: 3\n- forward: 5\n- camera: onboard\n- capture: panorama\n- land: 16\n---\n[]");
Console.WriteLine(JsonSerializer.Serialize(first, new JsonSerializerOptions { WriteIndented=true }));
Console.WriteLine("PASS repeat + equivalent YAML forms + 14 negative recipes");
if (DroneRecipe.Enabled(null) || DroneRecipe.Enabled("0") || DroneRecipe.Enabled("other") || !DroneRecipe.Enabled("1"))
    throw new InvalidOperationException("Default recipe activation changed");
DroneRecipe.ValidateContext(true,true,true,true,false);
for(int i=0;i<5;i++)
{
    var valid=new[]{true,true,true,true,false};valid[i]=!valid[i];
    try { DroneRecipe.ValidateContext(valid[0],valid[1],valid[2],valid[3],valid[4]); }
    catch(InvalidDataException) { continue; }
    throw new InvalidOperationException("Accepted invalid recipe context");
}
var callbacks=0;
var result=DroneRecipe.Parse(recipe).Replay(new DroneFlight(new Vector3(100,-200,100),new Vector3(125,-200,100),(_,_)=>-200f),_=>callbacks++);
if(callbacks!=1 || result[^1].Mode!="Parked") throw new InvalidOperationException("Callback or relative terrain");
Console.WriteLine("PASS default off, 5 context refusals, exact one capture callback and nonzero terrain origin");
VideoCheck.Run();
DroneLookCheck.Run();
RoverLaunchCheck.Run();
FlightPresentationCheck.Run();

static void Reject(string yaml)
{
    try { Replay(yaml); }
    catch(InvalidDataException) { return; }
    throw new InvalidOperationException("Accepted invalid recipe: " + yaml);
}

static List<DroneRecipe.Sample> Replay(string yaml)
{
    return DroneRecipe.Parse(yaml).Replay(new DroneFlight(Vector3.Zero,new Vector3(25,0,0),(_,_)=>0f));
}

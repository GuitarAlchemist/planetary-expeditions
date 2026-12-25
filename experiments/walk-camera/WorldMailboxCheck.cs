using System.Numerics;
using PlanetaryExpeditions;

internal static class WorldMailboxCheck
{
    internal static void Run(Action<string,bool,string> check,string folder,string terrain,string shapes)
    {
        var mars=new WalkCamera(TerrainTile.Load(terrain).GroundLevelStage());
        var marsEye=mars.Eye;var marsTarget=mars.Target;
        string world="Mars";WalkCamera current=mars;
        var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(shapes,"measured-moon-shapes.json"))));
        Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",shapes);
        var worldControl=new VirtualWorldControl(Select,()=>new(world,current,world=="Mars"?"native Mars":"NAIF measured body shape; illustrative viewpoint",world=="Mars"?null:hash));
        bool Select(string target)
        {
            if(target=="mars"){world="Mars";current=mars;return true;}
            try
            {
                var destination=target=="phobos"?MoonDestinationPilot.Destination.Phobos:MoonDestinationPilot.Destination.Deimos;
                var stage=MoonDestinationPilot.Create(destination);current=new(stage);world=destination.ToString();return true;
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException){return false;}
        }
        var dir=Directory.CreateDirectory(Path.Combine(folder,"world-"+Guid.NewGuid().ToString("N"))).FullName;
        var box=SceneCommandMailbox.Start(dir);
        int id=1;
        SceneCommandMailbox.Receipt Send(string name,string more="",bool allow=true,bool consume=true)
        {
            File.WriteAllText(Path.Combine(dir,"command.json"),$"{{\"schema\":1,\"session\":\"{box.Session}\",\"id\":{id},\"action\":\"{name}\"{more}}}");
            var r=box.Poll(current,true,world,1,worldControl:worldControl,worldAllowed:allow)!;
            if(consume)id++;
            return r;
        }
        var r=Send("world",",\"target\":\"neretva\"",consume:false);
        check("unregistered destination refuses",r.Status=="REJECTED"&&world=="Mars","no fake local region");
        r=Send("world",",\"target\":\"phobos\"",false);
        check("local mode priority",r.Status=="REFUSED"&&world=="Mars","no forced transition");
        Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",Path.Combine(shapes,"missing-shapes"));
        r=Send("world",",\"target\":\"phobos\"");
        check("missing measured asset refuses",r.Status=="REFUSED"&&world=="Mars","no synthetic fallback");
        Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",shapes);
        r=Send("world",",\"target\":\"phobos\"");
        check("actual NAIF Phobos stage selected",r.Status=="APPLIED"&&r.PreviousWorld=="Mars"&&r.World=="Phobos"&&r.ShapeManifestSha256==hash&&r.BeforePoseSha256!=r.AfterPoseSha256,"new camera and source proof");
        var moonEye=current.Eye;var moonTarget=current.Target;
        r=Send("world",",\"target\":\"phobos\"");
        check("world selection idempotent",r.Status=="APPLIED"&&r.BeforePoseSha256==r.AfterPoseSha256&&current.Eye==moonEye,"no reset");
        r=Send("cinema",",\"preset\":\"moon-panorama-v1\"");
        check("Phobos panorama armed",r.Status=="APPLIED"&&r.Cinema is {Preset:"moon-panorama-v1",TotalTicks:720,Tick:0},"existing moon viewpoint");
        r=Send("world",",\"target\":\"deimos\"");
        check("active panorama refuses world transition",r.Status=="REFUSED"&&world=="Phobos","must stop or complete first");
        for(int i=0;i<720;i++)box.AdvanceCinema(current,1f/60,true,world);
        r=Send("status");
        check("Phobos actual panorama completion",r.Cinema is {State:"COMPLETED",Tick:720}&&current.Eye==moonEye&&Vector3.Distance(current.Target,moonTarget)<.001f,"stationary ground, final view");
        r=Send("world",",\"target\":\"deimos\"");
        check("actual NAIF Deimos stage selected",r.Status=="APPLIED"&&r.PreviousWorld=="Phobos"&&r.World=="Deimos"&&r.ShapeManifestSha256==hash,"distinct body, correct provenance");
        var deimosEye=current.Eye;
        r=Send("cinema",",\"preset\":\"moon-panorama-v1\"");
        check("Deimos panorama armed",r.Status=="APPLIED","native body view");
        for(int i=0;i<720;i++)box.AdvanceCinema(current,1f/60,true,world);
        r=Send("status");
        check("Deimos actual panorama completion",r.Cinema is {State:"COMPLETED",Tick:720}&&current.Eye==deimosEye,"no translation");
        r=Send("world",",\"target\":\"mars\"");
        check("return preserves exact Mars camera",r.Status=="APPLIED"&&r.PreviousWorld=="Deimos"&&r.World=="Mars"&&current==mars&&mars.Eye==marsEye&&mars.Target==marsTarget,"real preserved scene");
        r=Send("cinema",",\"preset\":\"moon-panorama-v1\"");
        check("Moon panorama refuses Mars",r.Status=="REFUSED","no false environment");
        Console.WriteLine("WORLD MAILBOX CPU evidence: "+dir);
    }
}

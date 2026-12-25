using System.Numerics;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class SceneMailboxCheck
{
    // CLI witness for the real filesystem writer: the same runtime consumer, actual CPU camera, no window.
    internal static void Listen(string directory,string terrainPath)
    {
        var stage=TerrainTile.Load(terrainPath).GroundLevelStage();
        var camera=new WalkCamera(stage);
        var mailbox=SceneCommandMailbox.Start(directory);
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while(elapsed.Elapsed.TotalSeconds<15&&!mailbox.Disabled)
        {
            if(mailbox.Poll(camera,true,"Mars",1) is {} r)Console.WriteLine($"{r.Id} {r.Status} {r.AfterPoseSha256}");
            Thread.Sleep(25);
        }
    }
    internal static void Run(Action<string,bool,string> check,string folder,string? terrainPath=null)
    {
        var directory=Directory.CreateDirectory(Path.Combine(folder,"mailbox-"+Guid.NewGuid().ToString("N"))).FullName;
        static float? Ground(float e,float n)=>Math.Abs(e)<10&&n>=-10&&n<=1?0:null;
        var stage=new Stage("CPU mailbox witness",new(0,2,0),new(0,2,-1),100,Vector3.Zero,10,_=>new([]),Ground);
        var camera=new WalkCamera(stage);
        var mailbox=SceneCommandMailbox.Start(directory);
        var ready=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"ready.json")));
        check("ready nonce",ready.RootElement.GetProperty("session").GetString()==mailbox.Session,"new local session");
        try{SceneCommandMailbox.Start(directory);throw new Exception("reused mailbox");}
        catch(InvalidDataException){check("fresh directory",true,"nonempty old session refused");}
        SceneCommandMailbox.Receipt Send(int id,string action,string extra="",string? session=null,bool allow=true)
            => Raw($"{{\"schema\":1,\"session\":\"{session??mailbox.Session}\",\"id\":{id},\"action\":\"{action}\"{extra}}}",allow);
        SceneCommandMailbox.Receipt Raw(string raw,bool allow=true)
        {
            var temp=Path.Combine(directory,"next.tmp");File.WriteAllText(temp,raw);
            File.Move(temp,Path.Combine(directory,"command.json"),true);
            return mailbox.Poll(camera,allow,"Mars-test",7)??throw new Exception("missing receipt");
        }
        var r=Send(1,"status");
        check("status observation",r.Status=="OBSERVED"&&r.NextId==2&&r.BeforePoseSha256==r.AfterPoseSha256&&r.FrameStatus=="NOT_MEASURED"&&r.SceneRevision==7,"no render claim");
        check("exact duplicate ignored",mailbox.Poll(camera,true,"Mars-test",7) is null,"no repeated movement");
        r=Send(2,"look",",\"heading_degrees\":90,\"pitch_degrees\":-10",session:"wrong");
        check("wrong session",r.Status=="REJECTED"&&r.NextId==2&&r.BeforePoseSha256==r.AfterPoseSha256,"no stale session motion");
        r=Send(3,"look",",\"heading_degrees\":90,\"pitch_degrees\":-10");
        check("future ID refused",r.Status=="REJECTED"&&r.NextId==2,"strict monotonic ID");
        r=Send(2,"look",",\"heading_degrees\":90,\"pitch_degrees\":99");
        check("pitch refused",r.Status=="REJECTED"&&r.NextId==2&&r.BeforePoseSha256==r.AfterPoseSha256,"no invalid orientation");
        r=Send(2,"look",",\"heading_degrees\":90,\"heading_degrees\":0,\"pitch_degrees\":0");
        check("duplicate fields refused",r.Status=="REJECTED"&&r.NextId==2,"strict JSON");
        r=Send(2,"look",",\"heading_degrees\":90,\"pitch_degrees\":0,\"unexpected\":true");
        check("unknown field refused",r.Status=="REJECTED"&&r.NextId==2,"strict schema");
        r=Send(2,"look",",\"heading_degrees\":90,\"pitch_degrees\":0,\"ticks\":2");
        check("mixed fields refused",r.Status=="REJECTED"&&r.NextId==2,"typed actions");
        r=Send(2,"look",",\"heading_degrees\":90,\"pitch_degrees\":-10",allow:false);
        check("local operator/mode has priority",r.Status=="REFUSED"&&r.NextId==3&&r.BeforePoseSha256==r.AfterPoseSha256,"consumed but unchanged");
        r=Send(3,"look",",\"heading_degrees\":90,\"pitch_degrees\":-10");
        check("absolute heading pitch",r.Status=="APPLIED"&&camera.Direction.X>.98f&&Math.Abs(camera.Direction.Y+MathF.Sin(float.DegreesToRadians(10)))<1e-5&&camera.Eye==stage.Eye&&r.BeforePoseSha256!=r.AfterPoseSha256,"existing Look");
        r=Send(4,"walk",",\"forward\":1,\"right\":0,\"ticks\":60");
        check("walk fixed CPU ticks",r.Status=="APPLIED"&&r.TicksExecuted==60&&Math.Abs(camera.Eye.X-3)<.001f&&r.NextId==5,"existing Walk at 3m/s");
        var at=camera.Eye;
        r=Send(4,"walk",",\"forward\":-1,\"right\":0,\"ticks\":60");
        check("stale ID cannot replay",r.Status=="REJECTED"&&camera.Eye==at,"no repeated motion");
        r=Send(5,"walk",",\"forward\":1,\"right\":0,\"ticks\":121");
        check("walk tick limit",r.Status=="REJECTED"&&r.NextId==5,"bounded");
        r=Send(5,"look",",\"heading_degrees\":0,\"pitch_degrees\":0");
        check("look north",r.Status=="APPLIED"&&camera.Direction.Z<-.999f,"known heading");
        r=Send(6,"walk",",\"forward\":1,\"right\":0,\"ticks\":120");
        check("walk partially blocked by unknown ground",r.Status=="PARTIAL"&&r.TicksExecuted is >0 and <120&&-camera.Eye.Z<=1,"no missing support traversed");
        r=Send(7,"walk",",\"forward\":1,\"right\":0,\"ticks\":120");
        check("blocked walk exact unchanged",r.Status=="REFUSED"&&r.TicksExecuted==0&&r.BeforePoseSha256==r.AfterPoseSha256,"no height drift");
        var noGroundCamera=new WalkCamera(stage with {Ground=null});
        File.WriteAllText(Path.Combine(directory,"command.json"),$"{{\"schema\":1,\"session\":\"{mailbox.Session}\",\"id\":8,\"action\":\"look\",\"heading_degrees\":0,\"pitch_degrees\":0}}");
        r=mailbox.Poll(noGroundCamera,true,"unknown",8)!;
        check("unsupported camera refuses movement",r.Status=="REFUSED"&&r.BeforePoseSha256==r.AfterPoseSha256,"no fake collision support");
        var persisted=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"receipt.json")));
        check("durable receipt hash and sequence",persisted.RootElement.GetProperty("request_sha256").GetString()==SceneCommandMailbox.Hash(File.ReadAllBytes(Path.Combine(directory,"command.json")))&&
            persisted.RootElement.GetProperty("next_id").GetInt32()==9&&persisted.RootElement.GetProperty("frame_status").GetString()=="NOT_MEASURED","exact request hash & no GPU");
        var blockedDir=Directory.CreateDirectory(Path.Combine(folder,"receipt-blocked-"+Guid.NewGuid().ToString("N"))).FullName;
        var blockedMailbox=SceneCommandMailbox.Start(blockedDir);
        Directory.CreateDirectory(Path.Combine(blockedDir,"receipt.json"));
        File.WriteAllText(Path.Combine(blockedDir,"command.json"),$"{{\"schema\":1,\"session\":\"{blockedMailbox.Session}\",\"id\":1,\"action\":\"status\"}}");
        _=blockedMailbox.Poll(camera,true,"Mars",1);
        check("receipt failure halts mailbox",blockedMailbox.Disabled&&blockedMailbox.Poll(camera,true,"Mars",1) is null,"no uncertain replay");
        Environment.SetEnvironmentVariable(SceneCommandMailbox.Variable,directory);
        check("hidden and replay remain disabled",SceneCommandMailbox.FromEnvironment(false) is null,"does not create files");
        Environment.SetEnvironmentVariable(SceneCommandMailbox.Variable,null);

        if(terrainPath is not null)
        {
            var actual=TerrainTile.Load(terrainPath).GroundLevelStage();
            var actualCamera=new WalkCamera(actual);
            var nativeDir=Directory.CreateDirectory(Path.Combine(folder,"native-"+Guid.NewGuid().ToString("N"))).FullName;
            var native=SceneCommandMailbox.Start(nativeDir);
            File.WriteAllText(Path.Combine(nativeDir,"command.json"),$"{{\"schema\":1,\"session\":\"{native.Session}\",\"id\":1,\"action\":\"walk\",\"forward\":1,\"right\":0,\"ticks\":120}}");
            var result=native.Poll(actualCamera,true,"Mars",1)!;
            check("actual Jezero native terrain",result.Status=="APPLIED"&&result.TicksExecuted==120&&result.BeforePoseSha256!=result.AfterPoseSha256&&
                actual.Ground!(actualCamera.Eye.X,-actualCamera.Eye.Z) is not null,"bounded walk on real tile");
        }
        Console.WriteLine("MAILBOX CPU evidence: "+directory);
    }
}

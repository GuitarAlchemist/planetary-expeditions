using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlanetaryExpeditions;

/// <summary>One explicitly enabled, local mailbox per app run. It is not a network service or input injector.
/// The frame thread consumes at most one bounded virtual-scene command per poll.</summary>
internal sealed class SceneCommandMailbox
{
    public const string Variable="PLANETARY_SCENE_COMMANDS";
    private const int Schema=1,MaxBytes=4096,MaxTicks=120;
    private const float TickSeconds=1f/60;
    private static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false
    };
    private sealed record Command(int Schema,string Session,int Id,string Action,
        float? HeadingDegrees=null,float? PitchDegrees=null,int? Forward=null,int? Right=null,int? Ticks=null,string? Preset=null,int? Side=null,int? Up=null,int? Turn=null,string? View=null,float? Power=null,string? Target=null,float? DistanceM=null);
    internal sealed record Pose(float[] EyeM,float[] TargetM,string CoordinateFrame);
    internal sealed record Receipt(int Schema,string Session,int? Id,int NextId,string Status,string Reason,string? Action,
        string RequestSha256,string World,int SceneRevision,bool CanMove,Pose? Before,Pose? After,string? BeforePoseSha256,string? AfterPoseSha256,
        int TicksExecuted,CinemaProgress? Cinema,VirtualRobotControl.Observation? Robots,string? RobotsBeforeSha256,string? RobotsAfterSha256,VirtualTelescopeControl.Observation? Scope,string PreviousWorld,string? WorldProvenance,string? ShapeManifestSha256,SceneContext? Scene,string FrameStatus="NOT_MEASURED");
    internal sealed record SceneContext(double SunAzimuth,double SunElevation,int FractalSeed,int GravelLayoutSeed);
    internal sealed record CinemaProgress(string Preset,string State,int Tick,int TotalTicks,string RouteSha256);
    private readonly string directory;
    public string Session {get;}
    private int nextId=1;
    private string? lastExamined;
    private bool disabled;
    private LiveCameraCinema? cinema;
    private string? cinemaWorld;
    public bool CinemaActive=>cinema?.Active==true;
    public bool ShowSol91Navigation=>cinema is {PresetName: LiveCameraCinema.Sol91Preset, State: "RUNNING" or "COMPLETED"};
    public bool StopCinema(string reason="LOCAL_STOP")
    {
        if(!CinemaActive)return false;cinema!.Stop(reason);return true;
    }
    public void AdvanceCinema(WalkCamera camera,float dt,bool canContinue,string? world=null)
        =>cinema?.Advance(camera,dt,canContinue&&!disabled&&(world is null||world==cinemaWorld));
    private SceneCommandMailbox(string path,string session)=>(directory,Session)=(path,session);
    public bool Disabled=>disabled;

    /// <summary>Fresh empty local, non-reparse directory only; new session nonce must be present in every command.</summary>
    internal static SceneCommandMailbox Start(string path,string? sceneConfigPath=null)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal))
            throw new InvalidDataException("Mailbox requires an absolute path on a local disk.");
        var absolute=Path.GetFullPath(path);
        if(OperatingSystem.IsWindows()&&new DriveInfo(Path.GetPathRoot(absolute)!).DriveType!=DriveType.Fixed)
            throw new InvalidDataException("Mailbox requires a fixed local disk.");
        var dir=new DirectoryInfo(absolute);
        if(!dir.Exists||dir.EnumerateFileSystemInfos().Any())
            throw new InvalidDataException("Mailbox directory must exist and be empty; use a fresh one per run.");
        for(var ancestor=dir;ancestor is not null;ancestor=ancestor.Parent)
            if(ancestor.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Mailbox directory cannot traverse a reparse point.");
        var mailbox=new SceneCommandMailbox(absolute,Guid.NewGuid().ToString("N"));
        var pending=Path.Combine(absolute,"ready-"+mailbox.Session+".tmp");
        try
        {
            using(var ready=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(ready,new {schema=Schema,session=mailbox.Session,next_id=1,pid=Environment.ProcessId,scene_config_path=sceneConfigPath is null?null:Path.GetFullPath(sceneConfigPath),
                    actions=new[]{"status","look","walk","cinema","stop","rover-enter","rover-drive","rover-leave","drone-launch","drone-fly","drone-traverse","drone-view","drone-land","robot-stop","scope-open","scope-close","scope-aim","scope-power","scope-target","world"},frame_status="NOT_MEASURED"},Json);
                ready.Flush(true);
            }
            // No overwrite: concurrent app launches cannot claim the same runtime mailbox.
            File.Move(pending,Path.Combine(absolute,"ready.json"),overwrite:false);
        }
        finally{if(File.Exists(pending))File.Delete(pending);}
        return mailbox;
    }
    internal static SceneCommandMailbox? FromEnvironment(bool interactive,string? sceneConfigPath=null)
    {
        var path=Environment.GetEnvironmentVariable(Variable);
        if(!interactive||string.IsNullOrWhiteSpace(path))return null;
        try
        {
            var mailbox=Start(path,sceneConfigPath);
            Console.WriteLine($"SCENE MAILBOX ready: {mailbox.Session}; camera/cinema/virtual robot actions only; no network, no actual hardware.");
            return mailbox;
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.WriteLine($"SCENE MAILBOX disabled: {ex.Message}");return null;
        }
    }

    internal static string Hash(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static string? PoseHash(Pose? pose)=>pose is null?null:Hash(JsonSerializer.SerializeToUtf8Bytes(pose,Json));
    private static Pose? Snapshot(WalkCamera camera)
    {
        var eye=camera.Eye;var target=camera.Target;
        return Finite(eye)&&Finite(target)?new([eye.X,eye.Y,eye.Z],[target.X,target.Y,target.Z],"engine XYZ m; +X east,+Y up,-Z north"):null;
    }
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static bool Supported(WalkCamera camera)=>camera.CanWalk&&camera.Grounded&&Finite(camera.Eye)&&Finite(camera.Direction)&&
        camera.Ground?.Invoke(camera.Eye.X,-camera.Eye.Z) is {} ground&&float.IsFinite(ground);

    /// <summary>Polling is synchronous, small and bounded. Invalid commands never change a camera or advance the ID.</summary>
    internal Receipt? Poll(WalkCamera camera,bool canMove,string world,int revision,Vector3? rover=null,Vector3? heli=null,VirtualRobotControl? robotControl=null,bool robotAllowed=false,bool canEnterRobot=false,bool terrainCinemaAllowed=false,VirtualTelescopeControl? scopeControl=null,bool scopeAllowed=false,bool canOpenScope=false,VirtualWorldControl? worldControl=null,bool worldAllowed=false,SceneContext? sceneContext=null,MarsLocation? geographicAnchor=null)
    {
        if(disabled)return null;
        var path=Path.Combine(directory,"command.json");
        byte[] bytes;
        try
        {
            if(!File.Exists(path))return null;
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return null;
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(input.Length is <=0 or >MaxBytes)return null;
            bytes=new byte[(int)input.Length];input.ReadExactly(bytes);
            if(input.ReadByte()!=-1)return null;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return null;}
        var hash=Hash(bytes);
        if(hash==lastExamined)return null;
        lastExamined=hash;
        var before=Snapshot(camera);
        var robotsBefore=robotControl?.Observe();
        Command? command=null;
        string status="REJECTED",reason="invalid JSON or schema";
        int executed=0;
        try{command=JsonSerializer.Deserialize<Command>(bytes,Json);}
        catch(JsonException){ }
        if(command is not null)
        {
            reason=Validate(command);
            if(reason=="")
            {
                // The ID is consumed exactly once even for a refused action. Never replay a movement after a failed receipt.
                nextId++;
                if(command.Action=="status"){status="OBSERVED";reason="pose only; no frame evidence";}
                else if(command.Action=="stop")
                {
                    status=StopCinema("STOPPED")?"APPLIED":"REFUSED";reason=status=="APPLIED"?"cinema stopped at last valid pose":"no active cinema";
                }
                else if(command.Action=="world")
                {
                    if(worldControl is null){status="REFUSED";reason="no existing destination controller";}
                    else(status,reason)=worldControl.Command(command.Target,worldAllowed&&!CinemaActive);
                }
                else if(IsScopeAction(command.Action))
                {
                    if(scopeControl is null){status="REFUSED";reason="no virtual telescope controller in this scene";}
                    else(status,reason)=scopeControl.Command(command.Action,scopeAllowed&&!CinemaActive,canOpenScope,command.HeadingDegrees,command.PitchDegrees,command.Power,command.Target);
                }
                else if(IsRobotAction(command.Action))
                {
                    if(robotControl is null){status="REFUSED";reason="no virtual robot controller in this scene";}
                    else (status,reason)=robotControl.Command(command.Action,robotAllowed&&!CinemaActive,canEnterRobot,command.Forward??0,command.Side??0,command.Up??0,command.Turn??0,command.Ticks??0,command.View,command.HeadingDegrees,command.DistanceM);
                }
                else if(CinemaActive||!canMove||!Supported(camera)||before is null)
                {status="REFUSED";reason="walking camera not available or supported, or local input/mode active";}
                else if(command.Action=="cinema")
                {
                    var route=command.Preset==LiveCameraCinema.MoonPreset?world is ("Phobos" or "Deimos")?LiveCameraCinema.PrepareMoon(camera):null:
                        command.Preset==LiveCameraCinema.TraversePreset?terrainCinemaAllowed?LiveCameraCinema.PrepareTraverse(camera,rover,heli):null:
                        command.Preset==LiveCameraCinema.Sol91Preset?terrainCinemaAllowed&&geographicAnchor is {} geo?LiveCameraCinema.PrepareSol91(camera,geo,rover,heli):null:
                        rover is {} anchor?LiveCameraCinema.Prepare(camera,anchor,heli):null;
                    if(route is null){status="REFUSED";reason="no bounded clear cinematic route from current pose";}
                    else{cinema=route;cinemaWorld=world;status="APPLIED";reason="cinema route armed; frames not measured";}
                }
                else if(command.Action=="look")
                {
                    var direction=camera.Direction;
                    var heading=MathF.Atan2(direction.X,-direction.Z);
                    var pitch=MathF.Asin(Math.Clamp(direction.Y,-1,1));
                    camera.Look(float.DegreesToRadians(command.HeadingDegrees!.Value)-heading,float.DegreesToRadians(command.PitchDegrees!.Value)-pitch);
                    status="APPLIED";reason="bounded camera orientation";
                }
                else
                {
                    var targetTicks=command.Ticks!.Value;
                    for(int i=0;i<targetTicks;i++)
                    {
                        var eye=camera.Eye;var target=camera.Target;
                        camera.Walk(command.Forward!.Value,command.Right!.Value,TickSeconds);
                        if(!Supported(camera)||(eye.X==camera.Eye.X&&eye.Z==camera.Eye.Z))
                        {
                            camera.SetView(eye,target); // rollback only this attempted step to its already-supported pose
                            break;
                        }
                        camera.Settle(TickSeconds);executed++;
                    }
                    status=executed==targetTicks?"APPLIED":executed==0?"REFUSED":"PARTIAL";
                    reason=executed==targetTicks?"bounded walk": "contact blocked remaining steps";
                }
            }
        }
        var worldAfter=worldControl?.Observe();
        var after=Snapshot(command?.Action=="world"&&status=="APPLIED"&&worldAfter is not null?worldAfter.Camera:camera);
        var robotsAfter=robotControl?.Observe();
        var receipt=new Receipt(Schema,Session,command?.Id,nextId,status,reason,command?.Action,hash,worldAfter?.World??world,revision,canMove&&!CinemaActive&&Supported(worldAfter?.Camera??camera),
            before,after,PoseHash(before),PoseHash(after),executed,cinema is {} rail?new(rail.PresetName,rail.State,rail.Tick,rail.DurationTicks,rail.RouteSha256):null,robotsAfter,robotsBefore is null?null:Hash(JsonSerializer.SerializeToUtf8Bytes(robotsBefore,Json)),robotsAfter is null?null:Hash(JsonSerializer.SerializeToUtf8Bytes(robotsAfter,Json)),scopeControl?.Observe(),world,worldAfter?.Provenance,worldAfter?.ShapeManifestSha256,sceneContext);
        try
        {
            var temp=Path.Combine(directory,"receipt-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {JsonSerializer.Serialize(output,receipt,Json);output.Flush(true);}
                File.Move(temp,Path.Combine(directory,"receipt.json"),overwrite:true);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            disabled=true;StopCinema("RECEIPT_FAILED");robotControl?.Cancel("RECEIPT_FAILED");Console.WriteLine($"SCENE MAILBOX halted: receipt write failed ({ex.Message}); no further commands.");
        }
        return receipt;
    }

    private static bool IsScopeAction(string action)=>action is "scope-open" or "scope-close" or "scope-aim" or "scope-power" or "scope-target";
    private static bool IsRobotAction(string action)=>action is "rover-enter" or "rover-drive" or "rover-leave" or "drone-launch" or "drone-fly" or "drone-traverse" or "drone-view" or "drone-land" or "robot-stop";
    private string Validate(Command c)
    {
        if(c.Schema!=Schema||c.Session!=Session)return "schema or session mismatch";
        if(c.Id!=nextId||c.Id is <1 or >1_000_000)return "expected exact next monotonic command ID";
        if(c.DistanceM.HasValue&&c.Action!="drone-traverse")return "distance only valid for scenic traversal";
        var look=c.HeadingDegrees.HasValue||c.PitchDegrees.HasValue;
        var walk=c.Forward.HasValue||c.Right.HasValue||c.Ticks.HasValue;
        var robot=c.Side.HasValue||c.Up.HasValue||c.Turn.HasValue||c.View is not null;
        bool optical=c.Power.HasValue||c.Target is not null;
        bool neutral=!look&&!walk&&!robot&&!optical&&c.Preset is null;
        return c.Action switch
        {
            "status" or "stop" or "rover-enter" or "rover-leave" or "drone-launch" or "drone-land" or "robot-stop" or "scope-open" or "scope-close" when neutral=>"",
            "cinema" when !look&&!walk&&!robot&&!optical&&c.Preset is (LiveCameraCinema.Preset or LiveCameraCinema.TraversePreset or LiveCameraCinema.MoonPreset or LiveCameraCinema.Sol91Preset)=>"",
            "look" when !walk&&!robot&&!optical&&c.Preset is null&&c.HeadingDegrees is >=0 and <360&&c.PitchDegrees is >=-85 and <=85=>"",
            "walk" when !look&&!robot&&!optical&&c.Preset is null&&c.Forward is >=-1 and <=1&&c.Right is >=-1 and <=1&&(c.Forward!=0||c.Right!=0)&&c.Ticks is >=1 and <=MaxTicks=>"",
            "rover-drive" when !look&&!optical&&c.Preset is null&&c.Right is null&&c.Side is null&&c.Up is null&&c.View is null&&
                c.Forward is >=-1 and <=1&&c.Turn is >=-1 and <=1&&(c.Forward!=0||c.Turn!=0)&&c.Ticks is >=1 and <=120=>"",
            "drone-fly" when !look&&!optical&&c.Preset is null&&c.Right is null&&c.View is null&&c.Forward is >=-1 and <=1&&
                c.Side is >=-1 and <=1&&c.Up is >=-1 and <=1&&c.Turn is >=-1 and <=1&&(c.Forward!=0||c.Side!=0||c.Up!=0||c.Turn!=0)&&c.Ticks is >=1 and <=240=>"",
            "drone-traverse" when !walk&&!robot&&!optical&&c.Preset is null&&c.HeadingDegrees is >=0 and <360&&c.PitchDegrees is null&&c.DistanceM is >=2 and <=10000=>"",
            "drone-view" when !look&&!walk&&!optical&&c.Preset is null&&c.Side is null&&c.Up is null&&c.Turn is null&&c.View is ("onboard" or "chase")=>"",
            "scope-aim" when !walk&&!robot&&!optical&&c.Preset is null&&c.HeadingDegrees is >=0 and <360&&c.PitchDegrees is >=-89 and <=89=>"",
            "scope-power" when !look&&!walk&&!robot&&c.Preset is null&&c.Target is null&&c.Power is >=6 and <=1000=>"",
            "world" when !look&&!walk&&!robot&&c.Preset is null&&c.Power is null&&c.Target is ("mars" or "phobos" or "deimos")=>"",
            "scope-target" when !look&&!walk&&!robot&&c.Preset is null&&c.Power is null&&c.Target is ("rover" or "ingenuity" or "phobos" or "deimos")=>"",
            _=>"unknown action, mixed fields or outside bounded parameters"
        };
    }
}
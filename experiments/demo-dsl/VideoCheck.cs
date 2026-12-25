using System.Numerics;
using System.Reflection;
using System.Text.Json;
using PlanetaryExpeditions;

/// <summary>CPU checks of the video schedule and manifest. The CPU renderer writes tiny real PNG fixtures; no Vulkan image or full decode is checked.</summary>
internal static class VideoCheck
{
    private static readonly FieldInfo[] FlightState = typeof(DroneFlight).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);

    public static void Run()
    {
        var root=Path.Combine(Path.GetTempPath(),"planetary-video-"+Guid.NewGuid().ToString("N"));
        try
        {
            var recipe=DroneRecipe.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"jezero.yaml")));
            CheckOff(recipe,root);
            foreach(var fps in new[]{15,30}) CheckSequence(recipe,fps,Path.Combine(root,$"fps{fps}"));
            CheckRefusals(recipe,root);
            RailChecks(recipe,root);
        }
        finally { if(Directory.Exists(root)) Directory.Delete(root,recursive:true); }
    }

    private static void CheckOff(DroneRecipe recipe, string root)
    {
        Require(DroneVideo.Open(null,recipe,root) is null && DroneVideo.Open("",null,null) is null,"video is on by default");
        Require(!Directory.Exists(root),"video off touched the disk");
        Console.WriteLine("PASS video off: no recorder, so no callback, and no folder");
    }

    private static void CheckSequence(DroneRecipe recipe, int fps, string directory)
    {
        // Three replays: no observer at all, one that only takes notes, and the video.
        var plain=Flight();
        var plainSamples=JsonSerializer.Serialize(recipe.Replay(plain));
        var noted=Flight();
        var expected=new List<string>();
        var ticks=new List<int>();
        recipe.Replay(noted,null,tick=>{ticks.Add(tick);expected.Add(State(noted));});
        Require(ticks.SequenceEqual(Enumerable.Range(0,ticks.Count)),"simulation ticks are not 0, 1, 2...");

        var video=DroneVideo.Open(fps.ToString(),recipe,directory)!;
        var filmed=Flight();
        var actual=new List<string>();
        var drawn=0;
        bool Draw(string path,DroneFlight.View view,bool onboard) { drawn++;Png.Save(path,new byte[4*2*4],4,2);return true; }
        var samples=JsonSerializer.Serialize(recipe.Replay(filmed,null,tick=>{video.OnTick(filmed,tick,Draw);actual.Add(State(filmed));}));
        Require(samples==plainSamples && State(filmed)==State(plain) && actual.SequenceEqual(expected),"video changed the flight");
        video.Finish(filmed,Draw);
        Require(State(filmed)==State(plain),"the landed hold changed the flight");

        // The comparison above must notice the shared chase state that the video deliberately avoids.
        var shared=Flight();
        var disturbed=new List<string>();
        recipe.Replay(shared,null,_=>{shared.Camera(1f/fps);disturbed.Add(State(shared));});
        Require(!disturbed.SequenceEqual(expected),"state comparison misses a camera that writes to the flight");

        var manifest=Manifest(directory);
        var frames=manifest.Frames;
        var every=120/fps;
        var last=ticks[^1];
        Require(manifest is { Status: "FRAMES_EMITTED", Reason: null } && manifest.Fps==fps && manifest.TicksPerFrame==every
            && manifest.LastSimulatedTick==last && manifest.FrameCount==frames.Count && drawn==frames.Count && manifest.Bytes==frames.Sum(f=>f.Bytes) && manifest.Width==4 && manifest.Height==2,"manifest totals");
        Require(frames.Count==(last+DroneVideo.HoldTicks)/every+1,"frame count");
        for(var i=0;i<frames.Count;i++)
            Require(frames[i].FrameId==i && frames[i].Tick==i*every && frames[i].File==$"frame-{i:D5}.png"
                && File.Exists(Path.Combine(directory,DroneVideo.FolderName,frames[i].File)) && frames[i].Held==(frames[i].Tick>last),$"frame {i}");
        Require(frames.All(f=>f.FovDegrees is null) && !File.ReadAllText(Path.Combine(directory,DroneVideo.FolderName,"manifest.json")).Contains("FovDegrees"),"stock manifest changed");
        var cuts=frames.Where(f=>f.Cut).ToArray();
        Require(frames[0].View=="chase" && cuts.Length==2 && cuts[0] is { View: "onboard", Mode: "Manual", Tick: 600 }
            && cuts[1] is { View: "chase", Mode: "Landing" } && frames[^1] is { View: "chase", Mode: "Parked" },"cuts");
        Console.WriteLine($"PASS video {fps} fps: {frames.Count} contiguous frames, 1 per {every} ticks, landed at tick {last}, cuts at ticks {cuts[0].Tick} and {cuts[1].Tick}; flight state identical at every tick");
    }

    private static void CheckRefusals(DroneRecipe recipe, string root)
    {
        var fresh=Path.Combine(root,"refused");
        foreach(var fps in new[]{"0","1","24","60","-15","015"," 15","15.0","on"})
            Refuse(()=>DroneVideo.Open(fps,recipe,fresh),$"FPS '{fps}'");
        Refuse(()=>DroneVideo.Open("15",null,fresh),"video without recipe");
        Refuse(()=>DroneVideo.Open("15",recipe,null),"video without capture directory");
        var tooLong=DroneRecipe.Parse("- launch: 9\n- forward: 5\n- camera: onboard\n- capture: panorama\n- land: 16");
        Refuse(()=>DroneVideo.Open("15",tooLong,fresh),"31 seconds with the hold");
        Require(!Directory.Exists(fresh),"a refusal touched the disk");

        var used=Path.Combine(root,"used");
        DroneVideo.Open("15",recipe,used);
        Require(Manifest(used).Status=="NOT_MEASURED","an unfinished replay is not NOT_MEASURED");
        Refuse(()=>DroneVideo.Open("15",recipe,used),"directory reuse");

        Interrupted("not-drawn",(_,_,_)=>false,DroneVideo.MaxBytes,0);
        Interrupted("no-file",(_,_,_)=>true,DroneVideo.MaxBytes,0);
        Interrupted("empty-file",(path,_,_)=>{File.WriteAllBytes(path,[]);return true;},DroneVideo.MaxBytes,0);
        Interrupted("too-big",(path,_,_)=>{Png.Save(path,new byte[4*2*4],4,2);return true;},3,0);
        Interrupted("non-png",(path,_,_)=>{File.WriteAllBytes(path,[1]);return true;},DroneVideo.MaxBytes,0);
        var skip=Path.Combine(root,"skip");
        var skipping=DroneVideo.Open("15",recipe,skip)!;
        var f=Flight();
        bool Draw(string path,DroneFlight.View view,bool onboard) {Png.Save(path,new byte[4*2*4],4,2);return true;}
        skipping.OnTick(f,0,Draw);
        Refuse(()=>skipping.OnTick(f,2,Draw),"skipped tick");
        Require(Manifest(skip).Status=="NOT_MEASURED","skipped tick accepted");
        var duplicate=Path.Combine(root,"duplicate");
        var duplicating=DroneVideo.Open("15",recipe,duplicate)!;
        duplicating.OnTick(f,0,Draw);
        Refuse(()=>duplicating.OnTick(f,0,Draw),"duplicate tick");
        Require(Manifest(duplicate).Status=="NOT_MEASURED","duplicate tick accepted");
        var lost=Path.Combine(root,"late-loss");
        var filming=DroneVideo.Open("15",recipe,lost)!;
        var landed=Flight();
        recipe.Replay(landed,null,tick=>filming.OnTick(landed,tick,Draw));
        File.Delete(Path.Combine(lost,DroneVideo.FolderName,"frame-00000.png"));
        Refuse(()=>filming.Finish(landed,Draw),"late frame loss");
        Require(Manifest(lost).Status=="NOT_MEASURED","late loss accepted");
        Console.WriteLine("PASS video evidence: non-PNG, skipped/duplicate ticks and late image loss refused");

        Console.WriteLine("PASS video refusals: 9 FPS values, 2 contexts, duration, reuse, 3 missing frames and byte budget");

        void Interrupted(string name,DroneVideo.Render render,long maxBytes,int framesKept)
        {
            var directory=Path.Combine(root,name);
            var video=DroneVideo.Open("15",recipe,directory,maxBytes)!;
            var flight=Flight();
            Refuse(()=>recipe.Replay(flight,null,tick=>video.OnTick(flight,tick,render)),name);
            var manifest=Manifest(directory);
            Require(manifest is { Status: "NOT_MEASURED", Reason: not null } && manifest.Frames.Count==framesKept,$"{name} manifest");
        }
    }

    private static void RailChecks(DroneRecipe recipe,string root)
    {
        var rails=new CinematicRails();
        var anchor=new Vector3(100,50,-30);
        var first=rails.Shots[0];var second=rails.Shots[1];
        Require(first.At(first.Ticks,anchor)==second.At(0,anchor),"rail join pose and FOV discontinuity");
        Require(rails.At(0,anchor).Eye==anchor+new Vector3(-4,2,2),"first rail endpoint");
        Require(rails.At(1200,anchor).Eye==anchor+new Vector3(4,2.5f,-2),"last rail endpoint");
        Require(rails.At(1200,anchor)==rails.At(4000,anchor),"rail endpoint hold");
        Require(rails.At(300,anchor).FieldOfViewDegrees==46f,"animated FOV");
        foreach(var shot in rails.Shots)
        {
            var previous=shot.At(0,anchor);
            var maxStep=shot.Eye.Length*1.5f/shot.Ticks+.0001f;
            for(var i=1;i<=shot.Ticks;i++)
            {
                var current=shot.At(i,anchor);
                Require(Vector3.Distance(previous.Eye,current.Eye)<=maxStep,$"rail speed bound {i}");
                Require(Vector3.Distance(previous.Eye,current.Eye)<.1f,$"rail continuity {i}");
                Require(CinematicRails.Clear(current,static(_,_)=>50f),$"flat ground clearance {i}");
                previous=current;
            }
        }
        Require(!CinematicRails.Clear(rails.At(0,anchor),static(_,_)=>null),"unknown terrain accepted");
        Require(!CinematicRails.Clear(rails.At(0,anchor),static(_,_)=>55),"blocked terrain accepted");
        var a=Run(15,"rail-a");var b=Run(15,"rail-b");var c=Run(30,"rail-c");
        Require(a.SequenceEqual(b),"rail replay differs");
        Require(a.SequenceEqual(c.Where(f=>f.Tick%8==0)),"rail pose depends on capture frame rate");
        Refuse(()=>DroneVideo.Open("15",recipe,Path.Combine(root,"invalid-shots"),shots:"unrecognized"),"unknown shots");
        Refuse(()=>DroneVideo.Open(null,recipe,Path.Combine(root,"shots-without-video"),shots:CinematicRails.Preset),"rail without video");
        var blocked=DroneVideo.Open("15",recipe,Path.Combine(root,"rail-blocked"),shots:CinematicRails.Preset)!;
        var unknown=new DroneFlight(Vector3.Zero,new Vector3(25,0,0),(x,z)=>Math.Abs(x)<.01f&&Math.Abs(z)<.01f?0f:null);
        Refuse(()=>recipe.Replay(unknown,null,tick=>blocked.OnTick(unknown,tick,(_,_,_)=>throw new InvalidOperationException("blocked rail reached renderer"))),"blocked rail");
        Require(Manifest(Path.Combine(root,"rail-blocked")).Status=="NOT_MEASURED","blocked rail receipt");
        Console.WriteLine("PASS cinematic rails: 1200 bounded-speed tick steps, joined endpoints/FOV, deterministic 15/30fps poses, untouched flight, unknown terrain refusal");

        List<(int Tick,DroneFlight.View View)> Run(int fps,string name)
        {
            var directory=Path.Combine(root,name);
            var video=DroneVideo.Open(fps.ToString(),recipe,directory,shots:CinematicRails.Preset)!;
            var flight=Flight();var expected=Flight();
            var expectedStates=new List<string>();
            var expectedSamples=JsonSerializer.Serialize(recipe.Replay(expected,null,_=>expectedStates.Add(State(expected))));
            var actualStates=new List<string>();
            var poses=new List<(int Tick,DroneFlight.View View)>();
            bool Draw(string path,DroneFlight.View view,bool onboard)
            {
                Require(!onboard && view.FieldOfViewDegrees is >=43 and <=49,"unexpected rail view");
                poses.Add((poses.Count*(120/fps),view));
                Png.Save(path,new byte[4*2*4],4,2);return true;
            }
            var samples=JsonSerializer.Serialize(recipe.Replay(flight,null,tick=>{video.OnTick(flight,tick,Draw);actualStates.Add(State(flight));}));
            video.Finish(flight,Draw);
            Require(expectedSamples==samples && State(expected)==State(flight) && expectedStates.SequenceEqual(actualStates),"rail camera mutated simulation");
            var manifest=Manifest(directory);
            Require(manifest.Frames.All(f=>f.View==CinematicRails.Preset && f.FovDegrees is >=43 and <=49 && !f.Cut),"rail receipt absent");
            return poses;
        }
    }

    private static DroneFlight Flight() => new(Vector3.Zero,new Vector3(25,0,0),static (_,_)=>0f);
    private static string State(DroneFlight flight) => string.Join("|",FlightState.Select(field=>field.GetValue(flight)));
    private static DroneVideo.Manifest Manifest(string directory) =>
        JsonSerializer.Deserialize<DroneVideo.Manifest>(File.ReadAllText(Path.Combine(directory,DroneVideo.FolderName,"manifest.json")))!;

    private static void Refuse(Action action, string what)
    {
        try { action(); }
        catch(InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted "+what);
    }

    private static void Require(bool condition, string what)
    {
        if(!condition) throw new InvalidOperationException("Video check failed: "+what);
    }
}

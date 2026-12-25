using System.Numerics;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlanetaryExpeditions;

/// <summary>
/// Opt-in numbered frames of one recipe replay, for an external encoder. Time is the simulation's tick count, never a
/// wall clock. It only reads the flight: the view choice and the chase smoothing are kept here.
/// </summary>
internal sealed class DroneVideo
{
    internal const string Variable = "PLANETARY_DRONE_VIDEO_FPS";
    internal const string FolderName = "video-frames";
    internal const int HoldTicks = DroneRecipe.TicksPerSecond; // the landed drone stays on screen for one second
    internal const int ChaseTravelTicks = 2*DroneRecipe.TicksPerSecond; // travel seen from outside before the onboard cut
    internal const int MaxTicks = 30*DroneRecipe.TicksPerSecond;
    internal const long MaxBytes = 2L << 30;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented=true };
    private readonly int fps, ticksPerFrame;
    private readonly string directory;
    private readonly long maxBytes;
    private readonly List<Frame> frames = [];
    private readonly CinematicRails? rails;
    private Vector3? chaseEye;
    private bool onboard;
    private int manualTicks, lastTick = -1;
    private int width, height;
    private long bytes;

    /// <summary>Draws the flight as it is now. False if no frame was drawn.</summary>
    internal delegate bool Render(string path, DroneFlight.View view, bool onboard);

    private DroneVideo(int fps, string directory, long maxBytes, CinematicRails? rails)
    {
        this.fps=fps;
        this.rails=rails;
        ticksPerFrame=DroneRecipe.TicksPerSecond/fps;
        this.directory=directory;
        this.maxBytes=maxBytes;
    }

    /// <summary>Null when the variable is unset. Everything is checked before the new folder is made.</summary>
    public static DroneVideo? Open(string? requestedFps, DroneRecipe? recipe, string? captureDirectory, long maxBytes=MaxBytes, string? shots=null)
    {
        if(!string.IsNullOrEmpty(shots) && (shots!=CinematicRails.Preset || string.IsNullOrEmpty(requestedFps)))
            throw new InvalidDataException("Film shots require a valid video FPS and orbit-v1 preset.");
        if(string.IsNullOrEmpty(requestedFps)) return null;
        var fps=requestedFps switch
        {
            "15" => 15,
            "30" => 30,
            _ => throw new InvalidDataException("Drone video FPS must be 15 or 30."),
        };
        if(recipe is null || captureDirectory is null)
            throw new InvalidDataException("Drone video requires the drone recipe and a capture directory.");
        if(recipe.MaxTicks+HoldTicks>MaxTicks)
            throw new InvalidDataException($"Drone video is limited to {MaxTicks/DroneRecipe.TicksPerSecond} simulated seconds.");
        var directory=Path.Combine(captureDirectory,FolderName);
        if(Path.Exists(directory)) throw new InvalidDataException($"Drone video refuses to reuse {directory}.");
        Directory.CreateDirectory(directory);
        using (File.Open(Path.Combine(directory,"capture.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) { }
        var video=new DroneVideo(fps,directory,maxBytes,shots==CinematicRails.Preset?new CinematicRails():null);
        video.Save("NOT_MEASURED","The replay has not finished.");
        return video;
    }

    /// <summary>Call for every simulated tick; draws only those on the frame interval.</summary>
    public void OnTick(DroneFlight flight, int tick, Render render)
    {
        if(tick != lastTick+1 || tick > MaxTicks-HoldTicks) Fail($"Expected simulated tick {lastTick+1}, got {tick}.");
        lastTick=tick;
        if(flight.Mode==DroneFlight.FlightMode.Manual) manualTicks++;
        if(tick%ticksPerFrame==0) Shoot(flight,tick,held:false,render);
    }

    /// <summary>Holds the landed drone on screen, then marks the sequence complete.</summary>
    public void Finish(DroneFlight flight, Render render)
    {
        if(flight.Active || flight.Mode!=DroneFlight.FlightMode.Parked || frames.Count==0) Fail("The flight has not landed.");
        if(frames.Count!=lastTick/ticksPerFrame+1) Fail("Incomplete simulation timeline.");
        for(var tick=frames.Count*ticksPerFrame;tick<=lastTick+HoldTicks;tick+=ticksPerFrame)
            Shoot(flight,tick,held:true,render);
        foreach(var frame in frames)
        {
            var path=Path.Combine(directory,frame.File);
            if(!File.Exists(path) || !TryReceipt(path,out var image) || image.Bytes!=frame.Bytes || image.Sha256!=frame.Sha256)
                Fail($"Frame {frame.FrameId} missing or changed before finalization.");
        }
        // PNG headers, IDs and hashes are present; full decoding and the MP4 receipt belong to the external encoder.
        Save("FRAMES_EMITTED",null);
    }

    private void Shoot(DroneFlight flight, int tick, bool held, Render render)
    {
        // Explicit cuts: takeoff and early travel from outside, the rest of the travel onboard, landing from outside.
        var nowOnboard=rails is null && flight.Mode==DroneFlight.FlightMode.Manual && manualTicks>=ChaseTravelTicks;
        var cut=frames.Count>0 && nowOnboard!=onboard;
        if(cut) chaseEye=null;
        onboard=nowOnboard;
        var view=rails?.At(tick,flight.Position)
            ?? flight.Camera(ticksPerFrame/(float)DroneRecipe.TicksPerSecond,onboard,ref chaseEye);
        if(rails is not null && !CinematicRails.Clear(view,flight.Ground))
            Fail($"Film rail has no verified ground clearance at tick {tick}.");

        var id=frames.Count;
        var name=$"frame-{id:D5}.png";
        var path=Path.Combine(directory,name);
        if(!render(path,view,onboard) || new FileInfo(path) is not { Exists: true, Length: > 0 } file)
        {
            Fail($"Frame {id} at tick {tick} was not drawn.");
            return;
        }
        if(!TryReceipt(path,out var image)) Fail($"Frame {id} is not a renderer-format PNG.");
        if(id==0) (width,height)=(image.Width,image.Height);
        if(image.Width!=width || image.Height!=height) Fail($"Frame {id} resolution changed.");
        bytes+=image.Bytes;
        if(bytes>maxBytes) Fail($"Frames exceed {maxBytes} bytes.");
        frames.Add(new(id,tick,name,rails is not null?CinematicRails.Preset:onboard?"onboard":"chase",cut,held,flight.Mode.ToString(),
            flight.Position.X,flight.Position.Y,flight.Position.Z,flight.Yaw,
            new(view.Eye.X,view.Eye.Y,view.Eye.Z,view.Target.X,view.Target.Y,view.Target.Z),image.Bytes,image.Sha256,view.FieldOfViewDegrees));
    }

    private readonly record struct ImageReceipt(int Width,int Height,long Bytes,string Sha256);

    /// <summary>Recognize the opaque RGB8 format written by the renderer and record its bytes. This is not a PNG decoder.</summary>
    private static bool TryReceipt(string path,out ImageReceipt image)
    {
        image=default;
        try
        {
            using var file=File.OpenRead(path);
            Span<byte> header=stackalloc byte[29];
            if(file.Length<45) return false;
            file.ReadExactly(header);
            ReadOnlySpan<byte> signature=[137,80,78,71,13,10,26,10];
            if(!header[..8].SequenceEqual(signature) || BinaryPrimitives.ReadInt32BigEndian(header[8..12])!=13 ||
                !header[12..16].SequenceEqual("IHDR"u8) || header[24]!=8 || header[25]!=2 || header[26]!=0 || header[27]!=0 || header[28]!=0) return false;
            var w=BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
            var h=BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
            if(w<=0 || h<=0 || (long)w*h>33_554_432) return false;
            Span<byte> end=stackalloc byte[12];file.Seek(-12,SeekOrigin.End);file.ReadExactly(end);
            ReadOnlySpan<byte> trailer=[0,0,0,0,73,69,78,68,174,66,96,130];
            if(!end.SequenceEqual(trailer)) return false;
            file.Seek(0,SeekOrigin.Begin);
            image=new(w,h,file.Length,Convert.ToHexString(SHA256.HashData(file)));
            return true;
        }
        catch(IOException) { return false; }
    }

    private void Fail(string reason)
    {
        Save("NOT_MEASURED",reason);
        throw new InvalidDataException($"Drone video NOT_MEASURED: {reason}");
    }

    private void Save(string status, string? reason)
    {
        var path=Path.Combine(directory,"manifest.json");
        var temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(new Manifest(status,reason,fps,ticksPerFrame,DroneRecipe.TicksPerSecond,lastTick,frames.Count,bytes,width,height,frames),Json));
        File.Move(temp,path,overwrite:true);
    }

    /// <param name="Tick">Simulated tick. For a held frame, the video's own count past touchdown: nothing is simulated.</param>
    internal sealed record Frame(int FrameId,int Tick,string File,string View,bool Cut,bool Held,string Mode,
        float X,float Y,float Z,float Yaw,DroneRecipe.CameraPose Camera,long Bytes,string Sha256,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] float? FovDegrees=null);
    internal sealed record Manifest(string Status,string? Reason,int Fps,int TicksPerFrame,int TicksPerSecond,int LastSimulatedTick,
        int FrameCount,long Bytes,int Width,int Height,List<Frame> Frames);
}

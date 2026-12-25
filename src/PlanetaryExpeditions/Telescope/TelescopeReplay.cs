using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Opt-in close-ups for comparing builds: three fixed aims at three zooms, through the live telescope's own optics.
/// The station, the aims and the zoom are fixed here, never taken from the walking camera or from the mesh being
/// compared. Nothing here reads a clock.
/// </summary>
internal static class TelescopeReplay
{
    internal const string Variable = "PLANETARY_TELESCOPE_REPLAY";
    internal const string Preset = "closeup-v1";
    internal const string RobotsPreset = "closeup-robots-v1";
    internal const string MetalPreset = "closeup-metals-v1";
    internal const string FoilPreset = "closeup-foil-v1";

    internal enum Surface { Ground, Stone, Rover, Ingenuity, SolarPanel, Sky }

    internal readonly record struct Zoom(string Name, int Notches);

    /// <param name="Direction">The view's direction. The live telescope draws with it too: a target one metre from the
    /// eye is too coarse at 1000x.</param>
    /// <param name="Distance">Metres from the eye to the aim point, which may lie inside the stone or the rover.</param>
    internal sealed record Shot(string Name, Surface Expected, float Power, Vector3 Eye, Vector3 Direction, float FieldOfView, float Distance);

    internal readonly record struct Hit(Surface Surface, float Distance, int Vertex);

    /// <summary>Whole wheel notches from the telescope's initial 12x, so a player can reach the same views. The last stops at 1000x.</summary>
    internal static readonly Zoom[] Zooms = [new("modest", 0), new("high", 8), new("extreme", 20)];

    internal const float WideFieldDegrees = 43; // the robot staging view's
    private const float FrameSeconds = 1 / 60f;
    private const int SettleFrames = 240;

    // East and north. The station is where the robot staging view stands.
    private static readonly Vector2 Station = new(.95f, -11.8f);
    private static readonly Vector2 Rock = new(-4.212f, -10.030f); // the highest cobble of the sol4 patch, 0.23 m
    private const float RockAim = .10f;
    private static readonly Vector2 Terrain = new(3.5f, -7.5f); // soil material, between the pebbles
    private static readonly Vector3 Chassis = new(0, .95f, 0); // from the parked rover's origin: the ray meets the hardware in front of it

    internal static bool Enabled(string? value) => value switch
    {
        null or "" or "0" => false,
        Preset or RobotsPreset or MetalPreset or FoilPreset => true,
        _ => throw new InvalidDataException($"{Variable} is 0, {Preset}, {RobotsPreset}, {MetalPreset} or {FoilPreset}."),
    };

    internal static void ValidateContext(bool hidden, bool capture, bool neighbor, bool robots, bool ownView, bool competing)
    {
        if (!hidden || !capture || !neighbor || !robots || ownView || competing)
            throw new InvalidDataException("Telescope replay requires hidden mode, a capture directory, neighbor terrain and robot assets, without --view, --sector or another replay.");
    }

    internal static List<Shot> Shots(Func<float, float, float?> ground, Vector3 rover, Vector3? ingenuity = null)
    {
        var eye = Above(Station, WalkCamera.EyeHeight);
        (string Name, Surface Surface, Vector3 Point)[] aims =
            [("rock", Surface.Stone, Above(Rock, RockAim)), ("terrain", Surface.Ground, Above(Terrain, 0)), ("rover", Surface.Rover, rover + Chassis)];
        var shots = new List<Shot>();
        foreach (var aim in aims)
        {
            foreach (var zoom in Zooms)
            {
                // A telescope of its own for each shot: no shot depends on the one before, nor on the player's.
                var scope = new TelescopePilot();
                if (!scope.Open(eye, aim.Point, float.DegreesToRadians(WideFieldDegrees), ground))
                    throw new InvalidDataException($"The telescope does not open towards {aim.Name}.");
                scope.AdjustPower(zoom.Notches);
                for (var i = 0; i < SettleFrames; i++) scope.Update(FrameSeconds);
                var view = scope.Update(0);
                if (scope.EffectivePower != scope.Power) throw new InvalidDataException($"The zoom has not settled for {aim.Name} {zoom.Name}.");
                shots.Add(new($"{shots.Count + 1:00}-{aim.Name}-{zoom.Name}", aim.Surface, scope.Power, view.Eye, scope.OpticalDirection,
                    view.VerticalFov, Vector3.Distance(view.Eye, aim.Point)));
            }
        }

        if (ingenuity is { } craft)
        {
            // From a fixed nearby station, aim at the original chopper_sp surface.
            // The source mesh extent is about 0.17 x 0.42 m at 0.48 m local height; scale is 1.08.
            // No material or mesh variant chooses this camera.
            var solarEye = Above(new(3.7f, -5.2f), WalkCamera.EyeHeight);
            var solarPoint = craft + new Vector3(.045f * 1.08f, .47964f * 1.08f, .09f * 1.08f);
            foreach (var zoom in Zooms.Take(2))
            {
                var scope = new TelescopePilot();
                if (!scope.Open(solarEye, solarPoint, float.DegreesToRadians(WideFieldDegrees), ground))
                    throw new InvalidDataException("The telescope does not open towards Ingenuity.");
                scope.AdjustPower(zoom.Notches);
                for (var i = 0; i < SettleFrames; i++) scope.Update(FrameSeconds);
                var view = scope.Update(0);
                if (scope.EffectivePower != scope.Power) throw new InvalidDataException("The Ingenuity zoom has not settled.");
                shots.Add(new($"{shots.Count + 1:00}-ingenuity-solar-{zoom.Name}", Surface.SolarPanel, scope.Power, view.Eye,
                    scope.OpticalDirection, view.VerticalFov, Vector3.Distance(view.Eye, solarPoint)));
            }
        }

        return shots;

        Vector3 Above(Vector2 place, float up) => ground(place.X, place.Y) is { } height && float.IsFinite(height)
            ? Geometry.World(place.X, place.Y, height + up)
            : throw new InvalidDataException("Telescope replay has no ground at a fixed place.");
    }

    // Fixed mast and front-arm aims in the parked model frame. Neither payload chooses these cameras.
    internal static List<Shot> MetalShots(Func<float,float,float?> ground,Vector3 rover)
    {
        var eye=ground(-2.2f,-7f) is { } y&&float.IsFinite(y)?Geometry.World(-2.2f,-7f,y+WalkCamera.EyeHeight)
            :throw new InvalidDataException("Metal replay has no ground at its station.");
        (string Name,Vector3 Point)[] aims=[("mast",rover+new Vector3(0,1.25f,.25f)),("arm",rover+new Vector3(-.4f,1.05f,1.2f))];
        var shots=new List<Shot>();
        foreach(var (name,target) in aims)
        foreach(var zoom in Zooms.Take(2))
        {
            var scope=new TelescopePilot();
            if(!scope.Open(eye,target,float.DegreesToRadians(WideFieldDegrees),ground))throw new InvalidDataException($"Cannot open metal replay toward {name}.");
            scope.AdjustPower(zoom.Notches);
            for(var i=0;i<SettleFrames;i++)scope.Update(FrameSeconds);
            var view=scope.Update(0);
            if(scope.EffectivePower!=scope.Power)throw new InvalidDataException($"Metal zoom has not settled for {name}.");
            shots.Add(new($"metal-{name}-{zoom.Name}",Surface.Rover,scope.Power,view.Eye,scope.OpticalDirection,view.VerticalFov,Vector3.Distance(view.Eye,target)));
        }
        return shots;
    }
    // Fixed authored-material witnesses, not computed from whichever payload is enabled.
    // The independent CPU replay checks verify the centre hits and nondegenerate source UV0.
    internal static List<Shot> FoilShots(Func<float,float,float?> ground,Vector3 rover)
    {
        (string Name,Vector2 Station,Vector3 Point)[] aims=[
            ("orange",new(1.1f,0),rover+new Vector3(.5125588f,1.4442968f,.71476173f)),
            ("gray",new(-2.2f,-7f),rover+new Vector3(-.6078987f,1.1587983f,-.08351159f)),
            ("black",new(-2.2f,-7f),rover+new Vector3(-.47087646f,1.6008662f,-1.1953263f))];
        var shots=new List<Shot>();
        foreach(var (name,station,target) in aims)
        {
            var eye=ground(station.X,station.Y) is { } y&&float.IsFinite(y)?Geometry.World(station.X,station.Y,y+WalkCamera.EyeHeight)
                :throw new InvalidDataException("Foil replay has no ground at its station.");
            foreach(var zoom in Zooms.Take(2))
            {
                var scope=new TelescopePilot();
                if(!scope.Open(eye,target,float.DegreesToRadians(WideFieldDegrees),ground))throw new InvalidDataException($"Cannot open foil replay toward {name}.");
                scope.AdjustPower(zoom.Notches);
                for(var i=0;i<SettleFrames;i++)scope.Update(FrameSeconds);
                var view=scope.Update(0);
                if(scope.EffectivePower!=scope.Power)throw new InvalidDataException($"Foil zoom has not settled for {name}.");
                shots.Add(new($"foil-{name}-{zoom.Name}",Surface.Rover,scope.Power,view.Eye,scope.OpticalDirection,view.VerticalFov,Vector3.Distance(view.Eye,target)));
            }
        }
        return shots;
    }
    // Reuse both live observation and live HUD formatting; no replay-specific distance estimator.
    internal static (TelescopeRangefinder.Reading Reading, ScopeRangeSample Sample) ObserveRange(
        Shot shot, int width,int height,Func<float,float,float?>? near,Func<float,float,float?>? distant,
        TelescopeRangefinder.VirtualMeshSurface? rover,Matrix4x4? roverMotion,TelescopeRangefinder.VirtualMeshSurface? ingenuity=null)
    {
        var reading=TelescopeRangefinder.Observe(shot.Eye,shot.Direction,near,distant,rover,roverMotion,ingenuity:ingenuity);
        var sample=ScopeRangeSample.Create(width,height,reading,pulse:true); // fixed pulse phase, never wall time
        return (reading,sample);
    }

    // Range-only extra negative control. Does not alter the previous 9/11 default replay shots.
    internal static Shot SkyRangeShot(Shot reference,Func<float,float,float?> ground)
    {
        var scope=new TelescopePilot();
        var sky=Vector3.Normalize(new Vector3(0,1,-.05f));
        if(!scope.Open(reference.Eye,reference.Eye+sky,float.DegreesToRadians(WideFieldDegrees),ground))
            throw new InvalidDataException("Cannot open virtual scope on sky negative control.");
        for(int i=0;i<SettleFrames;i++)scope.Update(FrameSeconds);
        var view=scope.Update(0);
        return new("range-sky-no-return",Surface.Sky,scope.Power,view.Eye,scope.OpticalDirection,view.VerticalFov,0);
    }

    internal static void CheckRange(string tilePath,string neighborPath,string robotAssets,string? distantPath)
    {
        var tile=TerrainTile.Load(tilePath);var joined=tile.JoinedTo(TerrainTile.Load(neighborPath));
        var stage=tile.GroundLevelStage();
        var robots=new RobotPilot(robotAssets,stage);
        stage=joined.Extend(robots.View(stage,"pair"));
        var mesh=robots.RoverMesh();var rover=new TelescopeRangefinder.VirtualMeshSurface(mesh);
        var heliMesh=robots.HelicopterMesh();var ingenuity=new TelescopeRangefinder.VirtualMeshSurface(heliMesh);
        var far=distantPath is null?null:TerrainTile.Load(distantPath);
        Func<float,float,float?>? distant=far is {} t?(e,n)=>t.OpticalRangeHeight(e,n,2):null;
        var shots=Shots(stage.Ground!,robots.CinemaAnchor??throw new InvalidDataException("Missing rover anchor."),
            robots.IngenuityAnchor??throw new InvalidDataException("Missing Ingenuity anchor."));
        if(shots.Count!=11)throw new InvalidDataException("Default robot replay count changed.");
        using var font=RealText.Open(RealText.DefaultFont,french:false);
        int roverWitness=0;
        foreach(var shot in shots)
        {
            var (read,sample)=ObserveRange(shot,1280,720,joined.DrawnHeight,distant,rover,null,ingenuity:ingenuity);
            var live=TelescopeRangefinder.Observe(shot.Eye,shot.Direction,joined.DrawnHeight,distant,rover,null,ingenuity:ingenuity);
            if(read!=live||sample!=ScopeRangeSample.Create(1280,720,live,true)||
                ScopeRangeReadout.Build(sample).Length==0)throw new InvalidDataException("Replay range readout differs from live.");
            if(shot.Expected==Surface.Rover)
            {
                var independentlyVerified=FirstHit(shot.Eye,shot.Direction,[],0,mesh);
                if(independentlyVerified is not {Surface:Surface.Rover} hit||read.Kind!=TelescopeRangefinder.Source.VirtualRover||
                    Math.Abs(read.Metres-hit.Distance)>.001f)throw new InvalidDataException("Replay actual rover range differs from independent triangle witness.");
                roverWitness++;
            }
            if(shot.Expected==Surface.SolarPanel)
            {
                var independentlyVerified=FirstHit(shot.Eye,shot.Direction,[],0,[],heliMesh);
                if(independentlyVerified is not {Surface:Surface.Ingenuity} hit||read.Kind!=TelescopeRangefinder.Source.VirtualIngenuity||
                    Math.Abs(read.Metres-hit.Distance)>.001f)throw new InvalidDataException("Actual virtual Ingenuity range differs from independent triangle witness.");
            }
            var bearing=ScopeBearingSample.Create(1280,720,shot.Direction,french:false);
            if(bearing.AzimuthTenths is not { } az||bearing.ElevationTenths is not { } el||ScopeBearingReadout.Build(bearing).Length==0)
                throw new InvalidDataException("Missing actual replay compass.");
            var elevation=float.DegreesToRadians(el/10f);var heading=float.DegreesToRadians(az/10f);
            var expectedDirection=new Vector3(MathF.Sin(heading)*MathF.Cos(elevation),MathF.Sin(elevation),-MathF.Cos(heading)*MathF.Cos(elevation));
            if(Vector3.Distance(Vector3.Normalize(shot.Direction),expectedDirection)>.002f)
                throw new InvalidDataException("Rounded replay compass does not reconstruct its optical ray.");
            Console.WriteLine($"PASS compass replay {shot.Name}: {bearing.Text}");
            Console.WriteLine(FormattableString.Invariant($"PASS range replay {shot.Name} kind={read.Kind}; metres={(read.Hit?read.Metres:float.NaN):R}; exact live readout {sample.Text}; pulse={sample.Pulse}"));
        }
        var sky=SkyRangeShot(shots[0],stage.Ground!);
        var (skyRead,skySample)=ObserveRange(sky,1280,720,joined.DrawnHeight,distant,rover,null,ingenuity:ingenuity);
        if(skyRead.Hit||skySample.Pulse||ScopeRangeReadout.Build(skySample).Length==0)
            throw new InvalidDataException("Sky replay generated a range.");
        var skyBearing=ScopeBearingSample.Create(1280,720,sky.Direction);
        if(skyBearing.ElevationTenths is not >850||ScopeBearingReadout.Build(skyBearing).Length==0)
            throw new InvalidDataException("Sky replay compass elevation differs.");
        Console.WriteLine($"PASS compass replay sky: {skyBearing.Text}");
        Console.WriteLine($"PASS range replay sky: {skyRead.Kind}; no distance; rover independent witnesses={roverWitness}; default shots=11");
    }
    /// <summary>What each shot's centre shows in the meshes about to be drawn. Throws if one shows something else: without
    /// its rocks, a "rock" picture would be bare ground and still look like evidence.</summary>
    /// <param name="groundVertices">How many of the stage's first vertices are ground. The others are stones.</param>
    internal static Hit[] Verify(IReadOnlyList<Shot> shots, ReadOnlySpan<Vertex> stage, int groundVertices, ReadOnlySpan<Vertex> rover, ReadOnlySpan<Vertex> helicopter = default, ReadOnlySpan<Vertex> material = default)
    {
        var hits = new Hit[shots.Count];
        for (var i = 0; i < hits.Length; i++)
        {
            var hit = FirstHit(shots[i].Eye, shots[i].Direction, stage, groundVertices, rover, helicopter, material);
            if (hit is not { } found || found.Surface != shots[i].Expected)
                throw new InvalidDataException($"{shots[i].Name} should show {shots[i].Expected} but shows {hit?.Surface.ToString() ?? "nothing"}.");
            hits[i] = found;
        }

        return hits;
    }

    internal static Hit? FirstHit(Vector3 eye, Vector3 direction, ReadOnlySpan<Vertex> stage, int groundVertices, ReadOnlySpan<Vertex> rover, ReadOnlySpan<Vertex> helicopter = default, ReadOnlySpan<Vertex> material = default)
    {
        var (onStage, stageVertex) = Nearest(eye, direction, stage);
        var (onRover, roverVertex) = Nearest(eye, direction, rover);
        var (onHelicopter, heliVertex) = Nearest(eye, direction, helicopter);
        if (onHelicopter < MathF.Min(onStage, onRover))
        {
            var solar = material.Length == helicopter.Length &&
                material[heliVertex].Color.Z == 7 && material[heliVertex+1].Color.Z == 7 && material[heliVertex+2].Color.Z == 7;
            for (var i=0; i<3 && solar; i++)
                solar &= material[heliVertex+i].Position == helicopter[heliVertex+i].Position &&
                         material[heliVertex+i].Normal == helicopter[heliVertex+i].Normal;
            return new(solar ? Surface.SolarPanel : Surface.Ingenuity, onHelicopter, heliVertex);
        }
        if (float.IsPositiveInfinity(MathF.Min(onStage, onRover))) return null;
        return onRover < onStage ? new(Surface.Rover, onRover, roverVertex)
            : new(stageVertex < groundVertices ? Surface.Ground : Surface.Stone, onStage, stageVertex);
    }

    // Möller-Trumbore, both sides of each triangle.
    private static (float Distance, int Vertex) Nearest(Vector3 eye, Vector3 direction, ReadOnlySpan<Vertex> mesh)
    {
        var nearest = (Distance: float.PositiveInfinity, Vertex: -1);
        for (var i = 0; i + 2 < mesh.Length; i += 3)
        {
            if (mesh[i].Normal == Vector3.Zero) continue; // label text, in window pixels
            var a = mesh[i].Position;
            var (ab, ac) = (mesh[i + 1].Position - a, mesh[i + 2].Position - a);
            var p = Vector3.Cross(direction, ac);
            var determinant = Vector3.Dot(ab, p);
            if (determinant == 0) continue;
            var from = eye - a;
            var u = Vector3.Dot(from, p) / determinant;
            var q = Vector3.Cross(from, ab);
            var v = Vector3.Dot(direction, q) / determinant;
            var distance = Vector3.Dot(ac, q) / determinant;
            if (u >= 0 && v >= 0 && u + v <= 1 && distance > .1f && distance < nearest.Distance) nearest = (distance, i);
        }

        return nearest;
    }
}

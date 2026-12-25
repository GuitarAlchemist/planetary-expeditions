using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>Single-run opt-in visual witness planner; fixed camera, fixed ticks, native Jezero only.</summary>
internal static class FictionalRobotCapture
{
    internal sealed record Shot(string Name,long Tick,Stage View,FictionalRobots.Frame Pose,LightingSettings? LightOverride=null);
    internal static string? Conflict(bool hidden,bool captureDirectory,bool nativeTile,bool competing,bool robots,bool realFont)
    {
        if(!hidden||!captureDirectory)return "requires --hidden and --capture-dir NEW_DIR";
        if(!nativeTile||competing)return "requires single native Jezero landing tile; no other mission, diagnostic or comparison camera";
        if(!robots||!realFont)return "requires original rover assets and genuine text";
        return null;
    }
    internal static IReadOnlyList<Shot> Plan(Stage stage,Vector3 rover,Vector3 helicopter,FictionalRobots.Breed breed=FictionalRobots.Breed.Malinois,FictionalRobots.Gait gait=FictionalRobots.Gait.Patrol,FictionalRobots.SnakeGait snakeGait=FictionalRobots.SnakeGait.Patrol)
    {
        var ground=stage.Ground??throw new InvalidDataException("Fictional exhibit needs native ground.");
        var anchor=new Vector2(rover.X,rover.Z);
        var robots=new FictionalRobots(anchor,breed,gait,snakeGait);
        var first=robots.Sample(ground,rover,helicopter);
        for(int i=0;i<60;i++)robots.Advance(1f/60);
        var second=robots.Sample(ground,rover,helicopter);
        var standing=robots.Sample(ground,rover,helicopter,neutralDog:true);
        if(first.Dog is null||first.Snake is null||second.Dog is null||second.Snake is null||standing.Dog is null||standing.Snake is null)
            throw new InvalidDataException("Fictional robot pose withheld: unknown support or actor overlap.");
        // Two fixed overview frames with identical world camera, closeups and a crawler broadside at tick 60.
        // No invented reference-camera pose: explicitly an illustrative exhibit camera.
        var all=first.Vertices.Concat(second.Vertices).Select(v=>v.Position).ToArray();
        var mid=Center(all);
        var overview=Camera(stage,mid,Math.Max(12f,(all.Max(v=>v.X)-all.Min(v=>v.X))*.90f),4.5f);
        var dogCenter=second.Dog.Body+Vector3.UnitY*.10f;
        var dogExtra=(breed==FictionalRobots.Breed.GermanShepherd?.65f:0f)+(gait==FictionalRobots.Gait.Gallop?.30f:0f);
        var dogSide=Vector3.Cross(Vector3.UnitY,standing.Dog.Front);
        var serpentCenter=Center(second.Snake.Nodes);
        var snakeExtra=snakeGait==FictionalRobots.SnakeGait.Fast?1.5f:0f;
        var chain=second.Snake.Nodes[^1]-second.Snake.Nodes[0];
        var broadside=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,chain));
        var standingDirection=Vector3.Normalize(dogSide+standing.Dog.Front);
        var standingView=Camera(stage,dogCenter,3.4f+dogExtra,1.4f,standingDirection);
        var showcaseAzimuth=(Math.Atan2(standingDirection.X,-standingDirection.Z)*180/Math.PI+35+360)%360;
        return [
            new("fictional-overview-0000.png",0,overview,first),
            new("fictional-overview-0060.png",robots.Tick,overview,second),
            new("fictional-quadruped-0060.png",robots.Tick,Camera(stage,dogCenter,3.3f+dogExtra,1.55f),second),
            new("fictional-serpent-0060.png",robots.Tick,Camera(stage,serpentCenter,4.1f+snakeExtra,2.1f),second),
            new("fictional-serpent-side-0060.png",robots.Tick,Camera(stage,serpentCenter,3.6f+snakeExtra,1.15f,broadside),second),
            new("fictional-quadruped-profile-0060.png",robots.Tick,Camera(stage,dogCenter,3.5f+dogExtra,1.15f,dogSide),standing),
            new("fictional-quadruped-standing-0060.png",robots.Tick,standingView,standing),
            new("fictional-quadruped-clear-design-0060.png",robots.Tick,standingView,standing,new LightingSettings(showcaseAzimuth,35))
        ];
        static Vector3 Center(Vector3[] points)=>new((points.Min(v=>v.X)+points.Max(v=>v.X))/2,
            (points.Min(v=>v.Y)+points.Max(v=>v.Y))/2,(points.Min(v=>v.Z)+points.Max(v=>v.Z))/2);
    }
    internal static Stage Camera(Stage stage,Vector3 target,float setback,float height,Vector3? direction=null)
    {
        // South looking north, modest elevation. Ground is sampled at the actual camera.
        var eye=target+(direction??Vector3.UnitZ)*setback;
        var floor=stage.Ground!(eye.X,-eye.Z);
        if(floor is not {} value||!float.IsFinite(value))
            throw new InvalidDataException("Fictional exhibit camera lacks terrain support.");
        eye.Y=value+height;
        return stage with {Eye=eye,Target=target,FieldOfView=float.DegreesToRadians(46)};
    }
    /// <summary>Use actual directional shadows with a tighter capture-only
    /// map for dog closeups. Plan covers the caster and a conservative
    /// reference-plane footprint; no extra darkness/ambient occlusion.</summary>
    internal static (Vector3 Center,float Radius) ShadowPlan(Shot shot,LightingSettings sun)
    {
        var view=shot.View;
        var wide=(view.ShadowCenter,view.ShadowRadius);
        if(!shot.Name.StartsWith("fictional-quadruped-",StringComparison.Ordinal)||shot.Pose.Dog is not {} dog)return wide;
        var light=Geometry.SunDirection(sun);
        if(light.Y<.04f||view.Ground is not {} ground)return wide;
        var groundY=ground(dog.Body.X,-dog.Body.Z);
        if(groundY is not {} g||!float.IsFinite(g))return wide;
        // First sample the projected footprint corridor; use the lowest
        // observed ground plane with a margin to conservatively bound rays.
        var vertices=shot.Pose.Vertices.Take(shot.Pose.DogVertices).Select(v=>v.Position).ToArray();
        float lowest=g;
        var height=vertices.Max(v=>v.Y)-g;
        var length=(height+.25f)/light.Y;
        for(int i=0;i<=20;i++)
        {
            var p=dog.Body-light*(length*i/20);
            var h=ground(p.X,-p.Z);
            if(h is not {} floor||!float.IsFinite(floor))return wide;
            lowest=Math.Min(lowest,floor);
        }
        lowest-=.25f;
        var receivers=vertices.Select(v=>v-light*(Math.Max(0,v.Y-lowest)/light.Y));
        var points=vertices.Concat(receivers).ToArray();
        var center=new Vector3((points.Min(v=>v.X)+points.Max(v=>v.X))/2,
            (points.Min(v=>v.Y)+points.Max(v=>v.Y))/2,(points.Min(v=>v.Z)+points.Max(v=>v.Z))/2);
        var radius=points.Max(v=>Vector3.Distance(v,center))+1.5f;
        return radius<wide.ShadowRadius?(center,radius):wide;
    }

    internal static bool Fits(Stage view,Vector3 position,float aspect=1280f/720f,float margin=.08f)
        =>Fits(Matrix(view,aspect),position,margin);

    internal static Matrix4x4 Matrix(Stage view,float aspect=1280f/720f)
    {
        var direction=Vector3.Normalize(view.Target-view.Eye);
        var projection=Matrix4x4.CreatePerspectiveFieldOfView(view.FieldOfView,aspect,.1f,view.ViewDistance);
        projection.M22=-projection.M22;
        return Matrix4x4.CreateLookTo(view.Eye,direction,Vector3.UnitY)*projection;
    }
    internal static bool Fits(Matrix4x4 matrix,Vector3 position,float margin=.08f)
    {
        var clip=Vector4.Transform(new Vector4(position,1),matrix);
        return float.IsFinite(clip.W)&&clip.W>0&&Math.Abs(clip.X/clip.W)<=1-margin&&Math.Abs(clip.Y/clip.W)<=1-margin&&clip.Z/clip.W>=0&&clip.Z/clip.W<=1;
    }
}
/// <summary>Bounded fixed-step locomotion sequence. No retained image/pose
/// array, frame interpolation, real-time clock, or external encoder.</summary>
internal static class FictionalRobotVideo
{
    internal const string Variable="PLANETARY_FICTIONAL_ROBOTS_VIDEO";
    internal const string SubjectVariable="PLANETARY_FICTIONAL_VIDEO_SUBJECT";
    internal const int Fps=15, Seconds=8, Frames=Fps*Seconds, TicksPerFrame=FictionalRobots.Hertz/Fps;
    internal const int Width=1280, Height=720;
    internal const long MaxBytes=2L<<30, MaxFrameBytes=16L<<20;
    internal static readonly LightingSettings Sun=new(235,35);
    internal enum Subject { Dog, Serpent }
    internal static Subject[] Subjects(string? value)=>value switch
    {
        null or "" or "both"=>[Subject.Dog,Subject.Serpent],
        "dog"=>[Subject.Dog],
        "serpent"=>[Subject.Serpent],
        _=>throw new InvalidDataException("Fictional video subject must be dog, serpent or both.")
    };
    internal sealed record Shot(Subject Actor,int Index,long Tick,Stage View,FictionalRobots.Frame Pose,float GroundPlane)
    {
        internal string Name=>FormattableString.Invariant($"frame-{Index:D4}.png");
        internal int Offset=>Actor==Subject.Dog?0:Pose.DogVertices;
        internal int Count=>Actor==Subject.Dog?Pose.DogVertices:Pose.Vertices.Length-Offset;
    }

    internal static string Folder(Subject actor)=>actor==Subject.Dog?"dog":"serpent";

    internal static string? Conflict(bool still,bool shadows,bool competingVideo)
    {
        if(still)return "still and video capture flags are mutually exclusive";
        if(!shadows)return "locomotion video requires real directional shadows";
        if(competingVideo)return "another video or cinematic mission is active";
        return null;
    }

    internal static IEnumerable<Shot> Sequence(Stage stage,Vector3 rover,Vector3 helicopter,Subject actor,FictionalRobots.Breed breed=FictionalRobots.Breed.Malinois,FictionalRobots.Gait gait=FictionalRobots.Gait.Patrol,FictionalRobots.SnakeGait snakeGait=FictionalRobots.SnakeGait.Patrol)
    {
        var ground=stage.Ground??throw new InvalidDataException("Locomotion video requires native ground.");
        var robots=new FictionalRobots(new(rover.X,rover.Z),breed,gait,snakeGait);
        for(int frame=0;frame<Frames;frame++)
        {
            if(frame>0)for(int i=0;i<TicksPerFrame;i++)robots.Advance(1f/FictionalRobots.Hertz);
            if(robots.Tick!=frame*TicksPerFrame)throw new InvalidDataException("Invalid video simulation tick.");
            var pose=robots.Sample(ground,rover,helicopter);
            if(pose.Dog is not {} dog||pose.Snake is not {} snake)
                throw new InvalidDataException($"Locomotion pose withheld at tick {robots.Tick}.");
            Vector3 center,direction;
            float setback,height;
            if(actor==Subject.Dog)
            {
                center=dog.Body+Vector3.UnitY*.06f;
                var side=Vector3.Cross(Vector3.UnitY,dog.Front);
                direction=Vector3.Normalize(side+dog.Front*.38f);
                setback=(breed==FictionalRobots.Breed.GermanShepherd?4.3f:3.6f)+(gait==FictionalRobots.Gait.Gallop?.30f:0);height=1.30f;
            }
            else
            {
                center=new((snake.Nodes.Min(v=>v.X)+snake.Nodes.Max(v=>v.X))/2,
                    (snake.Nodes.Min(v=>v.Y)+snake.Nodes.Max(v=>v.Y))/2,
                    (snake.Nodes.Min(v=>v.Z)+snake.Nodes.Max(v=>v.Z))/2);
                var delta=snake.Nodes[0]-snake.Nodes[^1];delta.Y=0;
                var heading=Vector3.Normalize(delta);
                direction=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,heading)+heading*.28f);
                center+=Vector3.UnitY*.06f;
                setback=snakeGait==FictionalRobots.SnakeGait.Fast?5.25f:3.65f;height=snakeGait==FictionalRobots.SnakeGait.Fast?1.40f:1.15f;
            }
            var floor=ground(center.X,-center.Z);
            if(floor is not {} f||!float.IsFinite(f))throw new InvalidDataException("No support under tracked video subject.");
            var view=FictionalRobotCapture.Camera(stage,center,setback,height,direction);
            var shot=new Shot(actor,frame,robots.Tick,view,pose,f-.25f);
            // Validate actual mesh on every frame, not merely bounding joints.
            var matrix=FictionalRobotCapture.Matrix(view);
            for(int i=shot.Offset;i<shot.Offset+shot.Count;i++)
                if(!FictionalRobotCapture.Fits(matrix,pose.Vertices[i].Position))
                    throw new InvalidDataException($"Locomotion subject clipped: {actor} frame {frame}.");
            yield return shot;
        }
    }

    /// <summary>One fixed world-space shadow envelope per clip. Preflight
    /// streams the exact poses a second time to avoid camera-linked map pumping.</summary>
    internal static (Vector3 Center,float Radius) ShadowEnvelope(Stage stage,Vector3 rover,Vector3 helicopter,Subject actor,FictionalRobots.Breed breed=FictionalRobots.Breed.Malinois,FictionalRobots.Gait gait=FictionalRobots.Gait.Patrol,FictionalRobots.SnakeGait snakeGait=FictionalRobots.SnakeGait.Patrol)
    {
        var light=Geometry.SunDirection(Sun);
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        void Include(Vector3 p){min=Vector3.Min(min,p);max=Vector3.Max(max,p);}
        foreach(var shot in Sequence(stage,rover,helicopter,actor,breed,gait,snakeGait))
        for(int i=shot.Offset;i<shot.Offset+shot.Count;i++)
        {
            var p=shot.Pose.Vertices[i].Position;
            Include(p);Include(Receiver(shot,p,light));
        }
        var center=(min+max)*.5f;
        var radius=Vector3.Distance(center,max)+1.5f;
        if(!float.IsFinite(radius)||radius<=0||radius>stage.ShadowRadius)
            throw new InvalidDataException("Cannot bound the locomotion shadow map.");
        return(center,radius);
    }

    internal static Vector3 Receiver(Shot shot,Vector3 position,Vector3 light)=>
        position-light*(Math.Max(0,position.Y-shot.GroundPlane)/light.Y);
}
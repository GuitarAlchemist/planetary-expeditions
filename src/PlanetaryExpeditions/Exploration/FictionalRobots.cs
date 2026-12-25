using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Deliberately fictional terrain inspection robots using original Blender assets. The dog has deterministic
/// diagonal stance/swing feet and two-link inverse-kinematic legs; the snake has an articulated
/// constant-length chain. This is animation over sampled terrain, not a dynamics or collision solver.
/// </summary>
internal sealed class FictionalRobots(Vector2 anchor,FictionalRobots.Breed breed=FictionalRobots.Breed.Malinois,FictionalRobots.Gait gait=FictionalRobots.Gait.Patrol,FictionalRobots.SnakeGait snakeGait=FictionalRobots.SnakeGait.Patrol,FictionalRobots.SnakeStyle? snakeStyle=null)
{
    public const string Variable = "PLANETARY_FICTIONAL_ROBOTS";
    public const string CaptureVariable = "PLANETARY_FICTIONAL_ROBOTS_CAPTURE";
    public const string Notice = "FICTIONAL ROBOTS: QUADRUPED / SERPENT";
    internal const string BreedVariable="PLANETARY_FICTIONAL_DOG_BREED";
    internal enum Breed { Malinois, GermanShepherd }
    internal const string GaitVariable="PLANETARY_FICTIONAL_DOG_GAIT";
    internal enum Gait { Patrol, Run, NaturalWalk, Gallop }
    internal const string SnakeGaitVariable="PLANETARY_FICTIONAL_SNAKE_GAIT";
    internal enum SnakeGait { Patrol, Fast }
    internal static SnakeGait ReadSnakeGait(string? value)=>value switch
    {
        null or "" or "patrol"=>SnakeGait.Patrol,
        "fast"=>SnakeGait.Fast,
        _=>throw new InvalidDataException("Snake gait must be patrol or fast.")
    };
    internal static string SnakeGaitName(SnakeGait value)=>value==SnakeGait.Fast?"fast":"patrol";
    internal sealed record SnakeParameters(float Speed,float Radius,float AngularWaveFrequency,int Links,Vector2 CenterOffset);
    internal static SnakeParameters SnakeDimensions(SnakeGait value)=>value==SnakeGait.Fast
        ?new(.90f,3.0f,5.8f,18,new(10.5f,-7f))
        :new(.37f,1.65f,2.8f,SnakeLinks,new(5.5f,-4f));
    internal const string SnakeStyleVariable="PLANETARY_FICTIONAL_SNAKE_STYLE";
    internal enum SnakeStyle { Classic, Sleek }
    internal static SnakeStyle ReadSnakeStyle(string? value)=>value switch
    {
        null or "" or "classic"=>SnakeStyle.Classic,
        "sleek"=>SnakeStyle.Sleek,
        _=>throw new InvalidDataException("Snake style must be classic or sleek.")
    };
    internal static string SnakeStyleName(SnakeStyle value)=>value==SnakeStyle.Sleek?"sleek":"classic";
    private readonly SnakeStyle sculpture=snakeStyle??ReadSnakeStyle(Environment.GetEnvironmentVariable(SnakeStyleVariable));
    private readonly SnakeParameters crawler=SnakeDimensions(snakeGait);
    internal static Gait ReadGait(string? value)=>value switch
    {
        null or "" or "patrol"=>Gait.Patrol,
        "run"=>Gait.Run,
        "natural-walk"=>Gait.NaturalWalk,
        "gallop"=>Gait.Gallop,
        _=>throw new InvalidDataException("Dog gait must be patrol, run, natural-walk or gallop.")
    };
    internal static string GaitName(Gait value)=>value switch {Gait.Run=>"run",Gait.NaturalWalk=>"natural-walk",Gait.Gallop=>"gallop",_=>"patrol"};
    internal sealed record GaitParameters(float Speed,float Radius,float CycleSeconds,float StancePart,float Lift,Vector2 CenterOffset);
    internal static GaitParameters GaitDimensions(Gait value)=>value switch
    {
        Gait.Run=>new(1.8f,3.4f,.54f,.44f,.19f,new(-8.5f,-5.6f)),
        Gait.NaturalWalk=>new(.68f,1.8f,1.20f,.72f,.115f,new(-6.2f,-4.3f)),
        Gait.Gallop=>new(2.8f,5.0f,.48f,.31f,.23f,new(-11f,-8f)),
        _=>new(.62f,1.30f,.84f,.61f,DogLift,new(-5.5f,-4f))
    };
    private readonly GaitParameters locomotion=GaitDimensions(gait);
    internal const float MarsGravityMps2=3.71f;
    internal static Breed ReadBreed(string? value)=>value switch
    {
        null or "" or "malinois"=>Breed.Malinois,
        "german-shepherd"=>Breed.GermanShepherd,
        _=>throw new InvalidDataException("Dog breed must be malinois or german-shepherd.")
    };
    internal static string BreedName(Breed value)=>value==Breed.GermanShepherd?"german-shepherd":"malinois";
    internal static string BreedNotice(Breed value)=>value==Breed.GermanShepherd?"FICTIONAL ROBOTS: GERMAN SHEPHERD / SERPENT":Notice;
    internal sealed record Proportions(float Height,float Upper,float Lower,float ForeOffset,float HipSide,float FootSide,float CroupSlope);
    internal static Proportions Dimensions(Breed value)=>value==Breed.GermanShepherd
        ?new(.97f,.54f,.56f,.5375f,.254f,.38f,.030f)
        :new(DogBodyHeight,Thigh,Shin,.43f,.20f,.32f,0);
    private readonly Proportions proportions=Dimensions(breed);
    internal const int Hertz = 60;
    internal const int VertexCapacity = 45056;
    internal const float DogLift = .14f, DogBodyHeight=.95f, Thigh = .50f, Shin = .52f;
    // Longitudinal source dimensions of the Blender-authored rigid link meshes.
    private const float AuthoredThigh=.45f, AuthoredShin=.47f;
    internal const float SnakeLinkLength = .25f;
    internal const int SnakeLinks = 12;
    internal readonly record struct Leg(Vector3 Hip,Vector3 Knee,Vector3 Foot,bool Stance);
    internal sealed record Dog(Vector3 Body,Vector3 Front,Leg[] Legs,float Pitch=0,float TailYaw=0,float TailPitch=0,float Stretch=1);
    internal sealed record Snake(Vector3[] Nodes);
    internal sealed record Frame(Dog? Dog,Snake? Snake,Vertex[] Vertices,Vector3[] SurfaceCoordinates,Breed DogBreed,int DogVertices,Gait DogGait,SnakeGait CrawlerGait);
    public static bool Enabled(string? value)=>value=="1";
    public long Tick {get;private set;}
    private double remainder;


    public void Advance(float dt)
    {
        if(!float.IsFinite(dt)||dt<=0)return;
        remainder+=Math.Min(dt,.1f)*Hertz;
        var ticks=(int)Math.Floor(remainder+1e-8);
        Tick+=ticks;remainder-=ticks;
    }

    internal Frame Sample(Func<float,float,float?> ground,Vector3? rover=null,Vector3? helicopter=null,bool neutralDog=false)
    {
        var dog=SampleDog(ground,Tick,neutralDog);
        var snake=SampleSnake(ground,Tick);
        // Broad virtual separation only: never draw a speculative overlapping robot.
        // Unknown or invalid ground causes that individual robot to disappear, not teleport
        // onto invented terrain. Moving NASA actors are not controlled here.
        if(dog is {} d&&(!Clear(d.Body,breed==Breed.GermanShepherd?1.3f:1.15f,rover,helicopter)||d.Legs.Any(l=>!Clear(l.Foot,.2f,rover,helicopter))))dog=null;
        if(snake is {} s&&s.Nodes.Any(p=>!Clear(p,.3f,rover,helicopter)))snake=null;
        var mesh=new List<Vertex>(VertexCapacity);
        var surface=new List<Vector3>(VertexCapacity);
        if(dog is {} dogPose)BuildDog(mesh,surface,dogPose);
        var dogVertices=mesh.Count;
        if(snake is {} snakePose)BuildSnake(mesh,surface,snakePose);
        if(mesh.Count>VertexCapacity)throw new InvalidOperationException("Fictional robot vertex budget exceeded.");
        return new(dog,snake,[..mesh],[..surface],breed,dogVertices,gait,snakeGait);
    }

    private static bool Clear(Vector3 p,float radius,Vector3? rover,Vector3? helicopter)
    {
        bool Away(Vector3? other,float extent)=>other is not {} o||
            float.IsFinite(o.X)&&float.IsFinite(o.Z)&&Vector2.Distance(new(p.X,p.Z),new(o.X,o.Z))>=radius+extent;
        return Away(rover,2.5f)&&Away(helicopter,.8f);
    }

    private (Vector2 Body,Vector2 Front) DogTrack(double seconds)
    {
        var radius=locomotion.Radius;var speed=locomotion.Speed;
        float a=(float)(seconds*speed/radius);
        return (anchor+locomotion.CenterOffset+radius*new Vector2(MathF.Cos(a),MathF.Sin(a)),
            new(-MathF.Sin(a),MathF.Cos(a)));
    }
    private static Vector2 Right(Vector2 front)=>new(-front.Y,front.X);

    internal Dog? SampleDog(Func<float,float,float?> ground,long tick,bool neutral=false)
    {
        var t=tick/(double)Hertz;
        var (body,front)=DogTrack(t);
        if(!Height(ground,body,out float root))return null;
        var cycleSeconds=locomotion.CycleSeconds;var stancePart=locomotion.StancePart;
        var legs=new Leg[4];
        // Raised stance with modestly longer links and preserved world-space foot contacts.
        var bodyY=root+proportions.Height;
        float bodyPitch=0,tailYaw=0,tailPitch=0,stretch=1;
        if(gait==Gait.Run&&!neutral)
        {
            bodyY+=.018f;
            // Fast diagonal trot with short aerial intervals. Stance crouch is
            // illustrative kinematics; aerial arc explicitly uses Mars gravity,
            // equal endpoint height and no physical force/torque claim.
            double halfPhase=2*t/cycleSeconds-Math.Floor(2*t/cycleSeconds);
            double groundFraction=2*stancePart;
            if(halfPhase<groundFraction)
                bodyY-=.015f*MathF.Sin((float)(Math.PI*halfPhase/groundFraction));
            else
            {
                var flightTime=(float)((1-groundFraction)*cycleSeconds/2);
                var elapsed=(float)((halfPhase-groundFraction)*cycleSeconds/2);
                bodyY+=.5f*MarsGravityMps2*elapsed*(flightTime-elapsed);
            }
        }
        if(gait==Gait.NaturalWalk&&!neutral)
        {
            // Kinematic weight-transfer cue only; neck is head-stabilized and
            // the low segmented antenna/tail counter-swings about its mount.
            var phase=(float)(t/cycleSeconds)*MathF.Tau;
            bodyY+=.010f+.008f*MathF.Cos(phase*2);
            bodyPitch=.020f*MathF.Sin(phase*2);
            tailYaw=.075f*MathF.Sin(phase+MathF.PI*.5f);
        }
        if(gait==Gait.Gallop&&!neutral)
        {
            // Gallop-like bound: hind pair touch at 0/.10 cycle, fore pair
            // at .52/.62. Distinct compression and extension intervals.
            float phase=(float)(t/cycleSeconds-Math.Floor(t/cycleSeconds));
            const float hindEnd=.41f,foreStart=.52f,foreEnd=.93f;
            bodyY-=.020f;
            if(phase<hindEnd)
                bodyY-=.035f*MathF.Sin(MathF.PI*phase/hindEnd);
            else if(phase>=foreStart&&phase<foreEnd)
                bodyY-=.035f*MathF.Sin(MathF.PI*(phase-foreStart)/(foreEnd-foreStart));
            else
            {
                float start=phase<foreStart?hindEnd:foreEnd,stop=phase<foreStart?foreStart:1;
                float elapsed=(phase-start)*cycleSeconds,duration=(stop-start)*cycleSeconds;
                bodyY+=.5f*MarsGravityMps2*elapsed*(duration-elapsed);
            }
            var theta=phase*MathF.Tau;
            bodyPitch=.105f*MathF.Sin(theta-MathF.PI*.20f);
            // Bounded spine-extension surrogate; authored armor is still a
            // single mesh (not a mechanically simulated articulated spine).
            stretch=1.075f+.055f*MathF.Cos(theta-MathF.PI*.83f);
            tailYaw=.09f*MathF.Sin(theta);
            tailPitch=-bodyPitch*.65f;
        }
        var torso=new Vector3(body.X,bodyY,body.Y);
        int index=0;
        foreach(int side in new[]{-1,1})
        foreach(int fore in new[]{-1,1})
        {
            // Natural four-beat walk: LH, LF, RH, RF touchdowns in sequence.
            double phaseOffset=gait switch
            {
                Gait.NaturalWalk=>(4-index)%4*.25,
                Gait.Gallop=>index switch {0=>0,1=>.48,2=>.90,_=>.38},
                _=>side==fore?0:.5
            };
            var cycle=t/cycleSeconds+phaseOffset;
            var phase=cycle-Math.Floor(cycle);
            var cycleStart=(Math.Floor(cycle)-phaseOffset)*cycleSeconds;
            Vector2 SoleAt(double at)
            {
                var (p,f)=DogTrack(at);
                return p+f*(fore*(proportions.ForeOffset+(!neutral?(gait==Gait.Run?.045f:gait==Gait.NaturalWalk?.028f:gait==Gait.Gallop?.100f:0):0)))+Right(f)*(side*proportions.FootSide);
            }
            // A stance foot lies at the same world position throughout its stance.
            var planted=SoleAt(cycleStart+stancePart*cycleSeconds*.5);
            bool stance=neutral||phase<stancePart;
            float lift=0;
            Vector2 sole=neutral?SoleAt(t):planted;
            if(!stance)
            {
                var swing=(float)((phase-stancePart)/(1-stancePart));
                var smooth=gait is Gait.NaturalWalk or Gait.Gallop?swing*swing*swing*(10+swing*(-15+6*swing)):swing*swing*(3-2*swing);
                sole=Vector2.Lerp(planted,SoleAt(cycleStart+cycleSeconds+stancePart*cycleSeconds*.5),smooth);
                var sine=MathF.Sin(MathF.PI*swing);
                lift=locomotion.Lift*(gait is Gait.NaturalWalk or Gait.Gallop?sine*sine:sine);
            }
            if(!Height(ground,sole,out float land))return null;
            float hipFore=fore*proportions.ForeOffset;
            if(gait==Gait.Gallop)hipFore*=stretch;
            var hp=body+front*(gait==Gait.Gallop?hipFore*MathF.Cos(bodyPitch):hipFore)+Right(front)*(side*proportions.HipSide);
            var hip=new Vector3(hp.X,bodyY-.035f+fore*proportions.CroupSlope+(gait is Gait.NaturalWalk or Gait.Gallop?hipFore*MathF.Sin(bodyPitch):0),hp.Y);
            var foot=new Vector3(sole.X,land+.045f+lift,sole.Y);
            var bend=new Vector3(-front.X*fore,0,-front.Y*fore);
            if(gait==Gait.Gallop&&!neutral){var r=Right(front);bend+=new Vector3(r.X*side,0,r.Y*side)*(fore>0?.40f:-.10f);}
            if(!SolveKnee(hip,foot,bend,out var knee))return null;
            if(!Height(ground,new(knee.X,knee.Z),out var kneeGround)||knee.Y<kneeGround+.045f)return null;
            legs[index++]=new(hip,knee,foot,stance);
        }
        if(legs.Any(l=>Math.Abs(l.Foot.Y-root)>(gait==Gait.Gallop?.38f:.32f)))return null; // steep/unsupported terrain is not a certified step
        return new(torso,new Vector3(front.X,0,front.Y),legs,bodyPitch,tailYaw,tailPitch,stretch);
    }

    private bool SolveKnee(Vector3 hip,Vector3 foot,Vector3 bend,out Vector3 knee)
    {
        float thigh=proportions.Upper,shin=proportions.Lower;
        var delta=foot-hip;float length=delta.Length();
        knee=default;
        if(!float.IsFinite(length)||length<=Math.Abs(thigh-shin)+.01f||length>=thigh+shin-.01f)return false;
        var axis=delta/length;
        var side=bend-axis*Vector3.Dot(axis,bend);
        if(side.LengthSquared()<1e-6f)return false;
        side=Vector3.Normalize(side);
        var along=(thigh*thigh-shin*shin+length*length)/(2*length);
        var heightSquared=thigh*thigh-along*along;
        if(heightSquared<=0)return false;
        knee=hip+axis*along+side*MathF.Sqrt(heightSquared);
        return true;
    }

    internal Snake? SampleSnake(Func<float,float,float?> ground,long tick)
    {
        double t=tick/(double)Hertz;
        // Separate small circular inspection loop; body trails the direction of travel.
        var radius=crawler.Radius;var speed=crawler.Speed;
        float a=(float)(t*speed/radius);
        var horizontal=anchor+crawler.CenterOffset+radius*new Vector2(MathF.Cos(a),MathF.Sin(a));
        var front=new Vector2(-MathF.Sin(a),MathF.Cos(a));
        var nodes=new Vector3[crawler.Links+1];
        var heading=MathF.Atan2(-front.Y,-front.X);
        if(!Height(ground,horizontal,out float head))return null;
        nodes[0]=new(horizontal.X,head+.16f,horizontal.Y);
        for(int i=1;i<nodes.Length;i++)
        {
            var wave=.48f*MathF.Sin(i*.72f-(float)t*crawler.AngularWaveFrequency);
            var direction=new Vector2(MathF.Cos(heading+wave),MathF.Sin(heading+wave));
            horizontal+=direction*SnakeLinkLength;
            if(!Height(ground,horizontal,out float floor))return null;
            nodes[i]=new(horizontal.X,floor+.16f,horizontal.Y);
            // Test midpoint in addition to endpoints so a ridge cannot silently cut into the link.
            var middle=Vector3.Lerp(nodes[i-1],nodes[i],.5f);
            if(!Height(ground,new(middle.X,middle.Z),out float support)||
                Math.Abs(middle.Y-support-.16f)>.025f||Math.Abs(nodes[i].Y-nodes[i-1].Y)>.13f)return null;
        }
        return new(nodes);
    }

    private static bool Height(Func<float,float,float?> ground,Vector2 p,out float value)
    {
        value=ground(p.X,-p.Y)??float.NaN;
        return float.IsFinite(value);
    }

    // Blender-authored part meshes in local metres. Only the validated pose is animated.
    private static readonly Lazy<Dictionary<string,Vertex[]>> Parts=new(()=>LoadParts("FictionalRobotParts",12));
    private static readonly Lazy<Dictionary<string,Vertex[]>> SleekSnakeParts=new(()=>LoadParts("SleekSnakeParts",3));
    private static readonly Lazy<Dictionary<string,Vertex[]>> ShepherdParts=new(()=>LoadParts("GermanShepherdParts",10));
    private static Dictionary<string,Vertex[]> LoadParts(string resource,int expectedCount)
    {
        using var stream=typeof(FictionalRobots).Assembly.GetManifestResourceStream(resource)
            ??throw new InvalidOperationException("Missing original Blender robot parts.");
        using var reader=new BinaryReader(stream);
        if(reader.ReadUInt32()!=0x31425246||reader.ReadInt32()!=expectedCount)
            throw new InvalidDataException("Invalid fictional robot mesh format.");
        var result=new Dictionary<string,Vertex[]>(StringComparer.Ordinal);
        for(int part=0;part<expectedCount;part++)
        {
            int length=reader.ReadInt32();
            if(length is <1 or >32)throw new InvalidDataException("Invalid mesh part name.");
            string name=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(length));
            int count=reader.ReadInt32();
            if(count<=0||count>VertexCapacity||count%3!=0)throw new InvalidDataException("Invalid mesh part size.");
            var vertices=new Vertex[count];
            Vector3 ReadVector()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            for(int i=0;i<count;i++)vertices[i]=new(ReadVector(),ReadVector(),ReadVector());
            for(int i=0;i<count;i+=3)
                if(!FictionalRobotMaterials.IsKnown(vertices[i].Color)||vertices[i].Color!=vertices[i+1].Color||vertices[i].Color!=vertices[i+2].Color)
                    throw new InvalidDataException("Robot triangle must use one exact authored Blender material.");
            result.Add(name,vertices);
        }
        if(stream.Position!=stream.Length)throw new InvalidDataException("Unexpected robot mesh data.");
        return result;
    }

    internal static IReadOnlyDictionary<string,int> BlenderPartSizes=>Parts.Value.ToDictionary(p=>p.Key,p=>p.Value.Length);

    internal static IReadOnlyDictionary<string,int> SleekSnakePartSizes=>SleekSnakeParts.Value.ToDictionary(p=>p.Key,p=>p.Value.Length);
    internal static IReadOnlyDictionary<string,int> ShepherdPartSizes=>ShepherdParts.Value.ToDictionary(p=>p.Key,p=>p.Value.Length);
    internal static int DogVertexCount=>Parts.Value["dog_body"].Length+Parts.Value["dog_neck"].Length+Parts.Value["dog_head"].Length+Parts.Value["dog_tail"].Length+2*(Parts.Value["dog_shin"].Length+Parts.Value["dog_rear_shin"].Length)+2*(Parts.Value["dog_thigh"].Length+Parts.Value["dog_rear_thigh"].Length)+4*(2*Parts.Value["dog_joint"].Length+Parts.Value["dog_foot"].Length);

    private void Part(List<Vertex> mesh,List<Vector3> surface,string name,Vector3 center,Vector3 right,Vector3 up,Vector3 front,
        Vector3 scale)
    {
        Vector3 Rotate(Vector3 v)=>right*v.X+up*v.Y+front*v.Z;
        var source=name.StartsWith("snake_sleek_",StringComparison.Ordinal)?SleekSnakeParts.Value:breed==Breed.GermanShepherd&&name.StartsWith("dog_",StringComparison.Ordinal)?ShepherdParts.Value:Parts.Value;
        foreach(var v in source[name])
        {
            mesh.Add(new(center+Rotate(v.Position*scale),Vector3.Normalize(Rotate(v.Normal/scale)),v.Color));
            surface.Add(v.Position);
        }
    }

    private void AxialPart(List<Vertex> mesh,List<Vector3> surface,string name,Vector3 start,Vector3 forward,Vector3 scale,Vector3? lateral=null)
    {
        var front=Vector3.Normalize(forward);
        var reference=Math.Abs(Vector3.Dot(front,Vector3.UnitY))>.98f?Vector3.UnitX:Vector3.UnitY;
        var right=lateral is {} side?Vector3.Normalize(side-front*Vector3.Dot(side,front)):Vector3.Normalize(Vector3.Cross(reference,front));
        var up=Vector3.Cross(front,right);
        Part(mesh,surface,name,start,right,up,front,scale);
    }

    private void BuildDog(List<Vertex> mesh,List<Vector3> surface,Dog dog)
    {
        var c=dog.Body;var f=dog.Front;var right=Vector3.Cross(Vector3.UnitY,f);
        var bodyFront=dog.Pitch==0?f:f*MathF.Cos(dog.Pitch)+Vector3.UnitY*MathF.Sin(dog.Pitch);
        var bodyUp=dog.Pitch==0?Vector3.UnitY:Vector3.Cross(bodyFront,right);
        Part(mesh,surface,"dog_body",c,right,bodyUp,bodyFront,new(1,1,dog.Stretch));
        var neckDirection=breed==Breed.GermanShepherd?Vector3.Normalize(bodyFront*.80f+bodyUp*.62f):Vector3.Normalize(bodyFront+bodyUp);
        var neckBase=c+bodyFront*((breed==Breed.GermanShepherd?.4625f:.37f)*dog.Stretch)+bodyUp*(breed==Breed.GermanShepherd?.142f:.13f);
        AxialPart(mesh,surface,"dog_neck",neckBase,neckDirection,Vector3.One);
        Part(mesh,surface,"dog_head",neckBase+neckDirection*(breed==Breed.GermanShepherd?.3456f:.32f),right,Vector3.UnitY,f,Vector3.One);
        var tailBaseFront=dog.TailPitch==0?bodyFront:bodyFront*MathF.Cos(dog.TailPitch)+bodyUp*MathF.Sin(dog.TailPitch);
        var tailBaseUp=dog.TailPitch==0?bodyUp:Vector3.Cross(tailBaseFront,right);
        var tailFront=dog.TailYaw==0?tailBaseFront:tailBaseFront*MathF.Cos(dog.TailYaw)+right*MathF.Sin(dog.TailYaw);
        var tailRight=dog.TailYaw==0?right:Vector3.Cross(tailBaseUp,tailFront);
        Part(mesh,surface,"dog_tail",c-bodyFront*((breed==Breed.GermanShepherd?.6625f:.53f)*dog.Stretch)+bodyUp*(breed==Breed.GermanShepherd?.064f:.085f),tailRight,tailBaseUp,tailFront,Vector3.One);
        for(int i=0;i<dog.Legs.Length;i++)
        {
            var leg=dog.Legs[i];
            var outward=Vector3.Dot(leg.Hip-c,right)>0?right:-right;
            AxialPart(mesh,surface,i%2==0?"dog_rear_thigh":"dog_thigh",leg.Hip,leg.Knee-leg.Hip,new(1,1,proportions.Upper/AuthoredThigh),outward);
            AxialPart(mesh,surface,i%2==0?"dog_rear_shin":"dog_shin",leg.Knee,leg.Foot-leg.Knee,new(1,1,proportions.Lower/AuthoredShin));
            var jointFront=Vector3.Cross(outward,Vector3.UnitY);
            Part(mesh,surface,"dog_joint",leg.Hip,outward,Vector3.UnitY,jointFront,Vector3.One);
            Part(mesh,surface,"dog_joint",leg.Knee,outward,Vector3.UnitY,jointFront,new(.80f,.80f,.80f));
            // The sole's lower face remains exactly 0.045 m below the stance center.
            Part(mesh,surface,"dog_foot",leg.Foot,right,Vector3.UnitY,f,Vector3.One);
        }
    }

    private void BuildSnake(List<Vertex> mesh,List<Vector3> surface,Snake snake)
    {
        var nodes=snake.Nodes;
        if(sculpture==SnakeStyle.Sleek){BuildSleekSnake(mesh,surface,nodes);return;}
        for(int i=0;i<nodes.Length-1;i++)
        {
            var delta=nodes[i+1]-nodes[i];
            var taper=i>=nodes.Length-4?1-(i-(nodes.Length-5))*.11f:1f;
            AxialPart(mesh,surface,"snake_link",(nodes[i]+nodes[i+1])/2,delta,new(taper,1,delta.Length()/SnakeLinkLength));
        }
        var forward=Vector3.Normalize(nodes[0]-nodes[1]);
        AxialPart(mesh,surface,"snake_head",nodes[0]+forward*.056f,forward,Vector3.One);
    }
    // Preserve pad bottom plane while smoothly narrowing and dropping the rear.
    // Local mesh +Y is up; no change to sampled nodes or movement.
    internal static Vector2 SleekTaper(int index,int count)
    {
        var t=Math.Clamp(index/(float)(count-1),0,1);
        return new(1-.58f*MathF.Pow(t,1.5f),1-.35f*t*t);
    }
    private void BuildSleekSnake(List<Vertex> mesh,List<Vector3> surface,Vector3[] nodes)
    {
        const float padBottom=.157f;
        var count=nodes.Length-1;
        static Vector3 Up(Vector3 front)=>Vector3.Cross(front,Vector3.Normalize(Vector3.Cross(Vector3.UnitY,front)));
        for(int i=0;i<count;i++)
        {
            var delta=nodes[i+1]-nodes[i];var forward=Vector3.Normalize(delta);var taper=SleekTaper(i,count);
            var center=(nodes[i]+nodes[i+1])/2-Up(forward)*(padBottom*(1-taper.Y));
            AxialPart(mesh,surface,"snake_sleek_link",center,forward,new(taper.X,taper.Y,delta.Length()/SnakeLinkLength));
        }
        for(int i=1;i<count;i++)
        {
            var a=Vector3.Normalize(nodes[i]-nodes[i-1]);var b=Vector3.Normalize(nodes[i+1]-nodes[i]);
            var axis=Vector3.Normalize(a+b);var taper=SleekTaper(i,count);
            AxialPart(mesh,surface,"snake_sleek_joint",nodes[i]-Up(axis)*(padBottom*(1-taper.Y)),axis,new(taper.X,taper.Y,1));
        }
        var head=Vector3.Normalize(nodes[0]-nodes[1]);
        AxialPart(mesh,surface,"snake_sleek_head",nodes[0]+head*.056f,head,Vector3.One);
    }
}

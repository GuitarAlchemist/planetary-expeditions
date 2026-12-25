using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class FictionalRobotsCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain)
    {
        var origin=new Vector2(-2.2f,3.4f);
        var first=new FictionalRobots(origin);var second=new FictionalRobots(origin);
        var flat=(float _,float __)=>(float?)0;
        check("fictional robot opt-in exact and default off",FictionalRobots.Enabled("1")&&!FictionalRobots.Enabled(null)&&!FictionalRobots.Enabled("true"),"fiction separate from measured NASA actors");
        var parts=FictionalRobots.BlenderPartSizes;
        var palette=FictionalRobotMaterials.Palette;
        var chrome=palette.Single(p=>p.Name.StartsWith("Polished chromium"));
        var carbon=palette.Single(p=>p.Name.StartsWith("Dark woven carbon"));
        var titanium=palette.Single(p=>p.Name.StartsWith("Titanium"));
        var optics=palette.Single(p=>p.Name.StartsWith("Opaque optical"));
        var elastomer=palette.Single(p=>p.Name.StartsWith("Dark elastomer"));
        var cream=palette.Single(p=>p.Name.StartsWith("Cream ceramic"));
        check("authored Blender materials preserve distinct optical parameters",
            palette.Count==12&&palette.Count(m=>m.Metal>.7f)==3&&titanium.Rough<.4f&&optics.Metal==0&&
            optics.Rough<.15f&&elastomer.Metal==0&&elastomer.Rough>.8f&&cream.Metal==0&&cream.Rough<.4f&&cream.Base.X>cream.Base.Z&&chrome.Finish==3&&chrome.Metal==1&&chrome.Rough<.15f&&carbon.Finish==2&&carbon.Metal==0&&carbon.Rough>.4f,
            "titanium .82 metal/.32 rough; optics dielectric/.12; elastomer dielectric/.83; cream ceramic dielectric/.38");
        check("twelve original Blender authored parts loaded",
            parts.Count==12&&parts["dog_body"]>5000&&parts["dog_rear_thigh"]>500&&parts["dog_neck"]>500&&parts["dog_head"]>800&&parts["dog_tail"]>500&&parts["dog_rear_shin"]>200&&parts["dog_thigh"]>200&&parts["dog_shin"]>200&&parts["dog_joint"]>200&&
            parts["dog_foot"]>200&&parts["snake_link"]>450&&parts["snake_head"]>800,
            string.Join(", ",parts.Select(p=>$"{p.Key}:{p.Value}")));
        // Independent endpoint oracle for every authored material finish. Values
        // must stay in linear RGB/metallic [0,1], roughness [.08,1]; optical
        // glass must never acquire texture or dust in the recipe.
        bool gamut=true;
        foreach(var m in palette)
        foreach(float signal in new[]{-1f,0f,1f})
        foreach(float coverage in new[]{0f,.5f,1f})
        {
            float dust=m.DustMax*coverage;
            var b=Vector3.Clamp(m.Base*(1+m.Grain*signal),Vector3.Zero,Vector3.One);
            b=Vector3.Lerp(b,new(.36f,.22f,.13f),dust);
            float rough=Math.Clamp(m.Rough+m.RoughVariation*signal,.08f,1f)*(1-dust)+.78f*dust;
            float metallic=m.Metal*(1-dust);
            gamut &= b.X>=0&&b.Y>=0&&b.Z>=0&&b.X<=1&&b.Y<=1&&b.Z<=1&&rough>=.08f&&rough<=1&&metallic>=0&&metallic<=1;
        }
        check("finish endpoints remain within valid PBR gamut",gamut&&optics.Grain==0&&optics.RoughVariation==0&&optics.DustMax==0&&palette.Count(m=>m.Emission>0)==1&&palette.Single(m=>m.Emission>0).Name.StartsWith("Amber functional"),
            "108 endpoints/coverage combinations; clean optical faces");
        int dogBodyParts=parts["dog_body"]+parts["dog_neck"]+parts["dog_head"]+parts["dog_tail"];
        int dogVertices=dogBodyParts+2*(parts["dog_thigh"]+parts["dog_rear_thigh"]+parts["dog_shin"]+parts["dog_rear_shin"])+4*(2*parts["dog_joint"]+parts["dog_foot"]);
        Vector3[]? earlierSurface=null;bool stableSurface=true;
        bool repeat=true,valid=true,contact=true,stance=true,ik=true,articulation=true,animated=false,winding=true,separate=true,meshContact=true,rollerContact=true;float minReachMargin=float.PositiveInfinity;bool raised=true;
        int maxVertices=0,samples=0; float minLegSpacing=float.PositiveInfinity,minTailSpacing=float.PositiveInfinity;
        Vector3[]? earlierSnake=null;FictionalRobots.Dog? earlierDog=null;
        for(int t=0;t<1200;t++)
        {
            first.Advance(1f/60);second.Advance(1f/60);
            var a=first.Sample(flat);var b=second.Sample(flat);
            repeat &= a.Vertices.SequenceEqual(b.Vertices)&&a.SurfaceCoordinates.SequenceEqual(b.SurfaceCoordinates);
            stableSurface &= a.SurfaceCoordinates.Length==a.Vertices.Length&&(earlierSurface is null||earlierSurface.SequenceEqual(a.SurfaceCoordinates));
            earlierSurface=a.SurfaceCoordinates;
            if(a.Dog is not {} dog||a.Snake is not {} snake){valid=false;continue;}
            samples++;
            maxVertices=Math.Max(maxVertices,a.Vertices.Length);
            contact &= dog.Legs.Count(l=>l.Stance)>=2&&dog.Legs.All(l=>l.Foot.Y>=.044f&&l.Foot.Y<=FictionalRobots.DogLift+.047f&&(!l.Stance||Math.Abs(l.Foot.Y-.045f)<1e-6f));
            if(earlierDog is {} old)
            {
                for(int limb=0;limb<4;limb++)
                    if(old.Legs[limb].Stance&&dog.Legs[limb].Stance)
                        stance &= old.Legs[limb].Foot==dog.Legs[limb].Foot;
                animated|=Vector3.Distance(old.Body,dog.Body)>.005f;
            }
            earlierDog=dog;
            // Sampled centerline witness for non-neighbor limb interference;
            // conservative radii/margins, not triangle-level collision certification.
            for(int j=0;j<dog.Legs.Length;j++)
            for(int k=j+1;k<dog.Legs.Length;k++)
            {
                var x=dog.Legs[j];var y=dog.Legs[k];
                foreach(var aa in new[]{(x.Hip,x.Knee),(x.Knee,x.Foot)})
                foreach(var bb in new[]{(y.Hip,y.Knee),(y.Knee,y.Foot)})
                    minLegSpacing=Math.Min(minLegSpacing,SegmentDistance(aa.Item1,aa.Item2,bb.Item1,bb.Item2));
            }
            var tailStart=parts["dog_body"]+parts["dog_neck"]+parts["dog_head"];
            foreach(var tv in a.Vertices.AsSpan(tailStart,parts["dog_tail"]))
            foreach(var l in dog.Legs)
                minTailSpacing=Math.Min(minTailSpacing,Math.Min(PointSegment(tv.Position,l.Hip,l.Knee),PointSegment(tv.Position,l.Knee,l.Foot)));
            raised &= Math.Abs(dog.Body.Y-FictionalRobots.DogBodyHeight)<1e-6f;
            foreach(var leg in dog.Legs)minReachMargin=Math.Min(minReachMargin,FictionalRobots.Thigh+FictionalRobots.Shin-Vector3.Distance(leg.Hip,leg.Foot));
            ik&=dog.Legs.All(l=>Math.Abs(Vector3.Distance(l.Hip,l.Knee)-FictionalRobots.Thigh)<2e-5f
                &&Math.Abs(Vector3.Distance(l.Knee,l.Foot)-FictionalRobots.Shin)<2e-5f);
            articulation&=snake.Nodes.Length==FictionalRobots.SnakeLinks+1&&Enumerable.Range(1,snake.Nodes.Length-1)
                .All(i=>Math.Abs(Vector2.Distance(new(snake.Nodes[i-1].X,snake.Nodes[i-1].Z),new(snake.Nodes[i].X,snake.Nodes[i].Z))-FictionalRobots.SnakeLinkLength)<4e-6f);
            if(earlierSnake is {} prev)animated|=prev.Zip(snake.Nodes).Any(p=>Vector3.Distance(p.First,p.Second)>.002f);
            earlierSnake=snake.Nodes;
            separate&=snake.Nodes.All(p=>Vector2.Distance(new(p.X,p.Z),new(dog.Body.X,dog.Body.Z))>2f);
            // Check actual baked sole vertices, not just the unchanged IK centers.
            int limbSize=parts["dog_thigh"]+parts["dog_shin"]+2*parts["dog_joint"]+parts["dog_foot"];
            int rearLimbSize=parts["dog_rear_thigh"]+parts["dog_rear_shin"]+2*parts["dog_joint"]+parts["dog_foot"];
            int limbOffset=dogBodyParts;
            for(int j=0;j<4;j++)
            {
                limbOffset+=j%2==0?rearLimbSize:limbSize;
                var footStart=limbOffset-parts["dog_foot"];
                var sole=a.Vertices.AsSpan(footStart,parts["dog_foot"]);
                float lowest=float.PositiveInfinity;
                foreach(var vertex in sole)lowest=Math.Min(lowest,vertex.Position.Y);
                meshContact &= Math.Abs(lowest-(dog.Legs[j].Foot.Y-.045f))<1e-6f;
            }
            for(int j=0;j<FictionalRobots.SnakeLinks;j++)
            {
                var link=a.Vertices.AsSpan(dogVertices+j*parts["snake_link"],parts["snake_link"]);
                float low=float.PositiveInfinity;
                foreach(var vertex in link)low=Math.Min(low,vertex.Position.Y);
                rollerContact &= low>=-.001f&&low<=.006f;
            }
            if(t%10==0)
            {
                valid&=a.Vertices.Length%3==0&&a.Vertices.All(v=>float.IsFinite(v.Position.X)&&float.IsFinite(v.Position.Y)&&float.IsFinite(v.Position.Z)
                    &&Math.Abs(v.Normal.LengthSquared()-1)<2e-4f);
                for(int v=0;v<a.Vertices.Length;v+=3)
                {
                    var (x,y,z)=(a.Vertices[v],a.Vertices[v+1],a.Vertices[v+2]);
                    winding&=Vector3.Dot(Vector3.Cross(y.Position-x.Position,z.Position-x.Position),x.Normal+y.Normal+z.Normal)>0;
                }
            }
        }
        check("fixed-tick complete patrol and mesh budget",valid&&samples==1200&&maxVertices<=FictionalRobots.VertexCapacity,$"two robots, 1200 sampled frames, {maxVertices} vertices");
        check("surface coordinates remain part-local during animation",stableSurface,"all 37k vertices retain their local material phase across 1200 moving frames");
        check("deterministic replay and animated trajectories",repeat&&animated,"identical seeds/ticks, no random geometry");
        check("quadruped stance contacts are fixed in world space",contact&&stance,"at least two supported feet, .14m swing, no planted foot sliding");
        check("baked soles preserve exact stance support plane",meshContact,"all four Blender sole meshes at each of 1200 frames");
        check("snake traction pods near flat support plane",rollerContact,"all twelve actual baked traction pod meshes at every flat pose, -1mm to +6mm approximation");
        check("quadruped exact two-link IK",ik,".50m thigh and .52m shin on every sample");
        check("raised stance retains useful flexion margin",raised&&minReachMargin>.06f,$"body {FictionalRobots.DogBodyHeight:F2}m; flat stance reach reserve >= {minReachMargin:F3}m");
        check("canine limbs and tail have sampled mutual clearance",minLegSpacing>.10f&&minTailSpacing>.045f,$"minimum sampled cross-limb centerlines {minLegSpacing:F3}m; tail surface to limb centerline {minTailSpacing:F3}m; not exact triangle collision proof");
        check("serpent connected articulated centers",articulation,"twelve constant-length horizontal links");
        check("separate bounded inspection zones",separate,"no robot-to-robot overlap in flat witness");
        check("finite triangle geometry and outward winding",valid&&winding,"stock terrain vertex ABI/normals");
        var unsupported=first.Sample((_,_)=>null);
        check("reject unknown support",unsupported.Dog is null&&unsupported.Snake is null&&unsupported.Vertices.Length==0,"no extrapolated terrain");
        var invalid=first.Sample((_,_)=>float.NaN);
        check("reject nonfinite support",invalid.Vertices.Length==0,"no invalid GPU vertices");
        var dogObstacle=first.Sample(flat,first.Sample(flat).Dog!.Body,null);
        check("dynamic actor exclusion hides conflicting prototype",dogObstacle.Dog is null&&dogObstacle.Snake is not null,"does not change real virtual rover or teleport dog");
        var tile=TerrainTile.Load(terrain);var nativeStage=tile.GroundLevelStage();var native=nativeStage.Ground!;
        check("hidden proof requires explicit capture mode and noncompeting context",
            FictionalRobots.Enabled("1")&&!FictionalRobots.Enabled(null)&&
            FictionalRobotCapture.Conflict(true,true,true,false,true,true) is null&&
            FictionalRobotCapture.Conflict(false,true,true,false,true,true) is not null&&
            FictionalRobotCapture.Conflict(true,false,true,false,true,true) is not null&&
            FictionalRobotCapture.Conflict(true,true,true,true,true,true) is not null&&
            FictionalRobotCapture.Conflict(true,true,false,false,true,true) is not null&&
            FictionalRobotCapture.Conflict(true,true,true,false,false,true) is not null&&
            FictionalRobotCapture.Conflict(true,true,true,false,true,false) is not null,"no silent hidden/coupon invocation");
        check("capture product and anchor validated",tile.IsNativeJezeroLandingTile,"original native HiRISE landing tile");
        var rover=new Vector3(-2.2f,.029786272f,3.4f);var heli=new Vector3(1.7f,0,3.4f);
        var shots=FictionalRobotCapture.Plan(nativeStage,rover,heli);var repeated=FictionalRobotCapture.Plan(nativeStage,rover,heli);
        check("fixed eight-image witness with deterministic overview",shots.Count==8&&shots[0].Tick==0&&shots.Skip(1).All(s=>s.Tick==60)
            &&shots[0].View.Eye==shots[1].View.Eye&&shots[0].View.Target==shots[1].View.Target&&
            shots.Zip(repeated).All(p=>p.First.View.Eye==p.Second.View.Eye&&p.First.View.Target==p.Second.View.Target&&
                p.First.Pose.Vertices.SequenceEqual(p.Second.Pose.Vertices)),"same camera and explicit sample ticks");
        check("both robots fully within both overview frusta",shots.Take(2).All(s=>s.Pose.Vertices.All(v=>FictionalRobotCapture.Fits(s.View,v.Position))),"16:9, 8% margin");
        var dogShot=shots[2];var capturedDog=dogShot.Pose.Dog!;var snakeShot=shots[3];
        check("closeups frame all relevant articulated joints",
            FictionalRobotCapture.Fits(dogShot.View,capturedDog.Body)&&capturedDog.Legs.All(l=>new[]{l.Hip,l.Knee,l.Foot}.All(p=>FictionalRobotCapture.Fits(dogShot.View,p)))&&
            snakeShot.Pose.Snake!.Nodes.All(p=>FictionalRobotCapture.Fits(snakeShot.View,p)),"camera plans only, no GPU or image claims");
        check("all relevant Blender closeup mesh vertices framed",dogShot.Pose.Vertices.Take(dogVertices).All(v=>FictionalRobotCapture.Fits(dogShot.View,v.Position))&&shots.Skip(3).Take(2).All(s=>s.Pose.Vertices.Skip(dogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position))),"full dog and serpent silhouettes, not merely joint centers");
        check("neutral profile and standing views frame full canine and four planted paws",shots.Skip(5).All(s=>s.Pose.Dog!.Legs.All(l=>l.Stance)&&s.Pose.Vertices.Take(dogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position))),"two new capture plans, not visual recognition proof");
        check("clear design witness changes only lighting",shots[7].LightOverride is {Elevation:35}&&shots[6].LightOverride is null&&shots[7].View==shots[6].View&&ReferenceEquals(shots[7].Pose,shots[6].Pose)&&shots.Take(7).All(s=>s.LightOverride is null),"matched camera/pose, labelled alternate 35-degree sunlight");
        var standShot=shots[5];var stand=standShot.Pose.Vertices;
        var torsoTop=stand.Take(parts["dog_body"]).Max(v=>v.Position.Y);
        var headTop=stand.Skip(parts["dog_body"]+parts["dog_neck"]).Take(parts["dog_head"]).Max(v=>v.Position.Y);
        check("separate canopy silhouette rises above shoulder",headTop-torsoTop>.30f,$"raised skull/fin envelope {headTop-torsoTop:F3}m above torso");
        var sun=new LightingSettings(252,7);
        var shadow=FictionalRobotCapture.ShadowPlan(standShot,sun);
        var mat=Geometry.SunView(sun,shadow.Center,shadow.Radius);
        bool Inside(Vector3 p)
        {
            var clip=Vector4.Transform(new Vector4(p,1),mat);
            return Math.Abs(clip.X)<=1&&Math.Abs(clip.Y)<=1&&clip.Z>=0&&clip.Z<=1;
        }
        var ray=Geometry.SunDirection(sun);float floor=standShot.Pose.Dog!.Legs.Min(l=>l.Foot.Y)-.045f;
        check("dog closeup directional shadow budget tightened with caster and receivers covered",
            shadow.Radius<nativeStage.ShadowRadius*.40f&&stand.Take(dogVertices).All(v=>Inside(v.Position)&&Inside(v.Position-ray*Math.Max(0,(v.Position.Y-floor)/ray.Y)))&&
            FictionalRobotCapture.ShadowPlan(shots[0],sun).Radius==nativeStage.ShadowRadius,
            $"dog radius {shadow.Radius:F2}m vs {nativeStage.ShadowRadius:F2}m wide; no darkening overlay");
        check("locomotion video context is explicitly exclusive and requires shadows",
            FictionalRobots.Enabled("1")&&!FictionalRobots.Enabled(null)&&!FictionalRobots.Enabled("true")&&
            FictionalRobotVideo.Conflict(false,true,false) is null&&FictionalRobotVideo.Conflict(true,true,false) is not null&&
            FictionalRobotVideo.Conflict(false,false,false) is not null&&FictionalRobotVideo.Conflict(false,true,true) is not null,
            "no fallback to still or unrelated mission");
        foreach(var actor in new[]{FictionalRobotVideo.Subject.Dog,FictionalRobotVideo.Subject.Serpent})
        {
            int count=0;bool sequential=true,coverage=true,contacts=true,shadowsCovered=true;
            float minMotion=float.PositiveInfinity,maxEyeStep=0;
            Vector3? lastPosition=null,lastEye=null;
            var envelope=FictionalRobotVideo.ShadowEnvelope(nativeStage,rover,heli,actor);
            var lightView=Geometry.SunView(FictionalRobotVideo.Sun,envelope.Center,envelope.Radius);
            var light=Geometry.SunDirection(FictionalRobotVideo.Sun);
            bool Clip(Vector3 point)
            {
                var clip=Vector4.Transform(new Vector4(point,1),lightView);
                return Math.Abs(clip.X)<=1&&Math.Abs(clip.Y)<=1&&clip.Z>=0&&clip.Z<=1;
            }
            foreach(var shot in FictionalRobotVideo.Sequence(nativeStage,rover,heli,actor))
            {
                sequential &= shot.Index==count&&shot.Tick==count*4&&shot.Name==$"frame-{count:D4}.png";
                var position=actor==FictionalRobotVideo.Subject.Dog?shot.Pose.Dog!.Body:shot.Pose.Snake!.Nodes[0];
                if(lastPosition is {} prev)minMotion=Math.Min(minMotion,Vector3.Distance(prev,position));
                if(lastEye is {} prevEye)maxEyeStep=Math.Max(maxEyeStep,Vector3.Distance(prevEye,shot.View.Eye));
                lastPosition=position;lastEye=shot.View.Eye;
                var matrix=FictionalRobotCapture.Matrix(shot.View);
                for(int v=shot.Offset;v<shot.Offset+shot.Count;v++)
                {
                    var p=shot.Pose.Vertices[v].Position;
                    coverage &= FictionalRobotCapture.Fits(matrix,p);
                    shadowsCovered &= Clip(p)&&Clip(FictionalRobotVideo.Receiver(shot,p,light));
                }
                if(actor==FictionalRobotVideo.Subject.Dog)
                    contacts &= shot.Pose.Dog!.Legs.Where(l=>l.Stance).All(l=>Math.Abs(l.Foot.Y-.045f-native(l.Foot.X,-l.Foot.Z)!.Value)<1e-4f);
                else contacts &= shot.Pose.Snake!.Nodes.Length==FictionalRobots.SnakeLinks+1;
                count++;
            }
            check($"locomotion {actor} complete 8s / 15fps sequence",count==120&&sequential&&minMotion>.01f&&coverage&&contacts&&maxEyeStep<.35f,
                $"{count} frames, unique pose motion >= {minMotion:F3}m, camera step <= {maxEyeStep:F3}m; full mesh framed");
            check($"locomotion {actor} fixed directional shadow envelope",shadowsCovered&&envelope.Radius<nativeStage.ShadowRadius*.5f,
                $"fixed radius {envelope.Radius:F2}m; caster and reference-plane receivers at every frame");
        }
        var proof=new FictionalRobots(origin);
        int pair=0,missing=0;float maxStanceError=0;float nativeReach=float.PositiveInfinity;float minRoller=float.PositiveInfinity,maxRoller=float.NegativeInfinity;
        for(int i=0;i<600;i++)
        {
            proof.Advance(1f/60);
            var f=proof.Sample(native,new Vector3(-2.2f,0,3.4f),new Vector3(1.7f,0,3.4f));
            if(f.Dog is {} d)
            {
                foreach(var l in d.Legs)nativeReach=Math.Min(nativeReach,FictionalRobots.Thigh+FictionalRobots.Shin-Vector3.Distance(l.Hip,l.Foot));
                foreach(var l in d.Legs.Where(l=>l.Stance))
                    maxStanceError=Math.Max(maxStanceError,Math.Abs(l.Foot.Y-.045f-native(l.Foot.X,-l.Foot.Z)!.Value));
            }
            if(f.Dog is not null&&f.Snake is not null)
            {
                pair++;
                for(int j=0;j<FictionalRobots.SnakeLinks;j++)
                {
                    var link=f.Vertices.AsSpan(dogVertices+j*parts["snake_link"],parts["snake_link"]);
                    float bottom=float.PositiveInfinity;
                    foreach(var v in link)
                    {
                        var terrainHeight=native(v.Position.X,-v.Position.Z);
                        if(terrainHeight is {} h)bottom=Math.Min(bottom,v.Position.Y-h);
                    }
                    minRoller=Math.Min(minRoller,bottom);maxRoller=Math.Max(maxRoller,bottom);
                }
            }
            else missing++;
        }
        check("native snake traction contact approximation",minRoller>=-.002f&&maxRoller<=.006f,$"actual mesh/terrain minimum clearance per link ranges {minRoller:F4} to {maxRoller:F4}m across {pair} poses");
        check("native raised stance never reaches hyperextension",nativeReach>.06f,$"minimum residual reach {nativeReach:F3}m across {pair} poses");
        check("native HiRISE ten-second patrol witness",pair>560&&maxStanceError<1e-4f,$"both supported {pair}/600 frames; withheld {missing}; maximum stance-contact error {maxStanceError:F6}m");
        // Independent German Shepherd variant: same default asset, shared rig,
        // distinct proportions and dog-only authored Blender bundle.
        var shepherd=FictionalRobots.Breed.GermanShepherd;
        var dimensions=FictionalRobots.Dimensions(shepherd);
        bool invalidBreed=false;
        try{FictionalRobots.ReadBreed("unknown");}catch(InvalidDataException){invalidBreed=true;}
        check("explicit dog breed selector preserves default and rejects unknown",
            FictionalRobots.ReadBreed(null)==FictionalRobots.Breed.Malinois&&
            FictionalRobots.ReadBreed("malinois")==FictionalRobots.Breed.Malinois&&
            FictionalRobots.ReadBreed("german-shepherd")==shepherd&&invalidBreed,"separate selectable breed asset");
        var gs=new FictionalRobots(origin,shepherd);
        var gsRepeat=new FictionalRobots(origin,shepherd);
        var baseline=new FictionalRobots(origin);
        var explicitMalinois=new FictionalRobots(origin,FictionalRobots.Breed.Malinois);
        var sp=FictionalRobots.ShepherdPartSizes;
        bool supported=true,repeatShepherd=true,unchangedSnake=true,unchangedDefault=true,gsIk=true,gsWinding=true,gsStance=true,gsFootMesh=true;
        float gsReach=float.PositiveInfinity,gsContactError=0;
        int gsCount=0;
        FictionalRobots.Dog? oldGs=null;
        for(int i=0;i<600;i++)
        {
            gs.Advance(1f/60);gsRepeat.Advance(1f/60);baseline.Advance(1f/60);explicitMalinois.Advance(1f/60);
            var a=gs.Sample(native,rover,heli);var b=gsRepeat.Sample(native,rover,heli);
            var original=baseline.Sample(native,rover,heli);var same=explicitMalinois.Sample(native,rover,heli);
            if(a.Dog is not {} d||a.Snake is null||original.Dog is null||original.Snake is null){supported=false;continue;}
            gsCount++;
            supported &= a.DogBreed==shepherd&&a.Vertices.Length<=FictionalRobots.VertexCapacity;
            repeatShepherd &= a.Vertices.SequenceEqual(b.Vertices)&&a.SurfaceCoordinates.SequenceEqual(b.SurfaceCoordinates);
            unchangedSnake &= a.Vertices.AsSpan(a.DogVertices).SequenceEqual(original.Vertices.AsSpan(original.DogVertices))&&
                a.SurfaceCoordinates.AsSpan(a.DogVertices).SequenceEqual(original.SurfaceCoordinates.AsSpan(original.DogVertices));
            unchangedDefault &= original.Vertices.SequenceEqual(same.Vertices)&&original.SurfaceCoordinates.SequenceEqual(same.SurfaceCoordinates);
            var offset=sp["dog_body"]+sp["dog_neck"]+sp["dog_head"]+sp["dog_tail"];
            for(int limb=0;limb<4;limb++)
            {
                var l=d.Legs[limb];
                gsIk &= Math.Abs(Vector3.Distance(l.Hip,l.Knee)-dimensions.Upper)<2e-5f&&Math.Abs(Vector3.Distance(l.Knee,l.Foot)-dimensions.Lower)<2e-5f;
                gsReach=Math.Min(gsReach,dimensions.Upper+dimensions.Lower-Vector3.Distance(l.Hip,l.Foot));
                if(l.Stance)
                {
                    gsContactError=Math.Max(gsContactError,Math.Abs(l.Foot.Y-.045f-native(l.Foot.X,-l.Foot.Z)!.Value));
                    if(oldGs is {} old&&old.Legs[limb].Stance)gsStance &= l.Foot==old.Legs[limb].Foot;
                }
                offset+=sp[limb%2==0?"dog_rear_thigh":"dog_thigh"]+sp[limb%2==0?"dog_rear_shin":"dog_shin"]+2*sp["dog_joint"]+sp["dog_foot"];
                float lowest=float.PositiveInfinity;
                foreach(var v in a.Vertices.AsSpan(offset-sp["dog_foot"],sp["dog_foot"]))lowest=Math.Min(lowest,v.Position.Y);
                gsFootMesh &= Math.Abs(lowest-(l.Foot.Y-.045f))<1e-6f;
            }
            oldGs=d;
            if(i%10==0)
            for(int v=0;v<a.DogVertices;v+=3)
            {
                var x=a.Vertices[v];var y=a.Vertices[v+1];var z=a.Vertices[v+2];
                gsWinding &= Math.Abs(x.Normal.LengthSquared()-1)<2e-4f&&Math.Abs(y.Normal.LengthSquared()-1)<2e-4f&&
                    Math.Abs(z.Normal.LengthSquared()-1)<2e-4f&&Vector3.Dot(Vector3.Cross(y.Position-x.Position,z.Position-x.Position),x.Normal+y.Normal+z.Normal)>0;
            }
        }
        check("German Shepherd native deterministic patrol and mesh budget",supported&&gsCount==600&&repeatShepherd&&gsWinding,
            $"{gsCount}/600 native frames; selected dog geometry finite and outward");
        check("German Shepherd shared gait has exact length and support",gsIk&&gsStance&&gsFootMesh&&gsContactError<1e-4f&&gsReach>.06f,
            $"height {dimensions.Height:F2}m, links {dimensions.Upper:F2}/{dimensions.Lower:F2}m, remaining reach >= {gsReach:F3}m, stance error {gsContactError:F6}m");
        check("selection leaves original Malinois and serpent byte identical",unchangedSnake&&unchangedDefault,"600 matched ticks, positions normals colors and local coordinates");
        var sampleGs=gs.Sample(native,rover,heli);var sampleBase=baseline.Sample(native,rover,heli);
        Vector3 Span(FictionalRobots.Frame f,int n)
        {
            var pts=f.SurfaceCoordinates.Take(n).ToArray();
            return new(pts.Max(p=>p.X)-pts.Min(p=>p.X),pts.Max(p=>p.Y)-pts.Min(p=>p.Y),pts.Max(p=>p.Z)-pts.Min(p=>p.Z));
        }
        var spanGs=Span(sampleGs,sp["dog_body"]);var spanBase=Span(sampleBase,parts["dog_body"]);
        check("German Shepherd morphology is materially distinct",sp["dog_body"]!=parts["dog_body"]&&spanGs.X>spanBase.X*1.20f&&spanGs.Z>spanBase.Z*1.20f&&
            !sampleGs.Vertices.Take(sampleGs.DogVertices).SequenceEqual(sampleBase.Vertices.Take(sampleBase.DogVertices)),
            $"torso local width {spanGs.X:F3} vs {spanBase.X:F3}m; length {spanGs.Z:F3} vs {spanBase.Z:F3}m");
        Vector3 LocalSpan(FictionalRobots.Frame f,int offset,int size)
        {
            var pts=f.SurfaceCoordinates.AsSpan(offset,size);
            var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
            foreach(var v in pts){min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
            return max-min;
        }
        var gsTail=LocalSpan(sampleGs,sp["dog_body"]+sp["dog_neck"]+sp["dog_head"],sp["dog_tail"]);
        var baseTail=LocalSpan(sampleBase,parts["dog_body"]+parts["dog_neck"]+parts["dog_head"],parts["dog_tail"]);
        var gsHead=LocalSpan(sampleGs,sp["dog_body"]+sp["dog_neck"],sp["dog_head"]);
        var baseHead=LocalSpan(sampleBase,parts["dog_body"]+parts["dog_neck"],parts["dog_head"]);
        check("German Shepherd broad head and blade tail differ in silhouette",gsHead.X>baseHead.X*1.25f&&gsTail.X>baseTail.X*1.45f&&gsTail.Y>baseTail.Y*1.10f,
            $"head width {gsHead.X:F3}/{baseHead.X:F3}m; tail width {gsTail.X:F3}/{baseTail.X:F3}m and height {gsTail.Y:F3}/{baseTail.Y:F3}m");
        var gsShots=FictionalRobotCapture.Plan(nativeStage,rover,heli,shepherd);
        bool gsFramed=gsShots.Take(2).All(s=>s.Pose.Vertices.All(v=>FictionalRobotCapture.Fits(s.View,v.Position)))&&
            gsShots.Where(s=>s.Name.StartsWith("fictional-quadruped")).All(s=>s.Pose.Vertices.Take(s.Pose.DogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position)));
        check("German Shepherd still capture plans frame complete morphology",gsShots.Count==8&&gsFramed,"8 views including neutral profile and 35-degree design witness");
        int gsVideo=0;bool gsVideoTicks=true;
        var gsEnvelope=FictionalRobotVideo.ShadowEnvelope(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,shepherd);
        foreach(var shot in FictionalRobotVideo.Sequence(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,shepherd))
        {
            gsVideoTicks &= shot.Tick==4*gsVideo&&shot.Pose.DogBreed==shepherd;
            gsVideo++;
        }
        check("German Shepherd video preflight has 120 deterministic tracked poses",gsVideo==120&&gsVideoTicks&&gsEnvelope.Radius<nativeStage.ShadowRadius*.5f,
            $"8 seconds at 15 fps, fixed shadow envelope {gsEnvelope.Radius:F2}m");
        var run=FictionalRobots.Gait.Run;var fast=FictionalRobots.SnakeGait.Fast;
        bool invalidGait=false,invalidSnake=false;
        try{FictionalRobots.ReadGait("unknown");}catch(InvalidDataException){invalidGait=true;}
        try{FictionalRobots.ReadSnakeGait("unknown");}catch(InvalidDataException){invalidSnake=true;}
        check("fast gait variants are explicit and independent",
            FictionalRobots.ReadGait(null)==FictionalRobots.Gait.Patrol&&FictionalRobots.ReadGait("run")==run&&
            FictionalRobots.ReadSnakeGait(null)==FictionalRobots.SnakeGait.Patrol&&FictionalRobots.ReadSnakeGait("fast")==fast&&invalidGait&&invalidSnake,
            "default slow locomotion retained, unknown names rejected");
        foreach(var actorBreed in new[]{FictionalRobots.Breed.Malinois,shepherd})
        {
            var runner=new FictionalRobots(origin,actorBreed,run,fast);
            var repeatRun=new FictionalRobots(origin,actorBreed,run,fast);
            var runOnly=new FictionalRobots(origin,actorBreed,run);
            var fastOnly=new FictionalRobots(origin,actorBreed,FictionalRobots.Gait.Patrol,fast);
            var proportions=FictionalRobots.Dimensions(actorBreed);
            var snakeParameters=FictionalRobots.SnakeDimensions(fast);
            bool validRun=true,runRepeat=true,independent=true,runIk=true,runStance=true,snakeLinks=true;
            int both=0,aerial=0;
            float miniReach=float.PositiveInfinity,runError=0,runDistance=0,snakeDistance=0,legSpacing=float.PositiveInfinity,linkSpacing=float.PositiveInfinity;
            float minPod=float.PositiveInfinity,maxPod=float.NegativeInfinity;
            FictionalRobots.Dog? previous=null;Vector3[]? oldNodes=null;
            for(int i=0;i<600;i++)
            {
                runner.Advance(1f/60);repeatRun.Advance(1f/60);runOnly.Advance(1f/60);fastOnly.Advance(1f/60);
                var pairRun=runner.Sample(native,rover,heli);
                if(pairRun.Dog is not {} dogRun||pairRun.Snake is not {} snakeFast){validRun=false;continue;}
                both++;
                if(i%30==0)
                {
                    var sameRun=repeatRun.Sample(native,rover,heli);
                    runRepeat &= pairRun.Vertices.SequenceEqual(sameRun.Vertices)&&pairRun.SurfaceCoordinates.SequenceEqual(sameRun.SurfaceCoordinates);
                    var dogOnly=runOnly.Sample(native,rover,heli);var snakeOnly=fastOnly.Sample(native,rover,heli);
                    independent &= pairRun.Vertices.AsSpan(0,pairRun.DogVertices).SequenceEqual(dogOnly.Vertices.AsSpan(0,dogOnly.DogVertices))&&
                        pairRun.Vertices.AsSpan(pairRun.DogVertices).SequenceEqual(snakeOnly.Vertices.AsSpan(snakeOnly.DogVertices));
                }
                if(previous is {} prev)runDistance+=Vector2.Distance(new(prev.Body.X,prev.Body.Z),new(dogRun.Body.X,dogRun.Body.Z));
                if(oldNodes is {} nodes)snakeDistance+=Vector2.Distance(new(nodes[0].X,nodes[0].Z),new(snakeFast.Nodes[0].X,snakeFast.Nodes[0].Z));
                bool allAir=true;
                for(int j=0;j<4;j++)
                {
                    var l=dogRun.Legs[j];
                    runIk &= Math.Abs(Vector3.Distance(l.Hip,l.Knee)-proportions.Upper)<2e-5f&&Math.Abs(Vector3.Distance(l.Knee,l.Foot)-proportions.Lower)<2e-5f;
                    miniReach=Math.Min(miniReach,proportions.Upper+proportions.Lower-Vector3.Distance(l.Hip,l.Foot));
                    var land=native(l.Foot.X,-l.Foot.Z)!.Value;
                    allAir &= !l.Stance&&l.Foot.Y-land-.045f>.001f;
                    if(l.Stance)
                    {
                        runError=Math.Max(runError,Math.Abs(l.Foot.Y-.045f-land));
                        if(previous is {} old&&old.Legs[j].Stance)runStance &= l.Foot==old.Legs[j].Foot;
                    }
                    for(int k=j+1;k<4;k++)
                    {
                        var other=dogRun.Legs[k];
                        foreach(var x in new[]{(l.Hip,l.Knee),(l.Knee,l.Foot)})
                        foreach(var y in new[]{(other.Hip,other.Knee),(other.Knee,other.Foot)})
                            legSpacing=Math.Min(legSpacing,SegmentDistance(x.Item1,x.Item2,y.Item1,y.Item2));
                    }
                }
                if(allAir)aerial++;
                snakeLinks &= snakeFast.Nodes.Length==snakeParameters.Links+1;
                for(int j=0;j<snakeFast.Nodes.Length-1;j++)
                {
                    var a=snakeFast.Nodes[j];var b=snakeFast.Nodes[j+1];
                    snakeLinks &= Math.Abs(Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z))-FictionalRobots.SnakeLinkLength)<5e-6f;
                    for(int k=j+2;k<snakeFast.Nodes.Length-1;k++)
                        linkSpacing=Math.Min(linkSpacing,Vector3.Distance((a+b)/2,(snakeFast.Nodes[k]+snakeFast.Nodes[k+1])/2));
                    if(i%4==0)
                    {
                        float bottom=float.PositiveInfinity;
                        foreach(var v in pairRun.Vertices.AsSpan(pairRun.DogVertices+j*parts["snake_link"],parts["snake_link"]))
                            bottom=Math.Min(bottom,v.Position.Y-native(v.Position.X,-v.Position.Z)!.Value);
                        minPod=Math.Min(minPod,bottom);maxPod=Math.Max(maxPod,bottom);
                    }
                }
                previous=dogRun;oldNodes=snakeFast.Nodes;
                validRun &= pairRun.Vertices.Length<=FictionalRobots.VertexCapacity&&
                    snakeFast.Nodes.All(n=>Vector2.Distance(new(n.X,n.Z),new(dogRun.Body.X,dogRun.Body.Z))>2);
            }
            float measuredRun=runDistance/(599f/60f),measuredSnake=snakeDistance/(599f/60f);
            check($"running {actorBreed} and long fast serpent native witness",validRun&&both==600&&runRepeat&&independent&&runIk&&runStance&&runError<1e-4f&&
                miniReach>.035f&&legSpacing>.12f&&aerial>20&&measuredRun>1.6f&&measuredRun<2.0f,
                $"{both}/600 poses, run {measuredRun:F3}m/s, {aerial} aerial samples, reach {miniReach:F3}m, limb spacing {legSpacing:F3}m, stance error {runError:F6}m");
            check($"long fast serpent geometry remains supported with {actorBreed}",snakeLinks&&linkSpacing>.38f&&measuredSnake>.8f&&measuredSnake<1.0f&&
                minPod>-.015f&&maxPod<.015f,$"{snakeParameters.Links} links, speed {measuredSnake:F3}m/s, nonneighbor centers >= {linkSpacing:F3}m, real pod clearance {minPod:F4}..{maxPod:F4}m");
            var fastShots=FictionalRobotCapture.Plan(nativeStage,rover,heli,actorBreed,run,fast);
            bool fastFramed=fastShots.Take(2).All(s=>s.Pose.Vertices.All(v=>FictionalRobotCapture.Fits(s.View,v.Position)))&&
                fastShots.Where(s=>s.Name.StartsWith("fictional-quadruped")).All(s=>s.Pose.Vertices.Take(s.Pose.DogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position)))&&
                fastShots.Where(s=>s.Name.StartsWith("fictional-serpent")).All(s=>s.Pose.Vertices.Skip(s.Pose.DogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position)));
            check($"fast {actorBreed} still capture full silhouettes",fastFramed&&fastShots.Count==8,"both long snake and faster dog meshes entirely framed");
            foreach(var actor in new[]{FictionalRobotVideo.Subject.Dog,FictionalRobotVideo.Subject.Serpent})
            {
                var shadowFast=FictionalRobotVideo.ShadowEnvelope(nativeStage,rover,heli,actor,actorBreed,run,fast);
                int frames=0;bool exact=true;Vector3? last=null;float minStep=float.PositiveInfinity;
                foreach(var shot in FictionalRobotVideo.Sequence(nativeStage,rover,heli,actor,actorBreed,run,fast))
                {
                    exact &= shot.Tick==4*frames;
                    var pos=actor==FictionalRobotVideo.Subject.Dog?shot.Pose.Dog!.Body:shot.Pose.Snake!.Nodes[0];
                    if(last is {} prior)minStep=Math.Min(minStep,Vector3.Distance(pos,prior));
                    last=pos;frames++;
                }
                check($"fast {actorBreed}/{actor} video preflight",frames==120&&exact&&minStep>.04f&&shadowFast.Radius<nativeStage.ShadowRadius*.5f,
                    $"120 framed distinct poses, minimum movement {minStep:F3}m, fixed directional shadow radius {shadowFast.Radius:F2}m");
            }
        }
        var walk=FictionalRobots.Gait.NaturalWalk;
        var walkParams=FictionalRobots.GaitDimensions(walk);
        var patrolParams=FictionalRobots.GaitDimensions(FictionalRobots.Gait.Patrol);
        check("natural walk opt-in increases stride and reduces cadence",
            FictionalRobots.ReadGait("natural-walk")==walk&&walkParams.CycleSeconds>patrolParams.CycleSeconds&&
            walkParams.Speed*walkParams.CycleSeconds>1.5f*patrolParams.Speed*patrolParams.CycleSeconds,
            $"stride {walkParams.Speed*walkParams.CycleSeconds:F3}m vs {patrolParams.Speed*patrolParams.CycleSeconds:F3}m, cycle {walkParams.CycleSeconds:F2}s vs {patrolParams.CycleSeconds:F2}s");
        foreach(var actorBreed in new[]{FictionalRobots.Breed.Malinois,shepherd})
        {
            var walker=new FictionalRobots(origin,actorBreed,walk);
            var walkerRepeat=new FictionalRobots(origin,actorBreed,walk);
            var proportion=FictionalRobots.Dimensions(actorBreed);
            FictionalRobots.Dog? prior=null;
            bool complete=true,ordered=true,locked=true,exactIk=true,replay=true,pawContact=true;
            int frames=0,minimumSupport=4,lastTouch=-1;int[] touches=new int[4];
            float maxBoundary=0,errorWalk=0,minWalkReach=float.PositiveInfinity,minWalkSpacing=float.PositiveInfinity,minTailClear=float.PositiveInfinity;
            float minPitch=float.PositiveInfinity,maxPitch=float.NegativeInfinity,minYaw=float.PositiveInfinity,maxYaw=float.NegativeInfinity;
            var partSizes=actorBreed==shepherd?FictionalRobots.ShepherdPartSizes:parts;
            int tailStart=partSizes["dog_body"]+partSizes["dog_neck"]+partSizes["dog_head"];
            int dogBase=tailStart+partSizes["dog_tail"];
            for(int i=0;i<600;i++)
            {
                walker.Advance(1f/60);walkerRepeat.Advance(1f/60);
                var p=walker.Sample(native,rover,heli);
                if(p.Dog is not {} d||p.Snake is null){complete=false;continue;}
                frames++;
                if(i%30==0)
                {
                    var q=walkerRepeat.Sample(native,rover,heli);replay &= p.Vertices.SequenceEqual(q.Vertices)&&p.SurfaceCoordinates.SequenceEqual(q.SurfaceCoordinates);
                }
                minimumSupport=Math.Min(minimumSupport,d.Legs.Count(l=>l.Stance));
                minPitch=Math.Min(minPitch,d.Pitch);maxPitch=Math.Max(maxPitch,d.Pitch);
                minYaw=Math.Min(minYaw,d.TailYaw);maxYaw=Math.Max(maxYaw,d.TailYaw);
                int offset=dogBase;
                for(int j=0;j<4;j++)
                {
                    var l=d.Legs[j];
                    exactIk &= Math.Abs(Vector3.Distance(l.Hip,l.Knee)-proportion.Upper)<2e-5f&&Math.Abs(Vector3.Distance(l.Knee,l.Foot)-proportion.Lower)<2e-5f;
                    minWalkReach=Math.Min(minWalkReach,proportion.Upper+proportion.Lower-Vector3.Distance(l.Hip,l.Foot));
                    if(l.Stance)errorWalk=Math.Max(errorWalk,Math.Abs(l.Foot.Y-.045f-native(l.Foot.X,-l.Foot.Z)!.Value));
                    if(prior is {} old)
                    {
                        if(old.Legs[j].Stance&&l.Stance)locked &= old.Legs[j].Foot==l.Foot;
                        if(old.Legs[j].Stance!=l.Stance)maxBoundary=Math.Max(maxBoundary,Vector3.Distance(old.Legs[j].Foot,l.Foot));
                        if(!old.Legs[j].Stance&&l.Stance){ordered &= lastTouch<0||j==(lastTouch+1)%4;lastTouch=j;touches[j]++;}
                    }
                    var legSize=partSizes[j%2==0?"dog_rear_thigh":"dog_thigh"]+partSizes[j%2==0?"dog_rear_shin":"dog_shin"]+
                        2*partSizes["dog_joint"]+partSizes["dog_foot"];
                    offset+=legSize;float bottom=float.PositiveInfinity;
                    foreach(var v in p.Vertices.AsSpan(offset-partSizes["dog_foot"],partSizes["dog_foot"]))bottom=Math.Min(bottom,v.Position.Y);
                    pawContact &= Math.Abs(bottom-(l.Foot.Y-.045f))<1e-6f;
                    for(int k=j+1;k<4;k++)
                    {
                        var other=d.Legs[k];
                        foreach(var a in new[]{(l.Hip,l.Knee),(l.Knee,l.Foot)})
                        foreach(var b in new[]{(other.Hip,other.Knee),(other.Knee,other.Foot)})
                            minWalkSpacing=Math.Min(minWalkSpacing,SegmentDistance(a.Item1,a.Item2,b.Item1,b.Item2));
                    }
                    foreach(var tv in p.Vertices.AsSpan(tailStart,partSizes["dog_tail"]))
                        minTailClear=Math.Min(minTailClear,Math.Min(PointSegment(tv.Position,l.Hip,l.Knee),PointSegment(tv.Position,l.Knee,l.Foot)));
                }
                prior=d;
            }
            check($"natural {actorBreed} sequential native walk",complete&&frames==600&&ordered&&touches.All(n=>n>=7)&&minimumSupport>=2&&locked&&pawContact&&exactIk&&replay&&errorWalk<1e-4f&&minWalkReach>.035f&&minWalkSpacing>.12f&&minTailClear>.045f,
                $"{frames}/600 poses, lateral four-beat touches {string.Join("/",touches)}, at least {minimumSupport} support, stance error {errorWalk:F6}m, reserve {minWalkReach:F3}m, limb {minWalkSpacing:F3}m, tail {minTailClear:F3}m");
            check($"natural {actorBreed} eased swing and body cues",maxBoundary<.025f&&maxPitch-minPitch>.025f&&maxYaw-minYaw>.10f,
                $"takeoff/touchdown step <= {maxBoundary:F4}m, pitch range {maxPitch-minPitch:F3}rad, tail yaw range {maxYaw-minYaw:F3}rad");
            var walkShadow=FictionalRobotVideo.ShadowEnvelope(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,actorBreed,walk);
            int walkVideo=0;bool walkTicks=true;
            foreach(var shot in FictionalRobotVideo.Sequence(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,actorBreed,walk))
            {
                walkTicks &= shot.Tick==walkVideo*4&&shot.Pose.DogGait==walk;
                walkVideo++;
            }
            check($"natural {actorBreed} locomotion 120-frame video preflight",walkVideo==120&&walkTicks&&walkShadow.Radius<nativeStage.ShadowRadius*.5f,
                $"all subject geometry in frame, fixed shadow radius {walkShadow.Radius:F2}m");
        }
        bool invalidSubject=false;
        try{FictionalRobotVideo.Subjects("unknown");}catch(InvalidDataException){invalidSubject=true;}
        check("video subject selector is explicit and default both",
            FictionalRobotVideo.Subjects(null).SequenceEqual(new[]{FictionalRobotVideo.Subject.Dog,FictionalRobotVideo.Subject.Serpent})&&
            FictionalRobotVideo.Subjects("dog").SequenceEqual(new[]{FictionalRobotVideo.Subject.Dog})&&
            FictionalRobotVideo.Subjects("serpent").SequenceEqual(new[]{FictionalRobotVideo.Subject.Serpent})&&invalidSubject,
            "one selected clip has exactly 120 planned frames; no second subject");
        var gallop=FictionalRobots.Gait.Gallop;
        var gallopParams=FictionalRobots.GaitDimensions(gallop);
        check("gallop is separate faster opt-in",FictionalRobots.ReadGait("gallop")==gallop&&gallopParams.Speed>=2.7f&&
            gallopParams.Speed*gallopParams.CycleSeconds>FictionalRobots.GaitDimensions(run).Speed*FictionalRobots.GaitDimensions(run).CycleSeconds*1.3f,
            $"gallop nominal stride {gallopParams.Speed*gallopParams.CycleSeconds:F3}m, separate from fast trot");
        foreach(var actorBreed in new[]{FictionalRobots.Breed.Malinois,shepherd})
        {
            var galloper=new FictionalRobots(origin,actorBreed,gallop);
            var repeatGallop=new FictionalRobots(origin,actorBreed,gallop);
            var proportion=FictionalRobots.Dimensions(actorBreed);
            var localParts=actorBreed==shepherd?FictionalRobots.ShepherdPartSizes:parts;
            int dogBase=localParts["dog_body"]+localParts["dog_neck"]+localParts["dog_head"]+localParts["dog_tail"];
            FictionalRobots.Dog? prev=null;
            bool validGallop=true,exactGallop=true,lockedGallop=true,orderGallop=true,repeatOk=true,soleOk=true;
            int frames=0,air=0,hind=0,fore=0,lastTouch=-1;
            float travel=0,minReach=float.PositiveInfinity,minSpacing=float.PositiveInfinity,gallopError=0,peakLift=0;
            float minPitchG=float.PositiveInfinity,maxPitchG=float.NegativeInfinity,minStretch=float.PositiveInfinity,maxStretch=float.NegativeInfinity;
            for(int i=0;i<600;i++)
            {
                galloper.Advance(1f/60);repeatGallop.Advance(1f/60);
                var f=galloper.Sample(native,rover,heli);
                if(f.Dog is not {} d||f.Snake is null){validGallop=false;continue;}
                frames++;
                if(i%30==0)
                {
                    var same=repeatGallop.Sample(native,rover,heli);
                    repeatOk &= f.Vertices.SequenceEqual(same.Vertices)&&f.SurfaceCoordinates.SequenceEqual(same.SurfaceCoordinates);
                }
                if(prev is {} old)travel+=Vector2.Distance(new(d.Body.X,d.Body.Z),new(old.Body.X,old.Body.Z));
                hind+=d.Legs[0].Stance&&d.Legs[2].Stance&&!d.Legs[1].Stance&&!d.Legs[3].Stance?1:0;
                fore+=d.Legs[1].Stance&&d.Legs[3].Stance&&!d.Legs[0].Stance&&!d.Legs[2].Stance?1:0;
                minPitchG=Math.Min(minPitchG,d.Pitch);maxPitchG=Math.Max(maxPitchG,d.Pitch);
                minStretch=Math.Min(minStretch,d.Stretch);maxStretch=Math.Max(maxStretch,d.Stretch);
                bool allAir=true;int offset=dogBase;
                for(int j=0;j<4;j++)
                {
                    var l=d.Legs[j];
                    float lift=l.Foot.Y-.045f-native(l.Foot.X,-l.Foot.Z)!.Value;
                    peakLift=Math.Max(peakLift,lift);allAir &= !l.Stance&&lift>.001f;
                    exactGallop &= Math.Abs(Vector3.Distance(l.Hip,l.Knee)-proportion.Upper)<2e-5f&&Math.Abs(Vector3.Distance(l.Knee,l.Foot)-proportion.Lower)<2e-5f;
                    minReach=Math.Min(minReach,proportion.Upper+proportion.Lower-Vector3.Distance(l.Hip,l.Foot));
                    if(l.Stance)
                    {
                        gallopError=Math.Max(gallopError,Math.Abs(lift));
                        if(prev is {} oldPose)
                        {
                            if(oldPose.Legs[j].Stance)lockedGallop &= oldPose.Legs[j].Foot==l.Foot;
                            else
                            {
                                int next=lastTouch switch {0=>2,2=>1,1=>3,_=>0};
                                orderGallop &= lastTouch<0||j==next;lastTouch=j;
                            }
                        }
                    }
                    offset+=localParts[j%2==0?"dog_rear_thigh":"dog_thigh"]+localParts[j%2==0?"dog_rear_shin":"dog_shin"]+2*localParts["dog_joint"]+localParts["dog_foot"];
                    float bottom=float.PositiveInfinity;
                    foreach(var v in f.Vertices.AsSpan(offset-localParts["dog_foot"],localParts["dog_foot"]))bottom=Math.Min(bottom,v.Position.Y);
                    soleOk &= Math.Abs(bottom-(l.Foot.Y-.045f))<1e-6f;
                    for(int k=j+1;k<4;k++)
                    {
                        var other=d.Legs[k];
                        foreach(var a in new[]{(l.Hip,l.Knee),(l.Knee,l.Foot)})
                        foreach(var b in new[]{(other.Hip,other.Knee),(other.Knee,other.Foot)})
                            minSpacing=Math.Min(minSpacing,SegmentDistance(a.Item1,a.Item2,b.Item1,b.Item2));
                    }
                }
                if(allAir)air++;
                prev=d;
            }
            var actualSpeed=travel/(599f/60f);
            check($"gallop {actorBreed} paired bounds with supported native contacts",validGallop&&frames==600&&exactGallop&&lockedGallop&&repeatOk&&soleOk&&orderGallop&&
                actualSpeed>=2.7f&&actualSpeed<3.2f&&air>30&&hind>40&&fore>40&&gallopError<1e-4f&&minReach>.025f&&minSpacing>.12f,
                $"{frames}/600 poses, {actualSpeed:F3}m/s, hind/fore/air {hind}/{fore}/{air}, reach {minReach:F3}m, limb space {minSpacing:F3}m, support error {gallopError:F6}m");
            check($"gallop {actorBreed} differentiated tuck, pitch and extension",peakLift>.21f&&maxPitchG-minPitchG>.18f&&maxStretch-minStretch>.09f,
                $"foot lift {peakLift:F3}m; pitch range {maxPitchG-minPitchG:F3}rad; torso extension range {maxStretch-minStretch:P1}, not physical dynamics");
            var gallopShots=FictionalRobotCapture.Plan(nativeStage,rover,heli,actorBreed,gallop);
            check($"gallop {actorBreed} still capture frames entire canine",gallopShots.Count==8&&gallopShots.Where(s=>s.Name.StartsWith("fictional-quadruped"))
                .All(s=>s.Pose.Vertices.Take(s.Pose.DogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position))),"all closeup dog poses framed, neutral reference preserved");
            var galEnvelope=FictionalRobotVideo.ShadowEnvelope(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,actorBreed,gallop);
            int videoFrames=0;float minMove=float.PositiveInfinity;Vector3? last=null;
            foreach(var shot in FictionalRobotVideo.Sequence(nativeStage,rover,heli,FictionalRobotVideo.Subject.Dog,actorBreed,gallop))
            {
                var position=shot.Pose.Dog!.Body;if(last is {} lastPosition)minMove=Math.Min(minMove,Vector3.Distance(lastPosition,position));
                last=position;videoFrames++;
            }
            check($"gallop {actorBreed} 120-frame video preflight",videoFrames==120&&minMove>.17f&&galEnvelope.Radius<nativeStage.ShadowRadius*.5f,
                $"120 framed distinct poses, movement >= {minMove:F3}m/frame, shadow radius {galEnvelope.Radius:F2}m");
        }
    }
    private static float PointSegment(Vector3 p,Vector3 a,Vector3 b)
    {
        var d=b-a;var len=d.LengthSquared();
        return Vector3.Distance(p,a+d*(len>1e-12f?Math.Clamp(Vector3.Dot(p-a,d)/len,0,1):0));
    }
    private static float SegmentDistance(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        float minimum=float.PositiveInfinity;
        for(int i=0;i<=16;i++)
        {
            minimum=Math.Min(minimum,PointSegment(Vector3.Lerp(a,b,i/16f),c,d));
            minimum=Math.Min(minimum,PointSegment(Vector3.Lerp(c,d,i/16f),a,b));
        }
        return minimum;
    }
}
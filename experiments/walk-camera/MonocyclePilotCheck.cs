using System.Numerics;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class MonocyclePilotCheck
{
    public static void Run(Action<string,bool,string> check,string terrain,string assets,string viewFile)
    {
        MonocyclePilot Flat(Func<float,float,float?>? ground=null,Vector3? actor=null)
        {
            var start=MonocycleRoute.TryCircle((_,_)=>0,Vector2.Zero,0)!.AtTick(0);
            return new(start,ground??((_,_)=>0),actor);
        }
        var a=Flat();var start=a.Pose;
        for(int i=0;i<60;i++)a.Step(1,1);
        check("parked input cannot change pose",a.Pose==start&&!a.Active,"60 ticks ignored");
        a.Enter();var b=Flat();b.Enter();
        for(int i=0;i<180;i++){a.Step(1,i<30?1:0);b.Step(1,i<30?1:0);}
        check("fixed tick controls deterministic and forward bound",a.Pose==b.Pose&&a.Speed<=MonocyclePilot.ForwardLimit&&a.Speed>3.99f&&a.Pose.Centre!=start.Centre,$"speed {a.Speed:F3} m/s; centre {a.Pose.Centre}");
        var before=a.Pose;var cockpit=a.Camera();a.ToggleView();var chase=a.Camera();
        check("V switches live view without changing pose",!a.Cockpit&&a.Pose==before&&corp(cockpit)&&corp(chase)&&Vector3.Distance(cockpit.Eye,chase.Eye)>3,"two distinct actual scene cameras");
        var local=Vector3.Transform(cockpit.Eye,Matrix4x4.CreateTranslation(-before.Centre)*Matrix4x4.CreateRotationY(-before.Yaw));
        check("camera lens is outside original opaque wheel, no static feed",Math.Abs(local.Z-1.65f)<1e-5&&local.Z>MonocyclePrototype.OuterRadius&&Math.Abs(local.Y-.35f)<1e-5,$"local lens {local}");
        for(int i=0;i<300;i++)a.Step(-1,0);
        check("reverse bounded and wheel phase follows signed distance",a.Speed>=-MonocyclePilot.ReverseLimit&&a.Speed< -1.49f&&Math.Abs(Math.IEEERemainder(a.Pose.Distance/MonocyclePrototype.OuterRadius,Math.Tau)-a.Pose.WheelAngle)<1e-6,$"{a.Speed:F3}m/s");
        for(int i=0;i<60;i++)a.Step(0,0);
        check("neutral decelerates to rest",a.Speed==0,"no throttle");
        a.Exit();before=a.Pose;a.Step(1,1);
        check("exit brakes and freezes input",!a.Active&&!a.Cockpit&&a.Speed==0&&a.Pose==before,"M/ESC exit");
        var edge=Flat((e,n)=>n> -3?0:null);edge.Enter();for(int i=0;i<360;i++)edge.Step(1,0);
        check("unknown ground stops before footprint or lens crosses edge",edge.Blocked&&edge.Speed==0&&edge.Pose.Centre.Z<3,$"z={edge.Pose.Centre.Z:F3}");
        var steep=Flat((e,n)=>n> -3?0:1);steep.Enter();for(int i=0;i<360;i++)steep.Step(1,0);
        check("steep terrain rejected without upward teleport",steep.Blocked&&steep.Pose.Centre.Y<MonocyclePrototype.OuterRadius+.06f,$"y={steep.Pose.Centre.Y:F3}");
        var avoid=Flat(actor:new(2.5f,0,8));avoid.Enter();for(int i=0;i<360;i++)avoid.Step(1,0);
        check("parked NASA actor keepout stops pilot",avoid.Blocked&&avoid.Pose.Centre.Z<=5,$"z={avoid.Pose.Centre.Z:F3}");
        using var font=RealText.Open(RealText.DefaultFont,false);
        foreach(var (w,h) in new[]{(1280,720),(1920,1080),(960,540),(640,360)})
        {
            var v=MonocycleHud.Build(new(w,h,true,true,40,359,false));
            check($"true font cockpit bounded and outside central live feed {w}x{h}",v.Length is >0 and <=32768&&v.All(x=>x.Position.X>=-.02f&&x.Position.X<=w+.02f&&x.Position.Y>=-.02f&&x.Position.Y<=h+.02f&&OutsideFeed(x.Position,w,h)),$"{v.Length} vertices");
        }
        // Independent raster-like barycentric coverage oracle on actual emitted
        // cockpit bezel and chase header vertices, not the rectangle helper.
        foreach(var (w,h) in new[]{(640,360),(800,600),(1280,720),(1600,900),(1920,1080),(3440,1440)})
        {
            var s=new MonocycleHudSample(w,h,true,true,40,359,false);
            var all=MonocycleHud.Build(s);
            var frame=all[^24..];
            var chaseMesh=MonocycleHud.Build(s with{Cockpit=false});
            var header=chaseMesh[^6..];
            var parked=MonocycleHud.Build(s with{Cockpit=false,Active=false});
            var parkHeader=parked[^6..];
            float scale=Math.Min(w/960f,h/540f);
            bool Frame(float x,float y)=>OutsideFeed(new Vector3(x,y,0),w,h,0);
            bool Header(float x,float y)=>Math.Abs(x-w*.5f)<220*scale&&y<58*scale;
            var frameScore=Coverage(frame,w,h,Frame);var chaseScore=Coverage(header,w,h,Header);var parkScore=Coverage(parkHeader,w,h,Header);
            var oldFrame=Coverage(StripOrderMutant(frame),w,h,Frame);
            var oldHeader=Coverage(StripOrderMutant(header),w,h,Header);
            check($"bezel and header triangle raster coverage {w}x{h}",Valid(frame,24)&&Valid(header,6)&&Valid(parkHeader,6)&&all.Length%3==0&&all.Length<=32768&&frameScore==(0,0)&&chaseScore==(0,0)&&parkScore==(0,0),
                $"24+6+6 vertices; frame/header/park gaps/overlap {frameScore}/{chaseScore}/{parkScore}");
            check($"reject historical strip-order gap mutant {w}x{h}",oldFrame.Gaps>0&&oldHeader.Gaps>0,
                $"mutant frame {oldFrame.Gaps}, header {oldHeader.Gaps} uncovered samples");
        }
        // Independent opening equation: trapezoidal windscreen, y13% to 65%,
        // top 72% and bottom 90% width. No dependency on interior's projector.
        static bool OutsideFeed(Vector3 p,int w,int h,float tolerance=.03f)
        {
            if(p.Y<=.13f*h+tolerance||p.Y>=.65f*h-tolerance)return true;
            var edge=(.14f-.09f*(p.Y/h-.13f)/.52f)*w;
            return p.X<=edge+tolerance||p.X>=w-edge-tolerance;
        }
        static bool Valid(Vertex[] v,int count)
        {
            if(v.Length!=count||v.Any(x=>!float.IsFinite(x.Color.X)||!float.IsFinite(x.Color.Y)||!float.IsFinite(x.Color.Z)||x.Normal!=Vector3.Zero))return false;
            for(int i=0;i<v.Length;i+=3)
                if(Cross(v[i].Position,v[i+1].Position,v[i+2].Position)<=0)return false;
            return true;
        }
        static Vertex[] StripOrderMutant(Vertex[] v)
        {
            var r=v.ToArray();
            for(int i=0;i<r.Length;i+=6){r[i+2]=v[i+5];r[i+4]=v[i+5];r[i+5]=v[i+2];}
            return r;
        }
        static double Cross(Vector3 a,Vector3 b,Vector3 p)=>((double)b.X-a.X)*(p.Y-a.Y)-((double)b.Y-a.Y)*(p.X-a.X);
        static (int Gaps,int Overlap) Coverage(Vertex[] vertices,int w,int h,Func<float,float,bool> expected)
        {
            int gaps=0,overlap=0;
            // At pixel centres staggered by irrational-like noninteger offsets,
            // include every screen region and densely sample even the thin rails.
            for(int y=0;y<h;y+=3)for(int x=0;x<w;x+=3)
            {
                var p=new Vector3(x+.371f,y+.619f,0);if(p.X>=w||p.Y>=h)continue;
                int hit=0,inside=0;
                for(int i=0;i<vertices.Length;i+=3)
                {
                    var a=vertices[i].Position;var b=vertices[i+1].Position;var c=vertices[i+2].Position;
                    double u=Cross(a,b,p),v=Cross(b,c,p),q=Cross(c,a,p);
                    if(u>=-1e-5&&v>=-1e-5&&q>=-1e-5||u<=1e-5&&v<=1e-5&&q<=1e-5)hit++;
                    if(u>1e-5&&v>1e-5&&q>1e-5||u< -1e-5&&v< -1e-5&&q< -1e-5)inside++;
                }
                if(expected(p.X,p.Y)!=(hit>0))gaps++;
                if(inside>1)overlap++;
            }
            return (gaps,overlap);
        }
        var panel=MonocycleTerrainPanel.Sample((e,n)=>e<0?null:3*e-2*n,new(0,0,0));
        check("terrain display retains native samples and unknowns",panel.Heights.Length==117&&panel.Heights.Count(float.IsNaN)==54&&panel.Heights[4*13+6]==0&&panel.Heights[4*13+7]==6&&panel.Heights[3*13+6]==-4,"13x9 north-up 2m sampling; no unknown fill");
        var cockpitWithMap=MonocycleHud.Build(new(1600,900,true,true,-15,359,true,panel));
        check("3D interior + map fit existing fence-owned HUD budget",cockpitWithMap.Length<=32768&&cockpitWithMap.Length>1000&&cockpitWithMap.All(v=>OutsideFeed(v.Position,1600,900))&&ApertureClear(cockpitWithMap,1600,900),$"{cockpitWithMap.Length} vertices; aperture unobstructed");
        var allGround=MonocycleTerrainPanel.Sample((e,n)=>3*e-2*n,Vector3.Zero);
        var allMap=MonocycleHud.Build(new(1600,900,true,true,40,358,false,allGround));
        check("entire live aperture is clear with every terrain sample present",allMap.Length<=32768&&ApertureClear(allMap,1600,900),$"{allMap.Length} vertices; point-in-triangle check across all trim/text/map geometry");
        static bool ApertureClear(Vertex[] vertices,int w,int h)
        {
            for(int y=0;y<31;y++)for(int x=0;x<57;x++)
            {
                var p=new Vector3((x+.37f)*w/57,(y+.61f)*h/31,0);
                if(OutsideFeed(p,w,h))continue;
                for(int i=0;i<vertices.Length;i+=3)
                {
                    var a=vertices[i].Position;var b=vertices[i+1].Position;var c=vertices[i+2].Position;
                    if(p.X<Math.Min(a.X,Math.Min(b.X,c.X))||p.X>Math.Max(a.X,Math.Max(b.X,c.X))||p.Y<Math.Min(a.Y,Math.Min(b.Y,c.Y))||p.Y>Math.Max(a.Y,Math.Max(b.Y,c.Y)))continue;
                    double u=Cross(a,b,p),v=Cross(b,c,p),q=Cross(c,a,p);
                    if(u>=0&&v>=0&&q>=0||u<=0&&v<=0&&q<=0)return false;
                }
            }
            return true;
        }
        var fullSurface=MonocycleInstruments.Terrain(allGround,960,540);var halfSurface=MonocycleInstruments.Terrain(panel,960,540);
        var emptySurface=MonocycleInstruments.Terrain(new(Enumerable.Repeat(float.NaN,117).ToArray()),960,540);
        check("perspective DTM triangulates only complete known cells",fullSurface.Faces.Length==576&&halfSurface.Faces.Length==288&&emptySurface.Faces.Length==0&&
            halfSurface.Faces.All(i=>float.IsFinite(panel.Heights[i])&&halfSurface.Points[i] is not null)&&halfSurface.Points.Count(p=>p is null)==54,
            "192/96/0 triangles; no unknown bridging");
        check("map relief range is native and projected north/far rows recede",fullSurface.Relief==allGround.Heights.Max()-allGround.Heights.Min()&&
            fullSurface.Points[12]!.Value.X-fullSurface.Points[0]!.Value.X<fullSurface.Points[116]!.Value.X-fullSurface.Points[104]!.Value.X,
            $"native sample relief {fullSurface.Relief:F1}m");
        check("speed arc, compass wrap and camera pitch bind actual state",MonocycleInstruments.SpeedFraction(0)==0&&MonocycleInstruments.SpeedFraction(40)==1&&
            MonocycleInstruments.SpeedFraction(-15)==.375f&&MonocycleInstruments.SpeedFraction(90,90)==1&&Math.Abs(MonocycleInstruments.SpeedFraction(40,90)-4f/9)<1e-6f&&MonocycleInstruments.HeadingDelta(359,0)==1&&MonocycleInstruments.HeadingDelta(0,355)==-5&&
            MonocycleInstruments.PitchTenth(new(Vector3.Zero,new Vector3(0,1,1)))==450&&MonocycleInstruments.PitchTenth(new(Vector3.Zero,new Vector3(0,-1,1)))==-450,
            "signed display, bounded arc, compass shortest wrap, simulated camera elevation");
        // Transparent HUD uses a distinct range; every alpha is translucent,
        // every mark stays inside the live projected aperture and clear centre.
        foreach(var (w,h) in new[]{(640,360),(800,600),(1280,720),(1600,900),(1920,1080),(3440,1440)})
        {
            var sample=new MonocycleHudSample(w,h,true,true,90,359,false,allGround,140,-4,90,true,true,true,24);
            var transparent=MonocycleForwardHud.Build(sample);
            var opaque=MonocycleHud.Build(sample);
            float centreLeft=w*.46f,centreRight=w*.54f,centreTop=h*.275f,centreBottom=h*.575f;
            bool ValidForward(Vertex v)=>v.Position.Z>0&&v.Position.Z<=MonocycleForwardHud.MaxAlpha&&v.Normal==Vector3.Zero&&
                !OutsideFeed(v.Position,w,h)&&float.IsFinite(v.Color.X)&&float.IsFinite(v.Color.Y)&&float.IsFinite(v.Color.Z);
            // Independent bounding proof for triangles: each must fit one
            // side of the reserved central rectangle, or above/below it.
            bool CentralClear(Vertex[] v)
            {
                for(int i=0;i<v.Length;i+=3)
                {
                    var a=v[i].Position;var b=v[i+1].Position;var c=v[i+2].Position;
                    if(Math.Max(a.X,Math.Max(b.X,c.X))<centreLeft||Math.Min(a.X,Math.Min(b.X,c.X))>centreRight||
                       Math.Max(a.Y,Math.Max(b.Y,c.Y))<centreTop||Math.Min(a.Y,Math.Min(b.Y,c.Y))>centreBottom)continue;
                    return false;
                }
                return true;
            }
            bool truth=transparent.Length>0&&transparent.Length%3==0&&opaque.Length+transparent.Length<=32768&&transparent.All(ValidForward)&&CentralClear(transparent);
            check($"transparent cockpit range/alpha/clear centre {w}x{h}",truth,$"{opaque.Length}+{transparent.Length} vertices; no opaque HUD, no centre intrusion");
            check($"forward display opt-in strictly isolated {w}x{h}",MonocycleForwardHud.Build(sample with{ForwardHud=false}).Length==0&&MonocycleForwardHud.Build(sample with{Cockpit=false}).Length==0&&
                opaque.SequenceEqual(MonocycleHud.Build(sample with{ForwardHud=false})),"existing console stays bit-identical");
        }
        check("forward sensor horizon, compass and grade are actual projection inputs",Math.Abs(MonocycleForwardHud.HorizonY(0)-.5f)<1e-6&&
            MonocycleForwardHud.HorizonY(10)>.5f&&MonocycleForwardHud.HorizonY(-10)<.5f&&
            Math.Abs(MonocycleForwardHud.HeadingX(359,359,16f/9)-.5f)<1e-6&&MonocycleForwardHud.HeadingX(359,0,16f/9)>.5f&&
            Math.Abs(MonocycleForwardHud.GradePercent(allGround,90)!.Value-300)<1e-3&&Math.Abs(MonocycleForwardHud.GradePercent(allGround,0)!.Value+200)<1e-3&&
            MonocycleForwardHud.GradePercent(panel,90) is null,"real camera projection and four-sample native grade; unknown refused");
        var offroadHud=new MonocycleHudSample(1600,900,true,true,50,0,false,allGround,0,0,90,true,true,true,24);
        check("jump indicator bound to actual offroad state only",MonocycleForwardHud.FlightState(offroadHud,false)=="ASCENT"&&
            MonocycleForwardHud.FlightState(offroadHud with{Vertical10=-12},false)=="DESCENT"&&MonocycleForwardHud.FlightState(offroadHud with{Vertical10=0},false)=="APEX"&&
            MonocycleForwardHud.FlightState(offroadHud with{JumpRefused=true},false)=="JUMP REFUSED"&&MonocycleForwardHud.FlightState(offroadHud with{Offroad=false},false)==""&&
            MonocycleForwardHud.FlightState(offroadHud with{Airborne=false},false)=="GROUND","no simulated IMU/air state fabricated");
        var budgetHud=MonocycleForwardHud.Build(offroadHud,999);
        check("HUD pressure can omit complete low-priority marks, never partial vertices",budgetHud.Length<=999&&budgetHud.Length%3==0&&MonocycleForwardHud.Build(offroadHud,0).Length==0,$"{budgetHud.Length} vertices in reduced budget");
        int worstHud=0;
        foreach(int heading in Enumerable.Range(0,24).Select(i=>i*15))
        foreach(int speed in new[]{-15,0,40,90})
        {
            bool aerial=speed==90;
            var v=new MonocycleHudSample(1600,900,true,true,speed,heading,true,allGround,140,-4,90,true,true,aerial,-24,!aerial);
            worstHud=Math.Max(worstHud,MonocycleHud.Build(v).Length+MonocycleForwardHud.Build(v).Length);
        }
        check("forward HUD 96 heading/speed/status combinations stay under shared 32K budget",worstHud<=32768,$"worst {worstHud} vertices");
        font.Dispose();
        using(var french=RealText.Open(RealText.DefaultFont,true))
        {
            var fr=MonocycleHud.Build(new(1600,900,true,true,-15,359,true,allGround,140,-4));
            check("French true-font instrument HUD obeys budget and aperture",fr.Length<=32768&&ApertureClear(fr,1600,900)&&french.Layout("CINÉMATIQUE  /  FLÈCHES  359°  Δh",12).Missing==0,$"{fr.Length} vertices, accent/degree/delta glyphs present");
            var fs=new MonocycleHudSample(1600,900,true,true,-15,359,true,allGround,140,-4,90,true,true,true,-25);
            var fhud=MonocycleForwardHud.Build(fs);
            check("French translucent forward HUD uses real glyphs and budget",fhud.Length>0&&fhud.Length+MonocycleHud.Build(fs).Length<=32768&&fhud.All(v=>!OutsideFeed(v.Position,1600,900))&&french.Layout("CAP 359° / MONTÉE / PENTE LOCALE",12).Missing==0,$"{fhud.Length} transparent vertices");
            int frWorst=0;
            foreach(int heading in Enumerable.Range(0,24).Select(i=>i*15))
            foreach(int speed in new[]{-15,0,40,90})
            {
                bool aerial=speed==90;
                var v=new MonocycleHudSample(1600,900,true,true,speed,heading,true,allGround,140,-4,90,true,true,aerial,-24,!aerial);
                frWorst=Math.Max(frWorst,MonocycleHud.Build(v).Length+MonocycleForwardHud.Build(v).Length);
            }
            check("French forward HUD 96 heading/speed/status combinations fit 32K",frWorst<=32768,$"worst {frWorst} vertices");
        }
        var tile=TerrainTile.Load(terrain);var stage=tile.GroundLevelStage();var robots=new RobotPilot(assets,stage);
        using var json=JsonDocument.Parse(File.ReadAllBytes(viewFile));
        Vector3 Enu(string name){var v=json.RootElement.GetProperty(name).EnumerateArray().Select(a=>a.GetSingle()).ToArray();return Geometry.World(v[0],v[1],v[2]);}
        var eye=Enu("candidate_camera_enu_m");stage=stage with{Eye=eye,Target=eye+Vector3.Normalize(Enu("candidate_unit_axis_enu"))};
        var route=MonocycleRoute.TryCreate(stage,robots.CinemaAnchor,robots.IngenuityAnchor);
        if(route is null){check("native route",false,"missing route");return;}
        var pilot=new MonocyclePilot(route.AtTick(0),stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor);pilot.Enter();var departure=pilot.Pose.Centre;
        var wheel=MonocyclePrototype.Build().Wheel;float penetration=0,clearance=0;bool known=true;
        for(int tick=0;tick<45;tick++)
        {
            pilot.Step(1,tick<22?1:0);
            float low=float.PositiveInfinity;
            foreach(var v in wheel)
            {
                var p=Vector3.Transform(v.Position,pilot.Pose.Wheel);
                if(stage.Ground!(p.X,-p.Z) is not {} g){known=false;continue;}
                low=Math.Min(low,p.Y-g);penetration=Math.Max(penetration,g-p.Y);
            }
            clearance=Math.Max(clearance,low);
        }
        check("native movement smoke advances and contacts actual rendered tire",known&&!pilot.Blocked&&Vector3.Distance(pilot.Pose.Centre,departure)>.1f&&penetration<.035f&&clearance<.09f,$"delta {Vector3.Distance(departure,pilot.Pose.Centre):F3}m, penetration {penetration:F4}m, clearance {clearance:F4} m");
        var film=MonocycleFilm.Select(route.AtTick(0),stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor);
        var movie=new MonocyclePilot(route.AtTick(0),stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor);
        var movieAgain=new MonocyclePilot(route.AtTick(0),stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor);
        var cabinMovie=new MonocyclePilot(route.AtTick(0),stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor);
        movie.Enter();movie.ToggleView();movieAgain.Enter();movieAgain.ToggleView();cabinMovie.Enter();
        float fastest=0,moviePenetration=0,movieClearance=0;bool deterministic=true,movieKnown=true;int movingFrames=0;
        for(int frame=0;frame<MonocycleFilm.FrameCount;frame++)
        {
            if(frame>0){film.Advance(movie,(frame-1)*4,4);film.Advance(movieAgain,(frame-1)*4,4);film.Advance(cabinMovie,(frame-1)*4,4); }
            deterministic&=movie.Pose==movieAgain.Pose&&movie.Camera()==movieAgain.Camera()&&movie.Speed==movieAgain.Speed&&movie.Pose==cabinMovie.Pose&&movie.Speed==cabinMovie.Speed;
            fastest=Math.Max(fastest,movie.Speed);if(movie.Speed>.1f)movingFrames++;
            var moviePose=movie.Pose;
            float low=float.PositiveInfinity;
            foreach(var v in wheel)
            {
                var p=Vector3.Transform(v.Position,moviePose.Wheel);
                if(stage.Ground!(p.X,-p.Z) is not {} g){movieKnown=false;continue;}
                low=Math.Min(low,p.Y-g);moviePenetration=Math.Max(moviePenetration,g-p.Y);
            }
            movieClearance=Math.Max(movieClearance,low);
        }
        check("120 fixed 15fps native film samples, repeatable drive and brake",deterministic&&movieKnown&&MonocycleFilm.FrameCount==120&&MonocycleFilm.TicksPerFrame==4&&MonocycleFilm.FinalTick==476&&movingFrames>=30&&fastest<=4&&movie.Speed==0&&movie.Pose.Distance>3&&moviePenetration<.035f&&movieClearance<.09f,
            $"profile {film}; {movingFrames} moving frames, max {fastest:F2}m/s, {movie.Pose.Distance:F3}m, pen {moviePenetration:F4}m, float {movieClearance:F4}m, final tick {MonocycleFilm.FinalTick}");
        bool refused=false;try{MonocycleFilm.Select(MonocycleRoute.TryCircle((_,_)=>0,Vector2.Zero,0)!.AtTick(0),(e,n)=>MathF.Abs(n)<1.7f?0:null);}catch(InvalidDataException){refused=true;}
        check("unsupported film refuses bounded candidate profiles",refused,"no invented motion through native sample boundary");
        static bool corp(ExploreView view)=>float.IsFinite(view.Eye.X)&&float.IsFinite(view.Target.X)&&Vector3.Distance(view.Eye,view.Target)>.1f;
    }
}

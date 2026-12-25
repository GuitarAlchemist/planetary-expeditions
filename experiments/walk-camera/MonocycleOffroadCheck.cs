using System.Numerics;
using System.Text.Json;
using System.Security.Cryptography;
using PlanetaryExpeditions;

internal static class MonocycleOffroadCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain,string assets,string viewFile,string output)
    {
        var flat=(Func<float,float,float?>)((_,_)=>0);
        var start=MonocycleRoute.TryCircle(flat,Vector2.Zero,0)!.AtTick(0);
        MonocyclePilot Pilot(Func<float,float,float?> g,Vector3? actor=null)=>new(start,g,actor,offroad:true);
        var old=new MonocyclePilot(start,flat);var oldExplicit=new MonocyclePilot(start,flat,offroad:false);
        old.Enter();oldExplicit.Enter();var fast=Pilot(flat);fast.Enter();
        for(int i=0;i<180;i++){old.Step(1,0);oldExplicit.Step(1,0,i==60);fast.Step(1,0);}
        check("legacy offroad opt-out keeps 4m/s and ignores Space",old.Pose==oldExplicit.Pose&&old.Speed==4&&old.JumpCount==0&&oldExplicit.JumpCount==0,"exact legacy replay");
        check("virtual offroad 9m/s maximum",fast.Speed==9&&fast.Pose.Distance>old.Pose.Distance&&!fast.Airborne&&!fast.Blocked,$"legacy {old.Pose.Distance:F2} m, offroad {fast.Pose.Distance:F2} m");
        var origin=fast.Pose.Centre;var yaw=fast.Pose.Yaw;int airTicks=0;float maxError=0,maxRise=0,maxStep=0;bool stable=true;var last=origin;
        fast.Step(1,0,true);
        check("explicit jump admitted over verified flat terrain",fast.Airborne&&fast.JumpCount==1&&!fast.JumpRefused,"no invented crest or incidental autojump");
        while(fast.Airborne&&airTicks<120)
        {
            airTicks++;float t=airTicks/60f;var now=fast.Pose.Centre;
            var expected=origin+new Vector3(0,2.4f*t-.5f*3.71f*t*t,9*t);
            maxError=Math.Max(maxError,Vector3.Distance(expected,now));maxRise=Math.Max(maxRise,now.Y-origin.Y);
            maxStep=Math.Max(maxStep,Vector3.Distance(last,now));last=now;
            stable&=fast.Speed==9&&fast.Pose.Yaw==yaw&&fast.Pose.Dust is null&&!fast.Blocked;
            fast.Step(-1,1); // no steering or acceleration can alter horizontal inertia midair
        }
        check("fixed tick jump matches independent ballistic oracle",!fast.Airborne&&fast.LandCount==1&&airTicks is >=76 and <=78&&maxError<.002f&&maxRise is >.75f and <.80f&&stable&&maxStep<.16f,
            $"{airTicks}/60s, peak {maxRise:F3}m, max independent position error {maxError:G3}m, max step {maxStep:F3}m");
        check("landed support, wheel spin continuity",Math.Abs(fast.Pose.Centre.Y-MonocyclePrototype.OuterRadius)<.002f&&fast.Speed==9&&fast.Pose.Distance>origin.Z&&Math.Abs(Math.IEEERemainder(fast.Pose.Distance/MonocyclePrototype.OuterRadius,Math.Tau)-fast.Pose.WheelAngle)<1e-6,"no snap to a new horizontal position; inertia retained");
        for(int i=0;i<160;i++)fast.Step(0,0);
        check("faster mode still brakes to rest",fast.Speed==0&&!fast.Blocked,"neutral braking");
        var low=Pilot(flat);low.Enter();low.Step(1,0,true);
        check("standing jump rejected",low.JumpRefused&&!low.Airborne&&low.JumpCount==0,"requires moving forward");
        foreach(var (name,g,actor) in new (string,Func<float,float,float?>,Vector3?)[]{("unknown landing",(e,n)=>n> -8?0:null,null),("wall",(e,n)=>n> -8?0:1,null),("actor",flat,new(2.5f,0,9))})
        {
            var p=Pilot(g,actor);p.Enter();for(int i=0;i<78;i++)p.Step(1,0);p.Step(1,0,true);
            check($"preflight refuses {name}",p.JumpRefused&&!p.Airborne&&p.JumpCount==0,$"last supported z {p.Pose.Centre.Z:F3}");
        }
        var exit=Pilot(flat);exit.Enter();for(int i=0;i<180;i++)exit.Step(1,0);exit.Step(1,0,true);var exitStart=exit.Pose.Centre;exit.Brake();exit.Exit();
        int stopTicks=0;while(exit.Airborne&&stopTicks++<120)exit.Step(0,0);
        check("focus/exit during leap complete bounded landing",!exit.Active&&!exit.Airborne&&exit.Speed==0&&exit.LandCount==1&&exit.Pose.Centre.Z-exitStart.Z>5,"no hover, abrupt vertical stop or teleport");

        // Synthetic known convex hill. This is an analytical test only, never substituted into the actual native scene.
        static float? Hill(float east,float north)=>.65f*MathF.Exp(-MathF.Pow((-north-10)/7,2));
        var hillStart=MonocycleRoute.TryCircle(Hill,Vector2.Zero,0)!.AtTick(0);
        var hillFilm=MonocycleFilm.Select(hillStart,Hill,offroad:true);
        Verify(hillStart,Hill,null,null,hillFilm,"synthetic convex hill",null);

        var tile=TerrainTile.Load(terrain);var stage=tile.GroundLevelStage();var robots=new RobotPilot(assets,stage);
        using var json=JsonDocument.Parse(File.ReadAllBytes(viewFile));
        Vector3 Enu(string name){var v=json.RootElement.GetProperty(name).EnumerateArray().Select(a=>a.GetSingle()).ToArray();return Geometry.World(v[0],v[1],v[2]);}
        var eye=Enu("candidate_camera_enu_m");stage=stage with{Eye=eye,Target=eye+Vector3.Normalize(Enu("candidate_unit_axis_enu"))};
        var route=MonocycleRoute.TryCreate(stage,robots.CinemaAnchor,robots.IngenuityAnchor);
        check("same canonical native start as prior film",route is not null,$"eye {stage.Eye}");
        if(route is null)return;
        var nativeStart=route.AtTick(0);MonocycleFilm film;
        try{film=MonocycleFilm.Select(nativeStart,stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor,offroad:true);}
        catch(InvalidDataException e)
        {
            Console.WriteLine("NOT_MEASURED native jump film: "+e.Message);
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"plan.json"),JsonSerializer.Serialize(new{status="REFUSED_NATIVE",reason=e.Message,frame_status="NOT_MEASURED"}));return;
        }
        Directory.CreateDirectory(output);
        var receipt=Verify(nativeStart,stage.Ground!,robots.CinemaAnchor,robots.IngenuityAnchor,film,"native Jezero",Path.Combine(output,"planned-frames.jsonl"));
        File.WriteAllText(Path.Combine(output,"plan.json"),JsonSerializer.Serialize(new{schema="planetary.monocycle-offroad-plan.v1",status="CPU_PREFLIGHT",frame_status="NOT_MEASURED",frames=120,fps=15,ticks_per_frame=4,profile=film,terrain_sha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(terrain))),view_sha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(viewFile))),receipt},new JsonSerializerOptions{WriteIndented=true}));

        object Verify(MonocycleRoute.Pose pose,Func<float,float,float?> g,Vector3? rover,Vector3? heli,MonocycleFilm film,string label,string? outputRows)
        {
            var p=new MonocyclePilot(pose,g,rover,heli,true);var q=new MonocyclePilot(pose,g,rover,heli,true);
            p.Enter();p.ToggleView();q.Enter();q.ToggleView();
            var wheel=MonocyclePrototype.Build().Wheel;
            float fastest=0,maxPenetration=0,maxGroundGap=0,maxAirGap=0,minTerrain=float.PositiveInfinity,maxTerrain=float.NegativeInfinity;
            bool known=true,exact=true,valid=true;int airborne=0;Vector3 previous=pose.Centre;float maxFrameStep=0;
            using var rows=outputRows is null?null:new StreamWriter(outputRows,false,new System.Text.UTF8Encoding(false));
            for(int frame=0;frame<120;frame++)
            {
                int tick=frame*4;if(frame>0){film.Advance(p,tick-4,4);film.Advance(q,tick-4,4);}
                var a=p.Pose;var b=q.Pose;var v=p.Camera();
                exact&=a==b&&v==q.Camera()&&p.Speed==q.Speed&&p.Airborne==q.Airborne&&p.VerticalVelocity==q.VerticalVelocity;
                valid&=!p.Blocked&&Vector3.Distance(a.Centre,v.Eye)>4;
                fastest=Math.Max(fastest,p.Speed);if(p.Airborne)airborne++;
                if(g(a.Centre.X,-a.Centre.Z) is {} centreH){minTerrain=Math.Min(minTerrain,centreH);maxTerrain=Math.Max(maxTerrain,centreH);}else known=false;
                float least=float.PositiveInfinity;
                foreach(var vertex in wheel)
                {
                    var point=Vector3.Transform(vertex.Position,a.Wheel);
                    if(g(point.X,-point.Z) is not {} h){known=false;continue;}
                    least=Math.Min(least,point.Y-h);maxPenetration=Math.Max(maxPenetration,h-point.Y);
                }
                if(p.Airborne)maxAirGap=Math.Max(maxAirGap,least);else maxGroundGap=Math.Max(maxGroundGap,least);
                maxFrameStep=Math.Max(maxFrameStep,Vector3.Distance(a.Centre,previous));previous=a.Centre;
                if(rows is not null)rows.WriteLine(JsonSerializer.Serialize(new{frame,tick,seconds=tick/60d,centre_m=Vec(a.Centre),camera_eye_m=Vec(v.Eye),camera_target_m=Vec(v.Target),speed_mps=p.Speed,airborne=p.Airborne,vertical_mps=p.VerticalVelocity,wheel_rad=a.WheelAngle,source="native",frame_status="NOT_MEASURED"}));
            }
            check($"{label}: deterministic 120-frame faster jump/land/stop plan",known&&exact&&valid&&airborne>=8&&fastest>=6&&fastest<=9&&p.JumpCount==1&&p.LandCount==1&&!p.Airborne&&p.Speed==0&&p.Pose.Distance>12&&maxPenetration<.035f&&maxGroundGap<.12f&&maxAirGap>.25f&&maxFrameStep<.68f,
                $"profile {film}; speed {fastest:F2}, {airborne} air frames, travel {p.Pose.Distance:F3}m, native terrain span {maxTerrain-minTerrain:F3}m, max penetration {maxPenetration:F4}m, bottom gap ground {maxGroundGap:F4}/air {maxAirGap:F3}m, frame step {maxFrameStep:F3}m");
            return new{max_speed_mps=fastest,airborne_frames=airborne,distance_m=p.Pose.Distance,ground_span_m=maxTerrain-minTerrain,tire_penetration_m=maxPenetration,ground_clearance_m=maxGroundGap,air_clearance_m=maxAirGap,frame_step_m=maxFrameStep,final_tick=476,stop=true,jumps=p.JumpCount,landings=p.LandCount};
        }
        static float[] Vec(Vector3 v)=>[v.X,v.Y,v.Z];
    }
}
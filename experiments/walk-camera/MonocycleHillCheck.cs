using System.Numerics;
using System.Text.Json;
using System.Security.Cryptography;
using PlanetaryExpeditions;

internal static class MonocycleHillCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain,string assets,string output)
    {
        var tile=TerrainTile.Load(terrain);check("original local native product, not interpolated distant backdrop",tile.IsNativeJezeroLandingTile,"verified HiRISE tile SHA and anchor");
        var stage=tile.GroundLevelStage();var robots=new RobotPilot(assets,stage);var g=stage.Ground!;
        var film=MonocycleHillFilm.Select(g,robots.CinemaAnchor,robots.IngenuityAnchor);
        Console.WriteLine(FormattableString.Invariant($"HILL SELECTED centre {film.Start.Centre} yaw {film.Start.Yaw:F5}, gain {film.Gain:F3} m, max grade {film.MaxGrade:P2}, uphill {film.UphillFraction:P1}, {film.CandidatesChecked} exact profiles"));
        var repeat=MonocycleHillFilm.Select(g,robots.CinemaAnchor,robots.IngenuityAnchor);
        check("bounded native hill selection deterministic",film==repeat&&film.Gain>=2&&film.CandidatesChecked is >=1 and <=128,$"gain {film.Gain:F3} m");
        var a=new MonocyclePilot(film.Start,g,robots.CinemaAnchor,robots.IngenuityAnchor,true,true);var b=new MonocyclePilot(film.Start,g,robots.CinemaAnchor,robots.IngenuityAnchor,true,true);
        a.Enter();b.Enter();
        var wheel=MonocyclePrototype.Build().Wheel;
        Directory.CreateDirectory(output);var frames=Path.Combine(output,"planned-frames.jsonl");using var rows=new StreamWriter(frames,false,new System.Text.UTF8Encoding(false));
        bool exact=true,supported=true;float maxSpeed=0,maxPenetration=0,maxClearance=0,maxStep=0,maxGradeError=0,minMeasuredGround=float.PositiveInfinity,maxMeasuredGround=float.NegativeInfinity;
        float first=0,last=0;int up=0,moving=0;var previous=a.Pose.Centre;
        for(int frame=0;frame<MonocycleHillFilm.FrameCount;frame++)
        {
            int tick=frame*4;if(frame>0){film.Advance(a,tick-4,4);film.Advance(b,tick-4,4);}
            var p=a.Pose;var cam=a.Camera();
            exact&=p==b.Pose&&cam==b.Camera()&&a.Speed==b.Speed;
            var h=g(p.Centre.X,-p.Centre.Z);if(h is null){supported=false;continue;}
            if(frame==0)first=h.Value;last=h.Value;minMeasuredGround=Math.Min(minMeasuredGround,h.Value);maxMeasuredGround=Math.Max(maxMeasuredGround,h.Value);
            maxSpeed=Math.Max(maxSpeed,a.Speed);maxStep=Math.Max(maxStep,Vector3.Distance(p.Centre,previous));previous=p.Centre;
            // Independent chord in ENU with 6m separation. Verify camera pitch is the measured slope, not artistic tilt.
            var forward=new Vector2(MathF.Sin(p.Yaw),MathF.Cos(p.Yaw));var xz=new Vector2(p.Centre.X,p.Centre.Z);
            var lo=xz-3*forward;var hi=xz+3*forward;
            if(g(lo.X,-lo.Y) is not {} before||g(hi.X,-hi.Y) is not {} after){supported=false;continue;}
            float grade=(after-before)/6;float expected=float.RadiansToDegrees(MathF.Atan(grade));
            var d=cam.Target-cam.Eye;float found=float.RadiansToDegrees(MathF.Atan2(d.Y,new Vector2(d.X,d.Z).Length()));
            maxGradeError=Math.Max(maxGradeError,MathF.Abs(found-expected));
            if(a.Speed>.05f){moving++;if(grade>.012f)up++;}
            float clearance=float.PositiveInfinity;
            foreach(var v in wheel)
            {
                var point=Vector3.Transform(v.Position,p.Wheel);
                if(g(point.X,-point.Z) is not {} field){supported=false;continue;}
                maxPenetration=Math.Max(maxPenetration,field-point.Y);clearance=Math.Min(clearance,point.Y-field);
            }
            maxClearance=Math.Max(maxClearance,clearance);supported&=!a.Blocked&&!a.Airborne&&MathF.Abs(grade)<=MonocycleHillFilm.MaxGradeLimit;
            var where=tile.GeographicAnchor.Offset(p.Centre.X,-p.Centre.Z);
            rows.WriteLine(JsonSerializer.Serialize(new{frame,tick,seconds=tick/60d,centre_enu_m=new[]{p.Centre.X,-p.Centre.Z,p.Centre.Y},ground_up_m=h.Value,gain_m=h.Value-first,latitude=where.Latitude,longitude=where.Longitude,speed_mps=a.Speed,grade_percent=grade*100,camera_pitch_deg=found,camera_eye_m=Vec(cam.Eye),camera_target_m=Vec(cam.Target),wheel_rad=p.WheelAngle,frame_status="NOT_MEASURED"}));
        }
        rows.Flush();float gain=last-first;
        check("native cockpit ASCENT, real ground-height gain with no teleport",supported&&exact&&gain>=2&&MathF.Abs(gain-film.Gain)<1e-5&&maxStep<.45f&&a.Pose.Distance is >47 and <50&&maxSpeed==6&&a.Speed==0&&a.JumpCount==0&&maxPenetration<.035f&&maxClearance<.12f,$"gain {gain:F3}m / {a.Pose.Distance:F3}m; frame max displacement {maxStep:F3}m; tire penetration {maxPenetration:F4}m; grounded gap {maxClearance:F4}m");
        check("pitch tracks actual 6m native chord",maxGradeError<.001f&&moving>0&&(float)up/moving>=.7f,$"pitch error {maxGradeError:G3} degrees; uphill {up}/{moving} frames");
        bool rejected=false;try{MonocycleHillFilm.Select((_,_)=>null);}catch(InvalidDataException){rejected=true;}
        check("unknown tile refuses film instead of substituting synthetic terrain",rejected,"native support absent");
        var start=tile.GeographicAnchor.Offset(film.Start.Centre.X,-film.Start.Centre.Z);var end=tile.GeographicAnchor.Offset(a.Pose.Centre.X,-a.Pose.Centre.Z);
        File.WriteAllText(Path.Combine(output,"plan.json"),JsonSerializer.Serialize(new{schema="planetary.monocycle-hill-plan.v1",status="CPU_PREFLIGHT",frame_status="NOT_MEASURED",frames=150,fps=15,throttle_ticks=MonocycleHillFilm.ThrottleTicks,terrain_sha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(terrain))),start_geo=start,end_geo=end,start_enu_m=new[]{film.Start.Centre.X,-film.Start.Centre.Z,film.Start.Centre.Y},end_enu_m=new[]{a.Pose.Centre.X,-a.Pose.Centre.Z,a.Pose.Centre.Y},yaw_rad=film.Start.Yaw,gain_m=gain,distance_m=a.Pose.Distance,max_grade_percent=film.MaxGrade*100,uphill_moving_fraction=film.UphillFraction,attempts=film.CandidatesChecked,max_speed_mps=maxSpeed,max_sampled_penetration_m=maxPenetration,max_grounded_clearance_m=maxClearance,max_camera_pitch_error_deg=maxGradeError,stop=true},new JsonSerializerOptions{WriteIndented=true}));
        static float[] Vec(Vector3 v)=>[v.X,v.Y,v.Z];
    }
}
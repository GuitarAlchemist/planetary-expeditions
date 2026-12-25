using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class MonocycleCheck
{
    public static void Run(Action<string,bool,string> check,string terrain,string neighbor,string assets,string viewPath)
    {
        var mesh=MonocyclePrototype.Build();var replay=MonocyclePrototype.Build();
        bool Valid(Vertex[] a)=>a.Length>0&&a.Length%3==0&&a.All(v=>float.IsFinite(v.Position.X)&&float.IsFinite(v.Position.Y)&&float.IsFinite(v.Position.Z)&&MathF.Abs(v.Normal.LengthSquared()-1)<2e-5f&&v.Color.Z>=0&&v.Color.Z<MonocyclePrototype.Optics.Length&&v.Color.Z==(int)v.Color.Z);
        bool Wound(Vertex[] a)=>Enumerable.Range(0,a.Length/3).All(i=>{var (p,q,s)=(a[i*3],a[i*3+1],a[i*3+2]);return Vector3.Dot(Vector3.Cross(q.Position-p.Position,s.Position-p.Position),p.Normal+q.Normal+s.Normal)>0&&p.Color.Z==q.Color.Z&&q.Color.Z==s.Color.Z;});
        string Hash(Vertex[] a)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(a.AsSpan())));
        check("all procedural vehicle meshes finite deterministic and valid",new[]{mesh.Wheel,mesh.Cabin,mesh.Dust}.All(a=>Valid(a)&&Wound(a))&&Hash(mesh.Wheel)==Hash(replay.Wheel)&&Hash(mesh.Cabin)==Hash(replay.Cabin)&&Hash(mesh.Dust)==Hash(replay.Dust),$"wheel {mesh.Wheel.Length/3}, cabin {mesh.Cabin.Length/3}, dust {mesh.Dust.Length/3} triangles");
        var outer=mesh.Wheel.Max(v=>MathF.Sqrt(v.Position.Y*v.Position.Y+v.Position.Z*v.Position.Z));var inner=mesh.Wheel.Min(v=>MathF.Sqrt(v.Position.Y*v.Position.Y+v.Position.Z*v.Position.Z));
        var cabinRadius=mesh.Cabin.Max(v=>MathF.Sqrt(v.Position.Y*v.Position.Y+v.Position.Z*v.Position.Z));
        check("actual annular wheel clearance and capsule fit",MathF.Abs(outer-MonocyclePrototype.OuterRadius)<1e-5&&cabinRadius<inner,$"outside {outer:F3}m, inside {inner:F3}m, pod bound {cabinRadius:F3}m");
        check("optical classes use distinct physical-role factors",MonocyclePrototype.Optics.All(x=>x.Roughness>=.08f&&x.Roughness<=1&&x.Metal is 0 or 1&&x.Emission>=0)&&MonocyclePrototype.Optics[(int)MonocyclePrototype.Material.Titanium].Metal==1&&MonocyclePrototype.Optics[(int)MonocyclePrototype.Material.Canopy].Metal==0&&MonocyclePrototype.Optics[(int)MonocyclePrototype.Material.Tread].Roughness>.7f,"metal/ceramic/glazing proxy/tread roles, no imported source material");
        if(Environment.GetEnvironmentVariable(MonocyclePrototype.BlenderDetailsVariable) is {Length:>0} asset)
        {
            using var header=new BinaryReader(File.OpenRead(asset));
            var signature=header.ReadBytes(8);var character=signature.SequenceEqual("MONOLOD3"u8.ToArray());
            var cruiser=character||signature.SequenceEqual("MONOLOD2"u8.ToArray());
            var expanded=MonocyclePrototype.AddBlenderDetails(mesh,asset);
            check("Blender detail asset retains original contact geometry and dust exactly",expanded.Wheel.Length>mesh.Wheel.Length&&expanded.Cabin.Length>mesh.Cabin.Length&&Hash(expanded.Wheel[..mesh.Wheel.Length])==Hash(mesh.Wheel)&&(cruiser?Hash(expanded.Cabin[..mesh.Cabin.Length])!=Hash(mesh.Cabin):Hash(expanded.Cabin[..mesh.Cabin.Length])==Hash(mesh.Cabin))&&Hash(expanded.Dust)==Hash(mesh.Dust),$"{expanded.Wheel.Length/3} total wheel, {expanded.Cabin.Length/3} cabin triangles");
            check("premium variant uses graphite and copper without changing standard material palette",MonocyclePrototype.Optics.Length==7&&MonocyclePrototype.DetailedOptics.Length==8&&MonocyclePrototype.DetailedOptics[1].Base.X<.1f&&MonocyclePrototype.DetailedOptics[7].Metal==1&&expanded.Cabin.Any(v=>v.Color.Z==7),"materials distinct and copper actually present in authored mesh");
            if(cruiser)
            {
                var radius=expanded.Cabin.Max(v=>MathF.Sqrt(v.Position.Y*v.Position.Y+v.Position.Z*v.Position.Z));
                check("cruiser replaces egg with bounded faceted lower hull, separate greenhouse and forward optics",radius<.95f&&expanded.Cabin.Count(v=>v.Color.Z==(int)MonocyclePrototype.Material.Canopy)>30&&expanded.Cabin.Any(v=>v.Position.Z>.83f&&v.Color.Z==(int)MonocyclePrototype.Material.Canopy)&&expanded.Cabin.Any(v=>v.Position.Y>.40f&&v.Color.Z==(int)MonocyclePrototype.Material.Canopy),$"actual pod radial bound {radius:F4}m, original moving tire bore {inner:F4}m; opaque glazing only");
            }
            if(character)
            {
                check("character hull has continuous wide warm front light and visible conductor roles",expanded.DetailVersion==3&&expanded.Cabin.Where(v=>v.Color.Z==8).Max(v=>v.Position.X)-expanded.Cabin.Where(v=>v.Color.Z==8).Min(v=>v.Position.X)>.53f&&expanded.Cabin.Any(v=>v.Color.Z==12)&&expanded.Cabin.Any(v=>v.Color.Z==13)&&expanded.Cabin.Any(v=>v.Color.Z==14)&&expanded.Cabin.Any(v=>v.Color.Z==15)&&MonocyclePrototype.CharacterOptics[8].Emission>.5f,"warm signature light emits colour only, chrome, steel, carbon-composite and matte coating actual material IDs");
                var maxUpError=0f;
                for(int i=0;i<180;i++)
                {
                    var m=Matrix4x4.CreateRotationX(i*MathF.Tau/180)*Matrix4x4.CreateRotationY(i*.17f)*Matrix4x4.CreateTranslation(1,2,3);
                    maxUpError=MathF.Max(maxUpError,Vector3.Distance(Vector3.TransformNormal(MonocyclePrototype.LocalWorldUp(m),m),Vector3.UnitY));
                }
                check("character environment orientation stays world-up throughout wheel rotation",maxUpError<1e-6f,$"180 poses, max direction error {maxUpError:E4}");
            }
            mesh=expanded;
        }
        var flat=MonocycleRoute.TryCircle((_,_)=>0,Vector2.Zero,0)!;
        check("flat loop arc length and actual wheel contact",Math.Abs(flat.LoopDistance-MathF.Tau*MonocycleRoute.LoopRadius)<.001&&Math.Abs(flat.AtTick(0).Centre.Y-MonocyclePrototype.OuterRadius)<1e-6,$"{flat.LoopDistance:F6}m per {MonocycleRoute.LoopTicks} ticks");
        var maxAir=0f;var maxPenetration=0f;var maxSpinError=0d;
        for(int tick=0;tick<MonocycleRoute.LoopTicks+1;tick++)
        {
            var a=flat.AtTick(tick);var b=flat.AtTick(tick+1);
            var low=mesh.Wheel.Min(v=>Vector3.Transform(v.Position,a.Wheel).Y);
            maxAir=MathF.Max(maxAir,low);maxPenetration=MathF.Max(maxPenetration,-low);
            var spin=Math.Abs(Math.IEEERemainder(b.WheelAngle-a.WheelAngle,Math.Tau)-(b.Distance-a.Distance)/MonocyclePrototype.OuterRadius);
            maxSpinError=Math.Max(maxSpinError,spin);
            if(Vector3.TransformNormal(Vector3.UnitY,a.Cabin)!=Vector3.UnitY)throw new InvalidOperationException("cabin rolls with tire");
        }
        check("real rotating mesh rolls without slip or cabin roll",maxPenetration<1e-5&&maxAir<.002f&&maxSpinError<1e-6,$"flat max air {maxAir:G5}m, penetration {maxPenetration:G5}m, rotation error {maxSpinError:G5}rad");
        check("loop boundary does not reset wheel roll",flat.AtTick(0).Centre==flat.AtTick(MonocycleRoute.LoopTicks).Centre&&flat.AtTick(0).WheelAngle!=flat.AtTick(MonocycleRoute.LoopTicks).WheelAngle&&flat.AtTick(1011)==flat.AtSeconds(1011d/60d+1e-9),"loop has fixed spatial seam but continuous distance/phase");
        check("refuses unknown and too-steep ground and actor intrusion",MonocycleRoute.TryCircle((e,n)=>e<0?null:0,Vector2.Zero,0) is null&&MonocycleRoute.TryCircle((e,n)=>e,Vector2.Zero,0) is null&&MonocycleRoute.TryCircle((_,_)=>0,Vector2.Zero,0,new Vector3(2.5f,0,0)) is null,"three negative controls");

        var primary=TerrainTile.Load(terrain);var tile=primary.JoinedTo(TerrainTile.Load(neighbor));var stage=tile.GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        using var json=JsonDocument.Parse(File.ReadAllBytes(viewPath));
        Vector3 Enu(string name){var v=json.RootElement.GetProperty(name).EnumerateArray().Select(a=>a.GetSingle()).ToArray();return Geometry.World(v[0],v[1],v[2]);}
        var eye=Enu("candidate_camera_enu_m");var view=stage with{Eye=eye,Target=eye+Vector3.Normalize(Enu("candidate_unit_axis_enu"))};
        var route=MonocycleRoute.TryCreate(view,robots.CinemaAnchor,robots.IngenuityAnchor);
        check("existing joined native NASA terrain supports actual demonstration loop",route is not null,"current camera art-direction fixture (not source photography pose)");
        if(route is null)return;
        var solo=MonocycleRoute.TryCreate(view with{Ground=primary.GroundLevelStage().Ground},robots.CinemaAnchor,robots.IngenuityAnchor);
        check("fixed capture route is also supported by the single native tile",solo is not null&&solo.AtTick(MonocycleRoute.CaptureTick)==route.AtTick(MonocycleRoute.CaptureTick),"no dependency on asynchronous neighbor load");
        var captureView=route.CaptureView(view);var poseAtCapture=route.AtTick(MonocycleRoute.CaptureTick);
        var localOffset=Vector3.TransformNormal(captureView.Eye-poseAtCapture.Centre,Matrix4x4.Transpose(Matrix4x4.CreateRotationY(poseAtCapture.Yaw)));
        check("fixed capture camera true repeat and three-quarter framing",captureView==route.CaptureView(view)&&Vector3.Distance(localOffset,new(5.5f,1.16f,3.8f))<1e-5&&Vector3.Distance(captureView.Target,poseAtCapture.Centre+Vector3.UnitY*.1f)<1e-6,$"tick {MonocycleRoute.CaptureTick}; 6.7m camera offset; no wall clock");
        // Independent oracle on all rendered tire vertices (not the planner's contact sample table) every 6 ticks.
        var allKnown=true;float penetration=0,air=0;int dusty=0;
        for(int tick=0;tick<=MonocycleRoute.LoopTicks;tick+=6)
        {
            var pose=route.AtTick(tick);float low=float.PositiveInfinity;
            foreach(var v in mesh.Wheel)
            {
                var p=Vector3.Transform(v.Position,pose.Wheel);
                if(stage.Ground!(p.X,-p.Z) is not {} ground){allKnown=false;continue;}
                var clearance=p.Y-ground;penetration=MathF.Max(penetration,-clearance);low=MathF.Min(low,clearance);
            }
            air=MathF.Max(air,low);
            if(pose.Dust is not null)dusty++;
        }
        check("native tire contact verified on actual triangle vertices",allKnown&&penetration<.035f&&air<.09f,$"max penetration {penetration:F4}m, max clearance {air:F4}m, dust admitted {dusty}/121 poses, route {route.LoopDistance:F2}m");
        Console.WriteLine(FormattableString.Invariant($"MONOCYCLE CPU initial wheel centre {route.AtTick(0).Centre}; route gravity not solved (stage {stage.Gravity}m/s² stored for future dynamics). SHA wheel {Hash(mesh.Wheel)} cabin {Hash(mesh.Cabin)}"));
    }
}

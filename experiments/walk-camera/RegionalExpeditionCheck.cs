using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class RegionalExpeditionCheck
{
    public static void Run(Action<string,bool,string> check,string bundle)
    {
        var e=RegionalExpeditionStage.Load(bundle);
        var vertices=e.Stage.BuildMesh(new LandingMarker(0,0)).Vertices;
        check("regional expedition bounded native and strip triangles",vertices.Length==(e.StartClearance==2?111906:84208)*3&&e.VertexCount==vertices.Length,$"{vertices.Length/3} triangles");
        var first=e.TrySample(0)!.Value;var last=e.TrySample(e.Distance)!.Value;
        check("regional expedition exact continuous endpoints",(e.StartClearance==2?Vector2.Distance(new(first.Eye.X,-first.Eye.Z),new(79.118034f,-48.595177f))<.001f&&Math.Abs(first.Eye.Y-2.6010807f)<.03f:Math.Abs(first.Eye.X)<.001&&Math.Abs(first.Eye.Z)<.001&&Math.Abs(e.Distance-2625.777755)<.01)&&Vector2.Distance(new(last.Eye.X,-last.Eye.Z),new(-2377.8f,557.4f))<3,$"start {first.Eye}, end {last.Eye}, {e.Distance:F3}m/{e.Duration:F3}s at virtual {RegionalExpeditionStage.ScenicSpeed}m/s");
        var previous=first.Eye;var max=0f;var supported=true;var forward=true;var frames=0;for(double d=.5;d<e.Distance;d+=.5)
        {
            var v=e.TrySample(d);if(v is not {} sample){supported=false;break;}var pos=sample.Eye;var h=e.Ground(pos.X,-pos.Z);supported &= h is float z&&Math.Abs(pos.Y-z-e.ClearanceAt(d))<1e-5;
            max=Math.Max(max,Vector3.Distance(previous,pos));forward &= Vector3.DistanceSquared(sample.Target,pos)>0.001f;previous=pos;frames++;
        }
        max=Math.Max(max,Vector3.Distance(previous,last.Eye));
        check("60Hz continuous accelerated regional camera preflight",supported&&forward&&max<.55f,$"{frames} frames, max XYZ step {max:F6}m");
        // Independent vertical intersection with actual output mesh at sampled
        // poses, including both boundary lines and modeled strip interior.
        var witness=new List<Vector2>();for(int i=0;i<=24;i++){var v=e.TrySample(i*e.Distance/24)!.Value;witness.Add(new(v.Eye.X,-v.Eye.Z));}
        foreach(var n in new[]{-20f,9.12678f,40f})foreach(var x in new[]{-265.13443f,-255f,-243.07960f})witness.Add(new(x,n));
        var errors=0;float maxResidual=0;foreach(var p in witness)
        {
            var ground=e.Ground(p.X,p.Y);float? hit=null;int hits=0;
            for(int i=0;i<vertices.Length;i+=3){var a=vertices[i].Position;var b=vertices[i+1].Position;var c=vertices[i+2].Position;
                var pa=new Vector2(a.X,-a.Z);var u=new Vector2(b.X,-b.Z)-pa;var v=new Vector2(c.X,-c.Z)-pa;var q=p-pa;double det=(double)u.X*v.Y-(double)u.Y*v.X;if(Math.Abs(det)<1e-10)continue;var x=((double)q.X*v.Y-(double)q.Y*v.X)/det;var y=((double)u.X*q.Y-(double)u.Y*q.X)/det;if(x< -1e-6||y< -1e-6||x+y>1+1e-6)continue;hit=(float)(a.Y+x*(b.Y-a.Y)+y*(c.Y-a.Y));hits++;if(ground is {} g)maxResidual=Math.Max(maxResidual,Math.Abs(g-hit.Value));}
            if(ground is null||hit is null||hits==0)errors++;
        }
        check("drawn mesh and ground parity including modeled C0 interfaces",errors==0&&maxResidual<.002f,$"{witness.Count} points independent ray triangle, max residual {maxResidual:F8}m");
        var midpoint=e.TrySample(e.Distance/2)!.Value;
        var midpointDir=Vector3.Normalize(midpoint.Target-midpoint.Eye);
        check("scenic framing retains horizon in midroute",midpointDir.Y is >-.08f and <0,$"pitch {float.RadiansToDegrees(MathF.Asin(midpointDir.Y)):F2} degrees");
        var pan0=e.ArrivalPan(0);var pan8=e.ArrivalPan(8);var panLater=e.ArrivalPan(20);
        check("arrival panorama turns without moving geographic eye",pan0.Eye==last.Eye&&pan8.Eye==last.Eye&&panLater==pan8&&Vector3.Dot(Vector3.Normalize(pan0.Target-pan0.Eye),Vector3.Normalize(pan8.Target-pan8.Eye))<.75f,"bounded 50-degree arrival view, no invented trajectory");
        var missionMap=e.BuildMissionMap(null);
        check("map north-up preserves actual east-west endpoints",missionMap.Route[0].X>missionMap.Route[^1].X&&missionMap.At(0)==missionMap.Route[0]&&missionMap.At(1)==missionMap.Route[^1],"actual geographic map route");
        check("unknown map terrain remains unknown",missionMap.Topography.All(float.IsNaN),"no fabricated elevation without context");
        var syntheticMap=RegionalMap.Create([new(0,0),new(10,0),new(10,50)],[new(new(5,2,-5),Vector3.UnitY,Vector3.One),new(new(10,8,-45),Vector3.UnitY,Vector3.One)],[0,10,60]);
        check("map distance marker follows physical fraction, not normalized chart",Vector2.Distance(syntheticMap.At(1f/6),syntheticMap.Route[1])<.001f&&syntheticMap.Topography.Count(float.IsFinite)==2,"physical path metres and observed bins");
        var playback=new RegionalScenicPlayback(e);
        check("departure clearance smooth and bounded",e.ClearanceAt(0)==e.StartClearance&&Math.Abs(e.ClearanceAt(e.Distance)-8)<1e-5&&Math.Abs(e.ClearanceAt(e.Distance/2)-24)<1e-5,$"{e.DepartureName}, {e.StartClearance}m to 24m scenic reveal, then 8m");
        var firstProposal=playback.Next(5);var skipped=playback.Next(5);
        check("start is presented before elapsed-time motion",firstProposal.Distance==0&&skipped.Distance==0&&playback.Travelled==0,"no unseen first-frame jump");
        playback.Present(0);var stall=playback.Next(5);var failed=playback.Next(5);
        check("failed present and stall are bounded",stall.Distance==.5&&failed.Distance==.5&&playback.Travelled==0,"max 0.5m per presented step; rejected draw does not advance");
        playback.Present(stall.Distance);var rejected=false;try{playback.Present(999);}catch(InvalidDataException){rejected=true;}
        var updates=0;while(!playback.Arrived&&updates<6000){var frame=playback.Next(1d/60);playback.Present(frame.Distance);updates++;}
        check("finite arrival holds without restart or overshoot",rejected&&playback.Arrived&&playback.Travelled==e.Distance&&playback.Next(10).Distance==e.Distance&&updates<6000,$"{updates} presented steps after first movement");        check("outside and side portal unsupported",e.Ground(-255,100) is null&&e.Ground(99999,99999) is null&&e.TrySample(-1) is null&&e.TrySample(e.Distance+1) is null,"no invented collision or route extrapolation");
    }
}

using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class RockIndirectCheck
{
    public static void Synthetic(Action<string,bool,string> check)
    {
        var folder=Directory.CreateTempSubdirectory("planetary-rock-indirect-");
        var path=Path.Combine(folder.FullName,"synthetic.json");
        var data=Path.ChangeExtension(path,".f32");
        try
        {
            const int n=65;
            var heights=new float[n*n];
            for(int row=0;row<n;row++)for(int col=0;col<n;col++)
                heights[row*n+col]=.01f*(col-32)-.02f*(row-32);
            var bytes=MemoryMarshal.AsBytes(heights.AsSpan()).ToArray();
            File.WriteAllBytes(data,bytes);
            File.WriteAllText(path,JsonSerializer.Serialize(new{
                columns=n,rows=n,noData=-9999f,sha256=Convert.ToHexStringLower(SHA256.HashData(bytes)),
                anchor=new{latitudeDeg=0.0,longitudeDegEast=0.0,elevationMeters=0f},
                localFrame=new{firstPixelEast=-32.0,firstPixelNorth=32.0,eastPerColumn=1.0,northPerRow=-1.0}
            }));
            Run(check,path);
            StackedSourceChecks(check);
        }
        finally{File.Delete(data);File.Delete(path);folder.Delete();}
    }

    // Actual combined-renderer command/lifetime seams; no GPU is implied by source checks.
    private static void StackedSourceChecks(Action<string,bool,string> check,
        [System.Runtime.CompilerServices.CallerFilePath] string source="")
    {
        var app=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!,"..","..","src","PlanetaryExpeditions"));
        var renderer=File.ReadAllText(Path.Combine(app,"VulkanRenderer.cs"));
        var compute=File.ReadAllText(Path.Combine(app,"Rendering","RockIndirectGpu.cs"));
        var soil=File.ReadAllText(Path.Combine(app,"VulkanRenderer.LocalSoil.cs"));
        int At(string s,string token)=>s.IndexOf(token,StringComparison.Ordinal);
        bool Before(string s,string a,string b)=>At(s,a)>=0&&At(s,b)>At(s,a);
        check("stacked HDR keeps original label-in-rock refusal before splitting labels",
            Before(renderer,"RockIndirectPlan.Create(stageMesh,rockIndirect.Capacity)","HdrComposite.SeparateLabels(stageMesh)")&&
            renderer.Contains("rockIndirectPlan=nextIndirectPlan;"),"same ordered world ranges");
        check("stacked cache remains graphics-only, compute pipeline separate",
            Before(renderer,"InitializePipelineCache();","InitializeHdrComposite();")&&
            renderer.Contains("device.CreateGraphicsPipelines(")&&renderer.Contains("pipelineCache,")&&
            compute.Contains("CreateComputePipeline(default,")&&
            Before(renderer,"rockIndirect?.Dispose();","DisposePipelineCache();"),"cache lifetime and graphics timing unchanged");
        check("stacked indirect commands stay in world color, not shadows or post-HDR HUD",
            Before(renderer,"rockIndirect!.Record(cb,slot);","DrawMeshes(cb, push);")&&
            Before(renderer,"DrawMeshes(cb, push);","DrawMeshes(cb, push, sceneColor: true);")&&
            Before(renderer,"DrawMeshes(cb, push, sceneColor: true);","BeginHdrDisplay(cb,slot,imageIndex,push);")&&
            renderer.Contains("else if(sceneColor&&ReferenceEquals(part,mesh)&&TryDrawRockIndirect(cb,part))")&&
            soil.Contains("else if(!TryDrawRockIndirect(cb,terrain))Draw(cb,terrain);"),"ordinary and textured world color only");
        check("stacked OFF skips compute queue probe",
            Before(renderer,"if(rockMode!=RockIndirectPlan.Mode.Off&&supported.MultiDrawIndirect)","physical.GetQueueFamilyProperties_Write(queueFamilies)")&&
            renderer.Contains("MultiDrawIndirect=indirectSupported"),"no optional compute allocation or device feature when off");
    }
    public static void Run(Action<string,bool,string> check,string landing)
    {
        foreach(var key in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(k=>k.StartsWith("PLANETARY_",StringComparison.Ordinal)).ToArray())Environment.SetEnvironmentVariable(key,null);
        foreach(var key in new[]{"PLANETARY_RELIEF_PEBBLES","PLANETARY_LOCAL_SOIL","PLANETARY_PEBBLE_BLOCKS","PLANETARY_PEBBLE_LOD"})Environment.SetEnvironmentVariable(key,"1");
        Environment.SetEnvironmentVariable("PLANETARY_PEBBLE_SHAPES","families");
        var stage=TerrainTile.Load(landing).GroundLevelStage();var mesh=stage.BuildMesh(new LandingMarker(0,0));
        var ranges=mesh.Lod??throw new InvalidDataException("expected actual LodStone ranges");
        var plan=RockIndirectPlan.Create(mesh,RockIndirectPlan.MaxGroups)??throw new InvalidDataException("no compatible plan");
        var saved=new RockIndirectPlan.Entry[plan.MaximumGroups];long geometryProof=0;int culled=0,poses=0,maxGroups=0;
        var lod=PebbleLod.For(mesh)!;
        check("rock indirect disabled by unset/off and only opt-in modes accepted",
            RockIndirectPlan.Parse(null)==RockIndirectPlan.Mode.Off&&RockIndirectPlan.Parse("off")==RockIndirectPlan.Mode.Off&&RockIndirectPlan.Parse("1")==RockIndirectPlan.Mode.On&&RockIndirectPlan.Parse("verify")==RockIndirectPlan.Mode.Verify,"");
        bool invalid=false;try{RockIndirectPlan.Parse("anything");}catch(InvalidDataException){invalid=true;}check("invalid indirect mode refused",invalid,"");
        check("nonindexed command/entry/push native sizes",Marshal.SizeOf<RockIndirectPlan.Command>()==16&&Marshal.SizeOf<RockIndirectPlan.Entry>()==48&&Marshal.SizeOf<RockIndirectPlan.Push>()==112&&
            new[]{nameof(RockIndirectPlan.Command.VertexCount),nameof(RockIndirectPlan.Command.InstanceCount),nameof(RockIndirectPlan.Command.FirstVertex),nameof(RockIndirectPlan.Command.FirstInstance)}
                .Select(n=>Marshal.OffsetOf<RockIndirectPlan.Command>(n).ToInt32()).SequenceEqual(new[]{0,4,8,12}),"");
        check("capacity and mismatched level array fail closed",RockIndirectPlan.Create(mesh,1) is null&&plan.Fill([0],saved)==0&&plan.Fill(lod.Chosen,new RockIndirectPlan.Entry[1])==0,"");
        check("uint32 Vulkan draw count capped without signed overflow",RockIndirectPlan.Capacity(-1)==RockIndirectPlan.MaxGroups&&RockIndirectPlan.Capacity(1)==1&&RockIndirectPlan.Capacity(0)==0,"");
        check("degenerate camera goes direct",!RockIndirectPlan.TryPush(default,1,out _),"");
        var builder=mesh.Vertices.ToBuilder();int first=ranges.Stones[0].Coarse.First;builder[first]=builder[first] with{Normal=Vector3.Zero};
        check("screen-space label inside rock range refuses culling plan",RockIndirectPlan.Create(new StageMesh(builder.ToImmutable(),ranges),RockIndirectPlan.MaxGroups) is null,"");
        var projection=Matrix4x4.CreatePerspectiveFieldOfView(stage.FieldOfView,1280f/720,.1f,stage.ViewDistance);projection.M22=-projection.M22;
        // View directions vary from forward to behind and the eye moves through the optional nearby blocks at native height.
        for(int i=0;i<128;i++)
        {
            float yaw=i*MathF.Tau/64;float r=i<64?2:7;
            var eye=stage.Eye+new Vector3(MathF.Cos(yaw)*r,0,MathF.Sin(yaw)*r);
            if(stage.Ground?.Invoke(eye.X,-eye.Z) is float h)eye.Y=h+2;
            var direction=Vector3.TransformNormal(Vector3.Normalize(stage.Target-stage.Eye),Matrix4x4.CreateRotationY(yaw));
            var vp=Matrix4x4.CreateLookTo(eye,direction,Vector3.UnitY)*projection;
            lod.Update(vp,720);VerifyRanges(lod,vp);
        }
        // Also cover every fixed level, including every rock refined at once.
        for(int level=1;level<=ranges.Stones[0].Finer.Length;level++)
        {
            var fixedLod=PebbleLod.For(new StageMesh(mesh.Vertices,ranges with{FixedLevel=level}))!;
            var vp=Matrix4x4.CreateLookTo(stage.Eye,Vector3.Normalize(stage.Target-stage.Eye),Vector3.UnitY)*projection;
            VerifyRanges(fixedLod,vp);
        }
        check("all indirect slots expand to the identical ordered original draws, before culling",poses==128+ranges.Stones[0].Finer.Length,$"{poses} poses, {ranges.Stones.Length} stones, maximum {maxGroups} slots");
        check("only app-generated rock ranges can disappear; real vertices all outside a common clip plane",culled>0&&geometryProof>0,$"{culled} discarded rock slots, {geometryProof} tested vertices, zero false negatives; gaps unconditional");

        void VerifyRanges(PebbleLod active,Matrix4x4 vp)
        {
            int n=plan.Fill(active.Chosen,saved);if(n<=0||!RockIndirectPlan.TryPush(vp,n,out var push))throw new InvalidDataException("valid pose refused");
            maxGroups=Math.Max(maxGroups,n);poses++;
            var split=saved.Take(n).Select(e=>new VertexRange((int)e.First,(int)e.Count));
            if(!Coalesced(split).SequenceEqual(Coalesced(active.Draws)))throw new InvalidDataException("indirect range order/coverage differs from original LOD draws");
            for(int i=0;i<n;i++)
            {
                var e=saved[i];bool visible=RockIndirectPlan.Visible(e,push);
                var cmd=RockIndirectPlan.Draw(e,visible);
                if(cmd.VertexCount!=e.Count||cmd.FirstVertex!=e.First||cmd.FirstInstance!=0||cmd.InstanceCount!=(visible?1u:0u))throw new InvalidDataException("invalid command");
                if(e.Cullable==0&&!visible)throw new InvalidDataException("unconditional gap culled");
                if(visible)continue;
                culled++;int mask=63;
                foreach(var v in mesh.Vertices.AsSpan((int)e.First,(int)e.Count)){mask&=Outside(v.Position,vp);geometryProof++;}
                if(mask==0)throw new InvalidDataException("false-negative actual geometry, no separating clip plane");
            }
        }
        static IEnumerable<VertexRange> Coalesced(IEnumerable<VertexRange> x)
        {
            VertexRange? pending=null;
            foreach(var next in x)
            {
                if(pending is {} p&&p.First+p.Count==next.First)pending=new(p.First,p.Count+next.Count);
                else{if(pending is {} last)yield return last;pending=next;}
            }
            if(pending is {} final)yield return final;
        }
        static int Outside(Vector3 v,Matrix4x4 m)
        {
            double x=(double)v.X*m.M11+(double)v.Y*m.M21+(double)v.Z*m.M31+m.M41;
            double y=(double)v.X*m.M12+(double)v.Y*m.M22+(double)v.Z*m.M32+m.M42;
            double z=(double)v.X*m.M13+(double)v.Y*m.M23+(double)v.Z*m.M33+m.M43;
            double w=(double)v.X*m.M14+(double)v.Y*m.M24+(double)v.Z*m.M34+m.M44;
            int mask=0;if(w+x<0)mask|=1;if(w-x<0)mask|=2;if(w+y<0)mask|=4;if(w-y<0)mask|=8;if(z<0)mask|=16;if(w-z<0)mask|=32;return mask;
        }
    }
}

using System.Numerics;
using PlanetaryExpeditions;

internal static class MoonSurfaceCheck
{
    public static void Run(string shapes,Action<string,bool,string> check)
    {
        foreach(var (moon,id,style) in new[]{
            (MoonDestinationPilot.Destination.Phobos,401u,RegolithStyle.Phobos),
            (MoonDestinationPilot.Destination.Deimos,402u,RegolithStyle.Deimos)})
        {
            var shape=MoonShape.Load(shapes,(int)id);
            var before=new MoonRegolith(style,id);
            var after=new MoonRegolith(style,id,true);
            var survey=id==402?MoonSurveyShading.Deimos:MoonSurveyShading.Phobos;
            var g0=new MoonGround(shape,id,before,surveyShading:survey);
            var g1=new MoonGround(shape,id,after,surveyShading:survey,surfaceStyle:true);
            var a=MoonGroundCheck.Mesh(g0);var b=MoonGroundCheck.Mesh(g1);
            var equal=a.Count==b.Count;
            var changed=0;double avg=0;double warm=0;
            for(var i=0;i<a.Count&&i<b.Count;i++)
            {
                equal&=a[i].Position==b[i].Position&&a[i].Normal==b[i].Normal;
                if(a[i].Color!=b[i].Color)changed++;
                avg+=b[i].Color.X+b[i].Color.Y+b[i].Color.Z;
                warm+=b[i].Color.X-b[i].Color.Z;
            }
            check($"{moon} style preserves every ground position and normal",equal && changed==a.Count,$"{a.Count/3} triangles, {changed} altered colour vertices");
            check($"{moon} warm dark illustrative palette",avg/(3*b.Count)<.16&&warm/b.Count>.015,$"mean RGB scalar {avg/(3*b.Count):F4}, R minus B {warm/b.Count:F4}");
            var same=true;for(int e=-96;e<96;e+=3)for(int n=-96;n<96;n+=3)same&=g0.Height(e+.125f,n+.375f)==g1.Height(e+.125f,n+.375f);
            check($"{moon} footing, synthetic craters remain exact",same&&before.Craters.SequenceEqual(after.Craters),"4096 subcell samples");
            var oldBlocks=new List<Vertex>();var newBlocks=new List<Vertex>();
            var old=before.AddBlocks(oldBlocks,g0.Height);
            var blocks=after.AddBlocks(newBlocks,g1.Height);
            MoonRegolithCheck.Blocks($"{moon} new style",newBlocks,blocks,g1,style with {Blocks=style.Blocks+(id==402?160:450)},check);
            var replay=new List<Vertex>();after.AddBlocks(replay,g1.Height);
            var eye=new Vector3(0,g0.Height(0,0)!.Value+WalkCamera.EyeHeight,0);
            var (rise,level)=MathF.SinCos(float.DegreesToRadians(12));
            var forward=new Vector3(0,rise,-level);
            var up=Vector3.Cross(Vector3.UnitX,forward);
            var half=MathF.Tan(MathF.PI/6);
            var focal=720/(2*half);
            int visible=0;int small=0;int axisFaces=0;int triangles=0;
            foreach(var block in blocks)
            {
                if(block.Width<.15f)small++;
                var points=newBlocks.GetRange(block.First,block.Count);
                var center=points.Select(v=>v.Position).Aggregate(Vector3.Zero,(x,y)=>x+y)/points.Count;
                var ray=center-eye;var depth=Vector3.Dot(ray,forward);
                if(block.Width<.15f&&depth>0&&MathF.Abs(ray.X)<depth*half*16/9&&MathF.Abs(Vector3.Dot(ray,up))<depth*half&&block.Width*focal/depth>=2)visible++;
                for(int i=0;i<points.Count;i+=3)
                {
                    var n=points[i].Normal;triangles++;
                    if(MathF.Abs(n.Y)>.995f||MathF.Abs(n.Y)<.005f)axisFaces++;
                }
            }
            check($"{moon} gravel resolvable in 720p arrival frustum",small>20&&visible>5,$"{small} fragments 4.5-14 cm, {visible} centers nominal >=2 px (not visibility)");
            check($"{moon} bounded deterministic irregular rocks",replay.SequenceEqual(newBlocks)&&triangles<100_000&&blocks.Count>old.Count,$"{old.Count}->{blocks.Count} rocks, {triangles} cosmetic triangles, flat/horizontal normals {axisFaces/(float)triangles:F3}");
            var sampleA=MoonSurfaceStyle.Ground(id==402,id,3.2f,4.1f,Vector3.UnitY,true);
            var sampleB=MoonSurfaceStyle.Ground(id==402,id,3.2f,4.1f,Vector3.UnitZ,true);
            check($"{moon} slope-controlled material mix varies without painted shadows",sampleA.X>sampleB.X&&sampleB.X>0,$"{sampleA.X:F4} / {sampleB.X:F4}");
        }
    }
}

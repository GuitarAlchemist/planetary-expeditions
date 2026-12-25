using System.Numerics;
using PlanetaryExpeditions;

internal static class WheelPortraitCheck
{
    public static void Run(string[] args,RealText text,Action<bool,string> check)
    {
        if(args.Length==0)return;
        if(args.Length!=3)throw new ArgumentException("Use <robot asset cache> <measured moon cache> <output PNG>.");
        Vertex[] Read(string name)
        {
            using var r=new BinaryReader(File.OpenRead(Path.Combine(args[0],name+".f32")));
            Vector3 Vec()=>new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var data=new Vertex[r.BaseStream.Length/(9*sizeof(float))];
            for(var i=0;i<data.Length;i++)data[i]=new(Vec(),Vec(),Vec());
            return data;
        }
        var rover=Read("perseverance-body").Concat(Read("perseverance-wheels")).ToArray();
        var heli=new[]{"ingenuity-body","ingenuity-leg_01","ingenuity-leg_02","ingenuity-leg_03","ingenuity-leg_04","ingenuity-rotors_01","ingenuity-rotors_02"}.SelectMany(Read).ToArray();
        var icons=new Dictionary<ExploreAction,ExploreThumbnail>
        {
            [ExploreAction.Drone]=ExploreThumbnail.Robot(heli),
            [ExploreAction.Rover]=ExploreThumbnail.Robot(rover),
            [ExploreAction.Phobos]=ExploreThumbnail.Moon(MoonShape.Load(args[1],401)),
            [ExploreAction.Deimos]=ExploreThumbnail.Moon(MoonShape.Load(args[1],402)),
        };
        foreach(var (action,icon) in icons)
        {
            var p=icon.Pixels.ToArray();
            check(p.Count(v=>v!=0)>300&&p.Count(v=>v==0)>300&&p.Where(v=>v!=0).Distinct().Count()>8,$"actual {ExploreLabels.Name(action)} model has silhouette and shaded details ({p.Count(v=>v!=0)} covered samples)");
            check(text.Layout(text.Translate(ExploreLabels.Name(action)),15).Missing==0,$"proper {ExploreLabels.Name(action)} glyphs available");
        }
        check(icons[ExploreAction.Drone].Pixels.SequenceEqual(ExploreThumbnail.Robot(heli).Pixels),"actual mesh portrait deterministic");
        check(icons.Values.Select(icon=>string.Join(",",icon.Pixels.ToArray().Select(v=>v==0?0:1))).Distinct().Count()==4,"four models have distinct silhouettes");
        var actions=ExploreLabels.JezeroChoices(true,true,true,true);
        foreach(var (w,h) in new[]{(1280,720),(540,320),(600,800)})
        {
            var mesh=ExploreOverlay.Build(w,h,actions,actions.IndexOf(ExploreAction.Rover),icons);
            var center=new Vector2(w*.5f,h*.5f);
            check(mesh.All(v=>v.Normal==Vector3.Zero&&Vector2.Distance(new(v.Position.X,v.Position.Y),center)<=ExploreRing.For(w,h).Outer+1),$"named wheel with models fits at {w}x{h}");
            check(mesh.SequenceEqual(ExploreOverlay.Build(w,h,actions,actions.IndexOf(ExploreAction.Rover),icons)),$"wheel with portraits replays exactly at {w}x{h}");
        }
        const int width=1280,height=720;
        var wheel=ExploreOverlay.Build(width,height,actions,actions.IndexOf(ExploreAction.Rover),icons);
        var bytes=new byte[width*height*4];
        var covered=new bool[width*height];
        for(var i=0;i<covered.Length;i++){bytes[4*i]=17;bytes[4*i+1]=24;bytes[4*i+2]=32;bytes[4*i+3]=255;}
        static byte Srgb(float x)=> (byte)MathF.Round(Math.Clamp(x<=.0031308f?12.92f*x:1.055f*MathF.Pow(x,1/2.4f)-.055f,0,1)*255);
        static float Edge(Vector3 a,Vector3 b,float x,float y)=>(b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);
        for(var i=0;i<wheel.Length;i+=3)
        {
            var a=wheel[i].Position;var b=wheel[i+1].Position;var c=wheel[i+2].Position;var area=Edge(a,b,c.X,c.Y);
            if(MathF.Abs(area)<1e-7f)continue;
            var color=wheel[i].Color;
            var bgr=new[]{Srgb(color.Z),Srgb(color.Y),Srgb(color.X)};
            for(int y=Math.Clamp((int)MathF.Floor(MathF.Min(a.Y,MathF.Min(b.Y,c.Y))),0,height-1);y<=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.Y,MathF.Max(b.Y,c.Y))),0,height-1);y++)
            for(int x=Math.Clamp((int)MathF.Floor(MathF.Min(a.X,MathF.Min(b.X,c.X))),0,width-1);x<=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.X,MathF.Max(b.X,c.X))),0,width-1);x++)
            {
                var at=y*width+x;if(covered[at])continue;
                float u=Edge(b,c,x+.5f,y+.5f)/area,v=Edge(c,a,x+.5f,y+.5f)/area;
                if(u<0||v<0||1-u-v<0)continue;
                covered[at]=true;for(var k=0;k<3;k++)bytes[4*at+k]=bgr[k];
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
        Png.Save(args[2],bytes,width,height);
        Console.WriteLine($"CPU wheel preview {args[2]} ({wheel.Length} vertices)");
    }
}

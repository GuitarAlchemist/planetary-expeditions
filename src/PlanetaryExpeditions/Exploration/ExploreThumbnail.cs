using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Small static 3D portrait rasterized once from the scene's own model (not an invented icon).</summary>
internal sealed class ExploreThumbnail
{
    public const int Width=80, Height=52;
    private readonly uint[] pixels; // 0 transparent, otherwise opaque 0xffRRGGBB, linear-light quantized
    internal ReadOnlySpan<uint> Pixels=>pixels;
    private ExploreThumbnail(uint[] pixels)=>this.pixels=pixels;

    public static ExploreThumbnail Robot(IEnumerable<Vertex> triangles)=>Raster(triangles,Vector3.Normalize(new(.72f,.48f,.76f)));
    public static ExploreThumbnail Moon(MoonShape shape)
    {
        // NAIF +Z is north. Keep the actual measured silhouette and surface, rotating axes for this portrait.
        var corners=shape.Corners.Select(v=>new Vector3(v.X,v.Z,-v.Y)).ToArray();
        IEnumerable<Vertex> Faces()
        {
            for(var i=0;i<shape.Triangles.Length;i+=3)
            {
                var a=corners[shape.Triangles[i]];
                var b=corners[shape.Triangles[i+1]];
                var c=corners[shape.Triangles[i+2]];
                var n=Vector3.Cross(b-a,c-a);
                n=n.LengthSquared()>1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
                if(Vector3.Dot(n,a+b+c)<0)n=-n;
                var grey=new Vector3(.42f,.38f,.33f);
                yield return new(a,n,grey);yield return new(b,n,grey);yield return new(c,n,grey);
            }
        }
        return Raster(Faces(),Vector3.Normalize(new(.52f,.28f,1f)));
    }

    private static ExploreThumbnail Raster(IEnumerable<Vertex> source,Vector3 viewing)
    {
        var right=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,viewing));
        var up=Vector3.Cross(viewing,right);
        var verts=source.ToArray();
        if(verts.Length==0 || verts.Length%3!=0)throw new InvalidDataException("Thumbnail needs real triangles.");
        Vector3 Project(Vector3 p)=>new(Vector3.Dot(p,right),-Vector3.Dot(p,up),Vector3.Dot(p,viewing));
        var projected=verts.Select(v=>Project(v.Position)).ToArray();
        var min=new Vector2(projected.Min(v=>v.X),projected.Min(v=>v.Y));
        var max=new Vector2(projected.Max(v=>v.X),projected.Max(v=>v.Y));
        var span=max-min;
        if(!float.IsFinite(span.LengthSquared()) || span.X<=0 || span.Y<=0)throw new InvalidDataException("Empty thumbnail silhouette.");
        var scale=MathF.Min((Width-4)/span.X,(Height-4)/span.Y);
        var origin=new Vector2(Width*.5f,Height*.5f)-(min+max)*(.5f*scale);
        for(var i=0;i<projected.Length;i++)
            projected[i]=new(projected[i].X*scale+origin.X,projected[i].Y*scale+origin.Y,projected[i].Z);
        var light=Vector3.Normalize(viewing+up*.85f-right*.7f);
        var zbuffer=Enumerable.Repeat(float.NegativeInfinity,Width*Height).ToArray();
        var rgba=new uint[Width*Height];
        static float Edge(Vector3 a,Vector3 b,float x,float y)=>(b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);
        static uint Pack(Vector3 c)
        {
            // Moderate quantization makes adjacent samples coalesce into inexpensive unlit runs.
            uint Q(float x)=>(uint)Math.Clamp((int)MathF.Round(x*31),0,31)*255/31;
            return 0xff000000u|(Q(c.X)<<16)|(Q(c.Y)<<8)|Q(c.Z);
        }
        for(var i=0;i<verts.Length;i+=3)
        {
            var a=projected[i];var b=projected[i+1];var c=projected[i+2];
            var area=Edge(a,b,c.X,c.Y);
            if(MathF.Abs(area)<1e-7f)continue;
            int x0=Math.Clamp((int)MathF.Floor(MathF.Min(a.X,MathF.Min(b.X,c.X))),0,Width-1);
            int x1=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.X,MathF.Max(b.X,c.X))),0,Width-1);
            int y0=Math.Clamp((int)MathF.Floor(MathF.Min(a.Y,MathF.Min(b.Y,c.Y))),0,Height-1);
            int y1=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.Y,MathF.Max(b.Y,c.Y))),0,Height-1);
            for(var y=y0;y<=y1;y++)
            for(var x=x0;x<=x1;x++)
            {
                float w0=Edge(b,c,x+.5f,y+.5f)/area,w1=Edge(c,a,x+.5f,y+.5f)/area,w2=1-w0-w1;
                if(w0<0||w1<0||w2<0)continue;
                float z=w0*a.Z+w1*b.Z+w2*c.Z;int at=y*Width+x;
                if(z<=zbuffer[at])continue;
                var normal=verts[i].Normal*w0+verts[i+1].Normal*w1+verts[i+2].Normal*w2;
                normal=normal.LengthSquared()>1e-10f?Vector3.Normalize(normal):viewing;
                var baseColor=verts[i].Color*w0+verts[i+1].Color*w1+verts[i+2].Color*w2;
                // A small neutral floor ensures dark components (wheels, blades) silhouette on lacquer.
                var color=Vector3.Clamp((baseColor*.88f+new Vector3(.055f))*(.50f+.70f*MathF.Max(0,Vector3.Dot(normal,light))),Vector3.Zero,Vector3.One);
                zbuffer[at]=z;rgba[at]=Pack(color);
            }
        }
        if(rgba.All(v=>v==0))throw new InvalidDataException("No model fragments in thumbnail.");
        return new(rgba);
    }

    public void Add(List<Vertex> mesh,Vector2 center,float width)
    {
        var pixel=width/Width;
        var top=center-new Vector2(Width,Height)*(pixel*.5f);
        static Vertex V(Vector2 p,Vector3 c)=>new(new Vector3(p,0),Vector3.Zero,c);
        for(var y=0;y<Height;y++)
        for(var x=0;x<Width;)
        {
            var packed=pixels[y*Width+x];
            var end=x+1;
            while(end<Width&&pixels[y*Width+end]==packed)end++;
            if(packed!=0)
            {
                Vector3 c=new((packed>>16&255)/255f,(packed>>8&255)/255f,(packed&255)/255f);
                var a=top+new Vector2(x,y)*pixel;
                var b=top+new Vector2(end,y+1)*pixel;
                Geometry.AddQuad(mesh,V(a,c),V(new(b.X,a.Y),c),V(b,c),V(new(a.X,b.Y),c));
            }
            x=end;
        }
    }
}

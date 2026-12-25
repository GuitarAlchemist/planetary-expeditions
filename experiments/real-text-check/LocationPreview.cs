using System.Numerics;
using PlanetaryExpeditions;

// CPU diagram of the actual unlit HUD vertices over a plain background. Not Vulkan pixels.
internal static class LocationPreview
{
    public static void Write(string path,Vertex[] vertices,int width,int height)
    {
        if(File.Exists(path))throw new IOException("Location preview already exists.");
        var pixels=new byte[checked(width*height*4)];
        for(int i=0;i<pixels.Length;i+=4){pixels[i]=35;pixels[i+1]=28;pixels[i+2]=25;pixels[i+3]=255;}
        byte Channel(float linear)=> (byte)Math.Clamp(MathF.Round(255*(linear<=.0031308f?12.92f*linear:1.055f*MathF.Pow(linear,1/2.4f)-.055f)),0,255);
        static float Edge(Vector3 a,Vector3 b,float x,float y)=>(b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);
        // The renderer uses depth-less comparison and submits text before the panels;
        // paint backwards for this flat CPU visual witness.
        for(int i=vertices.Length-3;i>=0;i-=3)
        {
            var (a,b,c)=(vertices[i].Position,vertices[i+1].Position,vertices[i+2].Position);
            var signed=Edge(a,b,c.X,c.Y);
            if(signed==0)continue;
            var sign=MathF.Sign(signed);
            int x0=Math.Clamp((int)MathF.Floor(MathF.Min(a.X,MathF.Min(b.X,c.X))),0,width-1),x1=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.X,MathF.Max(b.X,c.X))),0,width-1);
            int y0=Math.Clamp((int)MathF.Floor(MathF.Min(a.Y,MathF.Min(b.Y,c.Y))),0,height-1),y1=Math.Clamp((int)MathF.Ceiling(MathF.Max(a.Y,MathF.Max(b.Y,c.Y))),0,height-1);
            var color=vertices[i].Color;
            byte r=Channel(color.X),g=Channel(color.Y),bl=Channel(color.Z);
            var second=vertices[i+1].Color;var third=vertices[i+2].Color;
            bool gradient=color!=second||color!=third;
            for(int y=y0;y<=y1;y++)
                for(int x=x0;x<=x1;x++)
                {
                    var px=x+.5f;var py=y+.5f;
                    if(sign*Edge(a,b,px,py)<0||sign*Edge(b,c,px,py)<0||sign*Edge(c,a,px,py)<0)continue;
                    if(gradient)
                    {
                        var weighted=(color*Edge(b,c,px,py)+second*Edge(c,a,px,py)+third*Edge(a,b,px,py))/signed;
                        r=Channel(weighted.X);g=Channel(weighted.Y);bl=Channel(weighted.Z);
                    }
                    var offset=(y*width+x)*4;
                    pixels[offset]=bl;pixels[offset+1]=g;pixels[offset+2]=r;
                }
        }
        Png.Save(path,pixels,width,height);
    }
}

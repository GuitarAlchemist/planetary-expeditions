using System.Numerics;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

internal static class SpaceSky
{
    internal const string MarsVariable="PLANETARY_MARS_DISC";
    internal const string StarsVariable="PLANETARY_SPACE_STARS";
    internal static bool MarsEnabled=>Environment.GetEnvironmentVariable(MarsVariable)=="1";
    internal static string? StarsPath=>Environment.GetEnvironmentVariable(StarsVariable);
    internal static Vector3 MarsDirection=>new(0,MathF.Sin(22*MathF.PI/180),-MathF.Cos(22*MathF.PI/180));
    internal static float Radius(MoonDestinationPilot.Destination moon)=>(float)Math.Sin(MoonDestinationPilot.AngularDiameterDegrees(moon)*Math.PI/360);

    internal static Vertex[] Vertices()
    {
        var result=new List<Vertex>(12);
        foreach(var moon in new[]{MoonDestinationPilot.Destination.Phobos,MoonDestinationPilot.Destination.Deimos})
        {
            var radius=new Vector3(Radius(moon),0,0);
            Vertex V(float x,float y)=>new(new(x,y,0),radius,MarsDirection);
            result.AddRange([V(-1,-1),V(1,-1),V(1,1),V(-1,-1),V(1,1),V(-1,1)]);
        }
        return result.ToArray();
    }
}

internal static class SpaceTexture
{
    internal const int StarWidth=4096,StarHeight=2048;
    internal const string StarDigest="0CB9980F6F3F17BBE491C5045C56F01CB7DC2F6F1F867748FD3D8CD16407AE5B";
    internal static byte[] StarMips(string path)
    {
        if(new FileInfo(path).Length!=StarWidth*StarHeight*3)throw new InvalidDataException("Wrong Deep Star Maps 2020 RGB size");
        var rgb=File.ReadAllBytes(path);
        if(Convert.ToHexString(SHA256.HashData(rgb))!=StarDigest)throw new InvalidDataException("Deep Star Maps 2020 checksum mismatch");
        var rgba=new byte[StarWidth*StarHeight*4];
        for(int i=0,j=0;i<rgb.Length;i+=3,j+=4)
        {
            rgba[j]=rgb[i];rgba[j+1]=rgb[i+1];rgba[j+2]=rgb[i+2];rgba[j+3]=255;
        }
        return MipRgba(rgba,StarWidth,StarHeight);
    }

    // Original level 0 is exact; each lower level averages decoded linear light, then re-encodes sRGB.
    // The final 2x1 and 1x1 levels remain valid for rectangular 2:1 maps.
    internal static byte[] MipRgba(byte[] rgba,int width,int height)
    {
        if(width<=0||height<=0||(width&(width-1))!=0||(height&(height-1))!=0||rgba.Length!=checked(width*height*4))
            throw new InvalidDataException("Invalid power-of-two sky texture");
        int total=0;
        for(int w=width,h=height;;w=Math.Max(1,w/2),h=Math.Max(1,h/2))
        {
            total=checked(total+w*h*4);
            if(w==1&&h==1)break;
        }
        var result=new byte[total];rgba.CopyTo(result,0);
        int src=0,dst=rgba.Length;
        for(int w=width,h=height;w>1||h>1;)
        {
            int nw=Math.Max(1,w/2),nh=Math.Max(1,h/2);
            for(int y=0;y<nh;y++)for(int x=0;x<nw;x++)
            {
                int a=src+(Math.Min(h-1,y*2)*w+Math.Min(w-1,x*2))*4;
                int b=src+(Math.Min(h-1,y*2)*w+Math.Min(w-1,x*2+1))*4;
                int c=src+(Math.Min(h-1,y*2+1)*w+Math.Min(w-1,x*2))*4;
                int d=src+(Math.Min(h-1,y*2+1)*w+Math.Min(w-1,x*2+1))*4;
                int o=dst+(y*nw+x)*4;
                for(int k=0;k<3;k++)result[o+k]=Encode((Linear[result[a+k]]+Linear[result[b+k]]+Linear[result[c+k]]+Linear[result[d+k]])*.25f);
                result[o+3]=255;
            }
            src=dst;dst+=nw*nh*4;w=nw;h=nh;
        }
        return result;
    }
    private static readonly float[] Linear=Enumerable.Range(0,256).Select(i=>{float x=i/255f;return x<=.04045f?x/12.92f:MathF.Pow((x+.055f)/1.055f,2.4f);}).ToArray();
    private static byte Encode(float x)
    {
        // nearest encoded channel, no additional exposure change, no per-pixel power on the 4K mip chain.
        int i=Array.BinarySearch(Linear,x);
        if(i>=0)return (byte)i;
        i=~i;
        if(i==0)return 0;if(i>=256)return 255;
        return (byte)(x-Linear[i-1]<=Linear[i]-x?i-1:i);
    }
}

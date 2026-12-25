using System.Numerics;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>NASA Viking/USGS global image, decoded to linear color for display, not geo-registered.</summary>
internal sealed class MarsGlobeTexture
{
    internal const int Width=1024, Height=512;
    private const string Digest="D3656989ABDA6827D3172EF5EAF3A6594898C0C1E3F18CF7A6C04444E5B2EA29";

    private readonly byte[] pixels;
    private MarsGlobeTexture(byte[] source)=>pixels=source;

    internal byte[] DisplayMips()=>SpaceTexture.MipRgba(pixels,Width,Height);

    public static MarsGlobeTexture? FromEnvironment()
    {
        var path=Environment.GetEnvironmentVariable("PLANETARY_MARS_TEXTURE");
        if(string.IsNullOrWhiteSpace(path))return null;
        if(new FileInfo(path).Length!=Width*Height*4)throw new InvalidDataException("Wrong Mars texture size.");
        byte[] data=File.ReadAllBytes(path);
        if(!Convert.ToHexString(SHA256.HashData(data)).Equals(Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Mars Viking texture checksum mismatch.");
        return new MarsGlobeTexture(data);
    }

    public Vector3 Sample(Vector3 normal)
    {
        const float DisplayLongitudeOffset=.35f; // visual demo; not a timestamp or geographic calibration
        float u=MathF.Atan2(normal.Z,normal.X)/MathF.Tau+DisplayLongitudeOffset;
        float v=.5f-MathF.Asin(Math.Clamp(normal.Y,-1f,1f))/MathF.PI;
        float ix=(u-MathF.Floor(u))*Width-.5f,iy=v*Height-.5f;
        int x=(int)MathF.Floor(ix),y=(int)MathF.Floor(iy);
        float tx=ix-x,ty=iy-y;
        return Vector3.Lerp(Vector3.Lerp(Read(x,y),Read(x+1,y),tx),
            Vector3.Lerp(Read(x,y+1),Read(x+1,y+1),tx),ty);
    }

    private Vector3 Read(int x,int y)
    {
        int i=(Math.Clamp(y,0,Height-1)*Width+((x+Width)%Width))*4;
        return new(Linear[pixels[i]],Linear[pixels[i+1]],Linear[pixels[i+2]]);
    }

    private static readonly float[] Linear=Enumerable.Range(0,256).Select(i=>
    {
        float s=i/255f;
        return s<=.04045f?s/12.92f:MathF.Pow((s+.055f)/1.055f,2.4f);
    }).ToArray();
}

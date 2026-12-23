using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Static antialiased text baked from the already installed Segoe UI font.
/// Runs are opaque inside the small HUD plate: no full-screen overlay, new font library, or new shader.
/// </summary>
internal static class RobotHud
{
    public static string FlightState(DroneFlight flight) => FlightState(flight,flight.Onboard);

    public static string FlightState(DroneFlight flight, bool onboard)
    {
        if (!flight.Active) return "parked";
        if (flight.Mode==DroneFlight.FlightMode.Landing) return "landing";
        var view=onboard ? "onboard" : "chase";
        return view+(flight.Mode==DroneFlight.FlightMode.Manual?"-manual":"-survey");
    }

    public static Vertex[] Load(string assets, string state)
    {
        var file=Path.Combine(assets,"hud",state+".rle");
        if(!File.Exists(file))return [];
        const int BytesPerRun=9;
        const int Left=18, Top=16;
        var bytes=new FileInfo(file).Length;
        if(bytes<=0||bytes>220_000||bytes%BytesPerRun!=0)throw new InvalidDataException("Invalid HUD run payload.");
        using var read = new BinaryReader(File.OpenRead(file));
        var vertices=new List<Vertex>((int)bytes/BytesPerRun*6);
        static float Decode(byte value)
        {
            var s=value/255f;
            return s<=.04045f ? s/12.92f : MathF.Pow((s+.055f)/1.055f,2.4f);
        }
        while(read.BaseStream.Position<bytes)
        {
            int x=read.ReadUInt16(), y=read.ReadUInt16(), width=read.ReadUInt16();
            var color=new Vector3(Decode(read.ReadByte()),Decode(read.ReadByte()),Decode(read.ReadByte()));
            if(x+width>400||y>=105||width==0)throw new InvalidDataException("HUD run outside its plate.");
            float x0=Left+x,x1=x0+width,y0=Top+y,y1=y0+1;
            var a=new Vertex(new(x0,y0,0),Vector3.Zero,color);
            var b=new Vertex(new(x1,y0,0),Vector3.Zero,color);
            var c=new Vertex(new(x1,y1,0),Vector3.Zero,color);
            var d=new Vertex(new(x0,y1,0),Vector3.Zero,color);
            vertices.Add(a);vertices.Add(b);vertices.Add(c);
            vertices.Add(a);vertices.Add(c);vertices.Add(d);
        }
        return [..vertices];
    }
}

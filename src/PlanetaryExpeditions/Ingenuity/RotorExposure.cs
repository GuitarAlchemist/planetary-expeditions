using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Opt-in, local rotor exposure study. Bakes a centered, finite-shutter average of the projected blade silhouettes.
/// This is an illustrative finite-exposure proxy, not a physical camera or a replacement for the sharp shadow mesh.</summary>
internal static class RotorExposure
{
    private const float HubRadius = .105f;
    private const int RadialIntervals = 40, AzimuthSamples = 360;
    public const double ShutterSeconds = 1.0 / 240;
    public static double ExposureDegrees(double rpm) => rpm * 360 / 60 * ShutterSeconds;
    // Odd count centers the quadrature on the displayed phase; one-degree azimuth sampling.
    private static int ShutterSamples(double rpm) => Math.Clamp(2 * (int)Math.Round((ExposureDegrees(rpm) - 1) / 2) + 1, 1, AzimuthSamples - 1);
    internal const string StableFlag="PLANETARY_ROTOR_EXPOSURE_STABLE";
    internal static bool StableEnabled=>Environment.GetEnvironmentVariable(StableFlag)=="1";
    public static bool Enabled => Environment.GetEnvironmentVariable("PLANETARY_ROTOR_EXPOSURE") == "1" || StableEnabled;
    public static double PatternHz(double rpm) => 2 * rpm / 60;
    public static double AliasHz(double rpm, double samplingHz) =>
        Math.IEEERemainder(PatternHz(rpm), samplingHz);

    public readonly record struct Meshes(Vertex[] Hub, Vertex[] Exposure);
    private readonly record struct Projected(Vector2 A, Vector2 B, Vector2 C, float Y, Vector3 Color)
    {
        private static float Side(Vector2 a, Vector2 b, Vector2 p) =>
            (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);

        public bool Contains(Vector2 p)
        {
            var d = Side(A,B,C);
            if (MathF.Abs(d)<1e-9f) return false;
            return Side(A,B,p)*d>=0 && Side(B,C,p)*d>=0 && Side(C,A,p)*d>=0;
        }
    }

    public static bool IsHub(Vertex a,Vertex b,Vertex c) =>
        new Vector2(a.Position.X,a.Position.Z).LengthSquared() <= HubRadius*HubRadius &&
        new Vector2(b.Position.X,b.Position.Z).LengthSquared() <= HubRadius*HubRadius &&
        new Vector2(c.Position.X,c.Position.Z).LengthSquared() <= HubRadius*HubRadius;

    public static Vertex[] HubOnly(Vertex[] rotor)
    {
        var hub=new List<Vertex>();
        for (int i=0;i<rotor.Length;i+=3)
            if(IsHub(rotor[i],rotor[i+1],rotor[i+2])) hub.AddRange(rotor.AsSpan(i,3).ToArray());
        return hub.ToArray();
    }

    public static Meshes Bake(Vertex[] rotor, double rpm,bool stable=false)
    {
        if (rotor.Length == 0 || rotor.Length%3 != 0) throw new ArgumentException("Expected rotor triangles.");
        static Vector2 Xz(Vector3 p) => new(p.X,p.Z);
        var hub = new List<Vertex>();
        var blades = new List<Projected>();
        float radius = 0;
        for(int i=0;i<rotor.Length;i+=3)
        {
            var a=rotor[i]; var b=rotor[i+1]; var c=rotor[i+2];
            var r=MathF.Max(Xz(a.Position).Length(),MathF.Max(Xz(b.Position).Length(),Xz(c.Position).Length()));
            if(IsHub(a,b,c)) { hub.AddRange(rotor.AsSpan(i,3).ToArray()); continue; }
            radius=MathF.Max(radius,r);
            blades.Add(new(Xz(a.Position),Xz(b.Position),Xz(c.Position),
                (a.Position.Y+b.Position.Y+c.Position.Y)/3,(a.Color+b.Color+c.Color)/3));
        }
        if(blades.Count==0 || radius<=HubRadius) throw new ArgumentException("No swept blades.");
        // Select the topmost projected surface once per angular sample; overlapping triangles cannot inflate alpha.
        var ordered=blades.OrderByDescending(b=>b.Y).ToArray();
        var bands=new (float R,float Alpha,Vector3 Color)[RadialIntervals+1,AzimuthSamples];
        var y=ordered.Average(b=>b.Y);
        var samples=ShutterSamples(rpm);
        var half=samples/2;
        for(int i=0;i<=RadialIntervals;i++)
        {
            var r=HubRadius+(radius-HubRadius)*i/RadialIntervals;
            var occupied=new int[AzimuthSamples];
            var colors=new Vector3[AzimuthSamples];
            // Evaluate each silhouette direction once, then convolve the circular signal.
            // The symmetric shutter works for both counter-rotating parts.
            for(int k=0;k<AzimuthSamples;k++)
            {
                var t=MathF.Tau*k/AzimuthSamples;
                var p=r*new Vector2(MathF.Cos(t),MathF.Sin(t));
                foreach(var blade in ordered)
                {
                    if(!blade.Contains(p)) continue;
                    occupied[k]=1; colors[k]=blade.Color; break;
                }
            }
            // The optional full-turn mean is a phase-invariant visual proxy,
            // not the camera shutter or a physical disc. Average exact
            // silhouette occupancy and color once, with no brightness gain.
            if(stable)
            {
                var hits=occupied.Sum();var color=Vector3.Zero;
                foreach(var c in colors)color+=c;
                for(int k=0;k<AzimuthSamples;k++)
                    bands[i,k]=(r,i==RadialIntervals?0:hits/(float)AzimuthSamples,hits>0?color/hits:Vector3.Zero);
                continue;
            }
            for(int k=0;k<AzimuthSamples;k++)
            {
                var hits=0; var color=Vector3.Zero;
                for(int d=-half;d<=half;d++)
                {
                    var sample=(k+d+AzimuthSamples)%AzimuthSamples;
                    hits+=occupied[sample]; color+=colors[sample];
                }
                bands[i,k]=(r,i==RadialIntervals ? 0 : hits/(float)samples,hits>0 ? color/hits : Vector3.Zero);
            }
        }

        // The dedicated veil pipeline interprets Normal.X as coverage; deliberately not a terrain vertex normal.
        Vertex At(int ring,int segment)
        {
            var k=segment%AzimuthSamples;
            var b=bands[ring,k]; var t=MathF.Tau*k/AzimuthSamples;
            return new(new(b.R*MathF.Cos(t),y,b.R*MathF.Sin(t)),new(b.Alpha,1,0),b.Color);
        }
        var swept=new List<Vertex>(RadialIntervals*AzimuthSamples*6);
        for(int i=0;i<RadialIntervals;i++)
        for(int k=0;k<AzimuthSamples;k++)
        {
            var a=At(i,k);var b=At(i+1,k);var c=At(i+1,k+1);var d=At(i,k+1);
            swept.AddRange([a,b,c,a,c,d]);
        }
        return new(hub.ToArray(),swept.ToArray());
    }
}

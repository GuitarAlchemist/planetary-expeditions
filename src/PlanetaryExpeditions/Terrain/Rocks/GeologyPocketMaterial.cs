using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Only the new illustrative macro-rocks may bypass the short pebble fade.
/// The primary terrain shader has no primitive ID: enforce a disjoint world annulus
/// on the actual mesh before using this narrow, opt-in classification.</summary>
internal static class GeologyPocketMaterial
{
    public const string Variable = "PLANETARY_GEOLOGY_POCKETS";
    internal const float Inner = 32, Outer = 80;
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable) == "1";

    public static string Glsl => string.Create(CultureInfo.InvariantCulture,$"""
        #define GEOLOGY_POCKET_MATERIAL
        const float GEOLOGY_INNER = {Inner:F1};
        const float GEOLOGY_OUTER = {Outer:F1};

        """);

    // Narrow integration to the existing robot-powered local-soil pipeline;
    // measured sectors and diagnostic masks/exports have different geometry semantics.
    internal static string? Conflict(bool nativeTerrain,bool incompatibleStage,bool localRelief,
        bool robotAssets,string robotView,bool realText,string? rockLook,bool diagnosticRay,bool hiddenMoonCapture=false) =>
        !nativeTerrain || incompatibleStage ? "native Jezero terrain without sector, coupon or ridge" :
        hiddenMoonCapture ? "a normal beauty view, not the independent hidden sampled-moon sky capture" :
        !localRelief || !robotAssets || robotView is not ("pair" or "drone") ? "the existing robot-powered local-soil and relief-pebble pipeline" :
        !realText ? "real proportional text" :
        rockLook is "ids" or "mask" || diagnosticRay ? "a beauty view without geometry diagnostics" : null;

    internal static bool At(Vector2 xz) => xz.Length()>=Inner&&xz.Length()<=Outer;

    // A strict convex disk for every old non-label vertex also excludes the whole
    // interior of every old triangle. Refuse rather than guess at a crossing.
    internal static void CheckLegacy(IEnumerable<Vertex> vertices)
    {
        foreach(var v in vertices)
            if(v.Normal!=Vector3.Zero && new Vector2(v.Position.X,v.Position.Z).Length()>=Inner)
                throw new InvalidDataException("Existing non-ground geometry reaches the reserved geology annulus.");
    }

    // The old ground uses GroundColor exactly. Each new face has a flat stone color,
    // so interpolation cannot cross the existing material classifier's threshold.
    internal static void CheckPocket(IReadOnlyList<Vertex> mesh,int first,int count,Vector2 center,float radius)
    {
        // Every face is contained in this closed disk (convexity); the whole disk lies in the annulus.
        if(center.Length()-radius<Inner||center.Length()+radius>Outer)
            throw new InvalidDataException("Geology stone footprint reaches outside its reserved annulus.");
        for(var i=first;i<first+count;i+=3)
        {
            var v=mesh[i];
            if(Vector3.Distance(v.Color,PebbleLayout.GroundColor)<=.02f||v.Color!=mesh[i+1].Color||v.Color!=mesh[i+2].Color)
                throw new InvalidDataException("Geology stone must keep its own flat stone material.");
            for(var j=i;j<i+3;j++)
                if(!At(new(mesh[j].Position.X,mesh[j].Position.Z))||
                    Vector2.Distance(new(mesh[j].Position.X,-mesh[j].Position.Z),center)>radius+.0001f)
                    throw new InvalidDataException("Geology stone leaves its material footprint.");
        }
    }
}

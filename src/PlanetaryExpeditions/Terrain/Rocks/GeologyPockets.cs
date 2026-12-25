using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Illustrative mid-distance islands, not a survey or new contact geometry.
/// A fixed landing-reference annulus protects the entire measured sector and robot pilot area.
/// Only known gentle native terrain can support a rock; slope is NOT a material classifier.</summary>
internal static class GeologyPockets
{
    public const string Variable = GeologyPocketMaterial.Variable;
    public static bool Enabled => GeologyPocketMaterial.Enabled;
    internal const int Seed = 704231;
    internal const int PocketCount = 12, RocksPerPocket = 20, MaxRocks = 250, TrianglesPerRock = 21;
    internal const float Inner = GeologyPocketMaterial.Inner, Outer = GeologyPocketMaterial.Outer, Corridor = 3, Separation = .12f;
    internal record Stone(int Pocket, int Slot, Vector2 Center, float Radius, bool Slab, float Height, int First, int Count);

    // Seed streams independent per pocket and slot; a rejected candidate never shifts a neighbour's recipe.
    internal static List<Stone> Append(List<Vertex> mesh, Func<float,float,float?> ground, int rootSeed = Seed,
        int? changePocket = null, int alternateSeed = 0)
    {
        var result = new List<Stone>();
        for (var id=0; id<PocketCount; id++)
        {
            var pocketSeed = Mix(changePocket == id ? alternateSeed : rootSeed,id);
            var rng = new Random(pocketSeed);
            // Three rings, staggered quadrants. Each cluster stays spatially separated from any other cluster.
            var band = id / 4;
            var quadrant = id % 4;
            var angle = (quadrant + .5f + (band % 2 == 0 ? -.17f : .17f) + (rng.NextSingle()-.5f)*.10f)*MathF.PI/2;
            var radial = 38 + band*16 + 2*(rng.NextSingle()-.5f);
            var origin = new Vector2(MathF.Cos(angle),MathF.Sin(angle))*radial;
            var extent = new Vector2(4.8f,3.0f);
            var rotation = Matrix3x2.CreateRotation(angle + MathF.PI/3);
            for (var slot=0;slot<RocksPerPocket;slot++)
            {
                var stoneSeed = Mix(pocketSeed,slot);
                var random = new Random(stoneSeed);
                var a = random.NextSingle()*MathF.Tau;
                var r = MathF.Sqrt(random.NextSingle());
                var at = origin + Vector2.Transform(new Vector2(MathF.Cos(a),MathF.Sin(a))*r*extent,rotation);
                // Sol4 photo-inspired family envelope, not measured counts or site distribution.
                // Broad, low plates and smaller angular cobbles, never tall cones.
                var slab = random.NextSingle() < .34f;
                var width = slab ? float.Lerp(.76f,1.15f,random.NextSingle()) : float.Lerp(.20f,.39f,random.NextSingle());
                var depth = width*float.Lerp(.58f,.84f,random.NextSingle());
                var height = slab ? float.Lerp(.055f,.09f,random.NextSingle()) : float.Lerp(.045f,.15f,random.NextSingle());
                var radius = width*.5f;
                if (at.Length()-radius < Inner || at.Length()+radius > Outer
                    || MathF.Abs(at.X)-radius < Corridor || MathF.Abs(at.Y)-radius < Corridor
                    || result.Any(s=>Vector2.Distance(s.Center,at)<s.Radius+radius+Separation)
                    || !Supported(ground,at,radius)) continue;
                var first=mesh.Count;
                if (!ForegroundRocks.AddPocketRock(mesh,at,width,depth,height,slab,ground,new Random(Mix(stoneSeed,991)))) continue;
                var count=mesh.Count-first;
                if(count!=TrianglesPerRock*3 || result.Count>=MaxRocks)
                    throw new InvalidDataException("Geology pocket triangle/rock budget violated.");
                GeologyPocketMaterial.CheckPocket(mesh,first,count,at,radius);
                result.Add(new(id,slot,at,radius,slab,height,first,count));
            }
        }
        return result;
    }

    private static bool Supported(Func<float,float,float?> ground,Vector2 at,float radius)
    {
        // Inspect a small one-metre halo as well as the rock footprint. Unknown disables; no interpolation over holes.
        var d=radius+1f;
        if(ground(at.X,at.Y) is not {} center || !float.IsFinite(center)) return false;
        foreach(var p in new[]{new Vector2(d,0),new Vector2(-d,0),new Vector2(0,d),new Vector2(0,-d),
            new Vector2(d,d),new Vector2(-d,d),new Vector2(d,-d),new Vector2(-d,-d)})
            if(ground(at.X+p.X,at.Y+p.Y) is not {} h || !float.IsFinite(h)
                || MathF.Abs(h-center)>.20f*p.Length()) return false;
        return true;
    }

    private static int Mix(int parent,int child)=>unchecked(parent*16777619+child*104729+8191);
}

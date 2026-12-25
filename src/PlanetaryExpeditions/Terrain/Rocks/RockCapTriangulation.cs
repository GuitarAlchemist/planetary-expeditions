using System.Numerics;

namespace PlanetaryExpeditions;

// Triangulate one simple cap polygon in its horizontal projection.
// The exact perimeter vertices are retained, including near-collinear corners.
internal static class RockCapTriangulation
{
    internal readonly record struct Triangle(int A, int B, int C);

    public static List<Triangle> Build(IReadOnlyList<Vector3> perimeter)
    {
        if (perimeter.Count < 3) throw new ArgumentException("A cap requires three corners.");
        const double epsilon = 1e-10;
        var origin = perimeter[0];
        var signedArea = Enumerable.Range(1,perimeter.Count-2)
            .Sum(i => Cross(origin,perimeter[i],perimeter[i+1]));
        var orientation = Math.Sign(signedArea);
        if (orientation == 0) throw new InvalidDataException("Degenerate cap polygon.");
        var active = Enumerable.Range(0,perimeter.Count).ToList();
        var result = new List<Triangle>(perimeter.Count-2);
        while (active.Count > 3)
        {
            var winner = -1;
            var best = double.NegativeInfinity;
            for (var i=0; i<active.Count; i++)
            {
                var ia=active[(i+active.Count-1)%active.Count];
                var ib=active[i];
                var ic=active[(i+1)%active.Count];
                var a=perimeter[ia]; var b=perimeter[ib]; var c=perimeter[ic];
                var area=orientation*Cross(a,b,c);
                if (area <= epsilon) continue;
                // Do not cut across another boundary vertex (including a vertex on the diagonal).
                if (active.Any(j=>j!=ia&&j!=ib&&j!=ic &&
                    orientation*Cross(a,b,perimeter[j])>=-epsilon &&
                    orientation*Cross(b,c,perimeter[j])>=-epsilon &&
                    orientation*Cross(c,a,perimeter[j])>=-epsilon)) continue;
                if(active.Count==4)
                {
                    var rest=active.Where((_,k)=>k!=i).ToArray();
                    if(orientation*Cross(perimeter[rest[0]],perimeter[rest[1]],perimeter[rest[2]])<=epsilon)continue;
                }
                // Prefer well-shaped ears so the mesh does not acquire long radial spokes.
                var quality=area/(Length2(a,b)+Length2(b,c)+Length2(c,a));
                if(quality>best) { best=quality; winner=i; }
            }
            if(winner<0) throw new InvalidDataException("Cannot triangulate the simple cap without a degenerate ear.");
            result.Add(new(active[(winner+active.Count-1)%active.Count],active[winner],active[(winner+1)%active.Count]));
            active.RemoveAt(winner);
        }
        result.Add(new(active[0],active[1],active[2]));
        return result;
    }

    public static double Cross(Vector3 a,Vector3 b,Vector3 c) =>
        ((double)b.X-a.X)*((double)c.Z-a.Z)-((double)b.Z-a.Z)*((double)c.X-a.X);

    private static double Length2(Vector3 a,Vector3 b)
    {
        var x=(double)a.X-b.X; var z=(double)a.Z-b.Z;
        return x*x+z*z;
    }
}

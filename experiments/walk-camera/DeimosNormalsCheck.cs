using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Each point on the two forms of a surface keeps its world position. Only its shading normal may change.</summary>
internal static class DeimosNormalsCheck
{
    public static void Run(Action<string,bool,string> check, string? shapeFolder = null)
    {
        check("measured normal smoothing strictly opt-in on Deimos", MoonGround.SelectSmoothNormals(true,"1")
            && !MoonGround.SelectSmoothNormals(false,"1") && new string?[]{null,"0","true",""}.All(s=>!MoonGround.SelectSmoothNormals(true,s)), "never Phobos or default");
        var shape = shapeFolder is null
            ? MoonGroundCheck.Patch((e,n) => (e < 0 ? -.10f : -.32f)*e-.04f*n, (_,_) => false)
            : MoonShape.Load(shapeFolder, 402);
        var name = shapeFolder is null ? "synthetic crease" : "Deimos Thomas";
        var (raw, smooth) = CheckSurface(402);
        // The two native facets follow north from the landing site. Measure their displayed east slopes, away from craters.
        float Jump(Dictionary<(int E,int N), Vector2> slopes) =>
            Enumerable.Range(12,16).Select(n=>Math.Abs(slopes[(2,n)].X - slopes[(-2,n)].X)).Order().ElementAt(8);
        var (before,after) = (Jump(raw),Jump(smooth));
        check(name+" measured ridge no longer dominates the light", after<before*.65f, $"median east slope gap {before:F5} -> {after:F5}");

        // Change only the procedural seed; its lighting response must survive. Each sample is inside the fine grid.
        var (otherRaw,otherSmooth) = CheckSurface(938);
        var delta = raw.Max(row => Vector2.Distance(otherRaw[row.Key], row.Value));
        var error = raw.Max(row => Vector2.Distance(otherRaw[row.Key]-row.Value, otherSmooth[row.Key]-smooth[row.Key]));
        check(name+" keeps bumps, grain and craters in the normals", delta>.005f && error<1e-5f,
            $"procedural slope change {delta:F5}, discrepancy {error:E2}");

        (Dictionary<(int,int),Vector2>,Dictionary<(int,int),Vector2>) CheckSurface(uint seed)
        {
            var regolith = new MoonRegolith(RegolithStyle.Deimos, seed);
            var old = new MoonGround(shape, seed, regolith);
            var next = new MoonGround(shape, seed, regolith, smoothMeasuredNormals:true);
            var a = MoonGroundCheck.Mesh(old);
            var b = MoonGroundCheck.Mesh(next);
            check(name+" same geometry/material/triangle order", a.Count==b.Count && a.Zip(b).All(p=>p.First.Position==p.Second.Position && p.First.Color==p.Second.Color)
                && b.All(v=>Math.Abs(v.Normal.LengthSquared()-1f)<.0001f), $"{a.Count/3} triangles, seed {seed}");
            var collision = true;
            for(var y=-96;y<96;y+=3)
                for(var x=-96;x<96;x+=3) collision &= old.Height(x+.125f,y+.375f)==next.Height(x+.125f,y+.375f);
            check(name+" same collision heights",collision,"4096 sub-cell samples");
            return (Slopes(a),Slopes(b));
        }
        static Dictionary<(int,int),Vector2> Slopes(List<Vertex> mesh)
        {
            var result = new Dictionary<(int,int), Vector2>();
            foreach(var v in mesh)
                if(Math.Abs(v.Position.X) <= 12 && -v.Position.Z is >= 1 and <= 28
                    && MathF.Truncate(v.Position.X)==v.Position.X && MathF.Truncate(v.Position.Z)==v.Position.Z)
                    result.TryAdd(((int)v.Position.X,-(int)v.Position.Z),new(-v.Normal.X/v.Normal.Y, v.Normal.Z/v.Normal.Y));
            return result;
        }
    }
}

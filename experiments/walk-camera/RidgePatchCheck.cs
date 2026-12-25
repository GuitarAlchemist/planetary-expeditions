using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class RidgePatchCheck
{
    private const float Missing = -3.4028227e38f;
    private const string Product = "JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0";

    public static void Run(Action<string, bool, string> check, string? measured, string? context)
    {
        var dir = Path.Combine(Path.GetTempPath(), "planetary-ridge-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var (samples, expected) in new[] { (new float[] { 0, 0, 0, 8 }, 4f), (new float[] { 0, 8, 0, 0 }, 0f) })
            {
                var t = Fixture(dir, "saddle", samples, 2);
                var stage = t.RidgePatchStage(10, -10, 90);
                var vertices = stage.BuildMesh(new LandingMarker(0, 0)).Vertices;
                var y = stage.Ground!(10, -10);
                var drawn = MeshHeight(vertices, 10, 10);
                check("ridge saddle exact triangle (not bilinear 2m)", y == expected && drawn == expected, $"ground={y} mesh={drawn}");
            }

            var hole = Fixture(dir, "hole", [0,0,0,0,Missing,0,0,0,0], 3);
            check("stride-2 hole bridge is drawable scenery", hole.BuildDistantMesh(2).Length == 6, "one coarse quad");
            check("native patch refuses center NoData (all four native cells unsupported)",
                Refused(() => hole.RidgePatchStage(10, -10, 90)) &&
                Refused(() => hole.BuildDistantMesh(1)), "no native support");
            var cut = new float[16];
            cut[10]=Missing; // native row 2/column 2, not a synthetic visual mesh hole
            var bounded = Fixture(dir, "walk-gap", cut, 4).RidgePatchStage(30,-10,180);
            var stopped = new WalkCamera(bounded);
            for(int i=0;i<600;i++) stopped.Walk(1,0,1/60f);
            check("ridge walk stops before a native NoData cell", stopped.Eye.Z >=19.8f && stopped.Eye.Z<20f
                && bounded.Ground!(stopped.Eye.X,-stopped.Eye.Z) is not null, $"south={stopped.Eye.Z:F3}m");
            var visual = Fixture(dir, "visual", [0,0,0,0], 2, true);
            check("distant scenery metadata cannot become playable", Refused(() => visual.RidgePatchStage(10, -10, 90)), "visualOnly");
            var inner = Fixture(dir, "context-pad", [0, 0, 0, 0], 2, offset: 1);
            var outerSamples = new float[16];
            outerSamples[0] = Missing; // one outer cell cannot exist
            var outer = Fixture(dir, "context-ring", outerSamples, 4, true);
            var ring = outer.BuildRidgeContext(inner);
            var innerStage = inner.RidgePatchStage(30, -30, 90);
            check("context omits patch cells and outer NoData cell", ring.Length == 7 * 6
                && MeshHeight(ring, 30, 30) is null && MeshHeight(ring, 10, 10) is null, $"{ring.Length / 3} triangles");
            check("context is drawable but never walkable", MeshHeight(ring, 50, 30) == 0f
                && innerStage.Ground!(50, -30) is null, "visual-only outside patch");
            outerSamples[5] = 1; // a changed shared post must never meet native collision
            var bad = Fixture(dir, "context-bad", outerSamples, 4, true);
            check("context rejects a changed overlapping sample", Refused(() => bad.BuildRidgeContext(inner)), "native mismatch");
            check("context rejects an unaligned georeference", Refused(() => outer.BuildRidgeContext(
                Fixture(dir, "context-shift", [0,0,0,0], 2, offset: 1, shift: 1))), "one metre shift");
            var missingRocks = new List<Vertex>();
            check("procedural rocks reject unsupported ground", ForegroundRocks.AddRidgeStudy(
                missingRocks, (_,_) => null, Vector2.Zero, Vector2.UnitX, 704) == 0 &&
                missingRocks.Count == 0, "no vertices on NoData");
            if (measured is null)
            {
                Console.WriteLine("NOT_MEASURED: pass a native ridge.json from extract.py");
                return;
            }

            using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(measured)!, "receipt.json")));
            var e = receipt.RootElement.GetProperty("pad_east_m").GetSingle();
            var n = receipt.RootElement.GetProperty("pad_north_m").GetSingle();
            var field = TerrainTile.Load(measured);
            var ridge = field.RidgePatchStage();
            check("startup selects center native pad from extraction", ridge.Eye.X==e && -ridge.Eye.Z==n, $"{ridge.Eye.X}, {-ridge.Eye.Z}");
            var mesh = ridge.BuildMesh(new LandingMarker(0,0)).Vertices;
            check("all 1600 native cells draw exactly two triangles", mesh.Length == 1600*6, $"{mesh.Length/3} triangles");
            if (context is not null)
            {
                var surround = TerrainTile.Load(context).BuildRidgeContext(field);
                check("measured context has no collision, gaps or overlapping cells", surround.Length == 201600 * 3 &&
                    MeshHeight(surround, e, -n) is null && ridge.Ground!(e, n + 500) is null &&
                    MeshHeight(surround, e, -n - 500) is float, $"{surround.Length / 3} triangles");
                check("native patch and context share measured seam heights",
                    Math.Abs(MeshHeight(mesh, e, -n - 400)!.Value -
                        MeshHeight(surround, e, -n - 400)!.Value) < 0.01f, "same boundary post");
            }
            var rocky = field.RidgePatchStage(rockSeed: 704);
            var rockyMesh = rocky.BuildMesh(new LandingMarker(0,0)).Vertices;
            var repeat = rocky.BuildMesh(new LandingMarker(0,0)).Vertices;
            var changedSeed = field.RidgePatchStage(rockSeed: 705).BuildMesh(new LandingMarker(0,0)).Vertices;
            var rocks = rockyMesh.Skip(mesh.Length).ToArray();
            check("rock seed replay exact, different seed changes geometry", rocks.Length > 0 &&
                rockyMesh.SequenceEqual(repeat) && !rockyMesh.SequenceEqual(changedSeed),
                $"{rocks.Length / 3} procedural triangles");
            check("rocks preserve every native terrain vertex", rockyMesh.Take(mesh.Length).SequenceEqual(mesh),
                $"{mesh.Length / 3} native triangles unchanged");
            var forward = Vector2.Normalize(new(ridge.Target.X-ridge.Eye.X, -(ridge.Target.Z-ridge.Eye.Z)));
            var right = new Vector2(forward.Y, -forward.X);
            var supports = true;
            var clear = true;
            var unchangedGround = rocky.Ground!(e, n) == ridge.Ground!(e, n)
                && rocky.Ground!(e+1000, n) is null;
            var buried = 0;
            foreach(var vertex in rocks)
            {
                var p = vertex.Position;
                var ground = MeshHeight(mesh, p.X, p.Z);
                // Independent native triangle intersection checks the burial and positive height.
                supports &= ground is float h && p.Y-h >= -0.085f && p.Y-h < 0.8f;
                if (ground is float g && Math.Abs(p.Y-g+0.08f)<0.005f) buried++;
                unchangedGround &= rocky.Ground!(p.X,-p.Z) == ridge.Ground!(p.X,-p.Z);
                var delta = new Vector2(p.X-e, -p.Z-n);
                clear &= Vector2.Dot(delta,forward)>2.5f && Math.Abs(Vector2.Dot(delta,right))>0.99f;
            }
            check("all rock vertices supported by measured native triangles", supports && buried > 0,
                $"{rocks.Length} vertices, {buried} buried");
            check("rocks leave spawn and forward walking corridor open", clear, "1m either side");
            check("rock surfaces never change native collision", unchangedGround, "native heights at every rock vertex");
            var cam = new WalkCamera(ridge);
            bool follows = true;
            for (int i=0;i<600;i++)
            {
                cam.Walk(1,0,1/60f);
                if (i%30==0)
                {
                    var actual=MeshHeight(mesh,cam.Eye.X,cam.Eye.Z);
                    follows &= actual is float h && Math.Abs(cam.Eye.Y-h-WalkCamera.EyeHeight)<0.01;
                }
            }
            var distance=Vector2.Distance(new(cam.Eye.X,cam.Eye.Z),new(ridge.Eye.X,ridge.Eye.Z));
            check("native ridge 10s walk supported by drawn triangles", follows && distance>29 && distance<31, $"{distance:F2}m");
            for(int i=0;i<600;i++) cam.Walk(-1,0,1/60f);
            check("walk back to pad", Vector3.Distance(cam.Eye,ridge.Eye)<0.1f, $"{Vector3.Distance(cam.Eye,ridge.Eye):F3}m");
            cam.Reset();
            check("ridge camera reset exact", cam.Eye==ridge.Eye && cam.Target==ridge.Target, "exact");
        }
        finally
        {
            // Delete only the exact files created by this fixture; never recursively clean a directory.
            foreach (var name in new[] { "saddle", "hole", "walk-gap", "visual", "context-pad", "context-ring", "context-bad", "context-shift" })
            {
                File.Delete(Path.Combine(dir, name + ".json"));
                File.Delete(Path.Combine(dir, name + ".f32"));
            }
            Directory.Delete(dir);
        }
    }

    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static TerrainTile Fixture(string dir,string name,float[] values,int size,bool visual=false,int offset=0,int shift=0)
    {
        var bytes=MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
        var path=Path.Combine(dir,name+".json");
        File.WriteAllBytes(Path.ChangeExtension(path,".f32"),bytes);
        var desc=new Dictionary<string,object>{
            ["columns"]=size,["rows"]=size,["noData"]=Missing,
            ["sha256"]=Convert.ToHexStringLower(SHA256.HashData(bytes)),
            ["anchor"]=new{latitudeDeg=0,longitudeDegEast=0,elevationMeters=0},
            ["source"]=new{productId=Product,firstColumn=offset,firstRow=offset,sha256="synthetic"},
            ["localFrame"]=new{firstPixelEast=offset*20+shift,firstPixelNorth=-offset*20,eastPerColumn=20,northPerRow=-20}
        };
        if(visual) desc["visualOnly"]=new{use="scenery"};
        File.WriteAllText(path,JsonSerializer.Serialize(desc));
        return TerrainTile.Load(path);
    }

    // Independently intersect the XZ projection of each actual mesh triangle; no terrain interpolator.
    private static float? MeshHeight(IReadOnlyList<Vertex> vertices,float x,float z)
    {
        for(int i=0;i<vertices.Count;i+=3)
        {
            var a=vertices[i].Position;var b=vertices[i+1].Position;var c=vertices[i+2].Position;
            double bx=b.X-a.X,bz=b.Z-a.Z,cx=c.X-a.X,cz=c.Z-a.Z;
            double det=bx*cz-bz*cx;
            if(Math.Abs(det)<1e-12)continue;
            double u=((x-a.X)*cz-(z-a.Z)*cx)/det,v=(bx*(z-a.Z)-bz*(x-a.X))/det;
            if(u>=-1e-8 && v>=-1e-8 && u+v<=1+1e-8)
                return (float)(a.Y+u*(b.Y-a.Y)+v*(c.Y-a.Y));
        }
        return null;
    }
}

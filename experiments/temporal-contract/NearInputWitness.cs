using System.Numerics;
using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>
/// A software raster witness for attachment ownership, independent of the engine's
/// draw passes. The reference uses ray/plane intersection rather than triangles.
/// Nothing here submits commands to Vulkan; that remains a separate gate.
/// </summary>
internal static class NearInputWitness
{
    internal const int Width = 640, Height = 480;
    private const float Focal = 800;
    internal record struct Sample(uint Id, Vector4 Color, float Depth, Vector2 Motion);
    internal record struct Quad(uint Id, float Z, Vector2 Half, float NowX, float BeforeX);
    private static Vector4 Material(uint id) => id == 1 ? new(1, 0, 0, 1) : new(0, 1, 0, 1);
    private static readonly Sample Uncovered = new(0, Vector4.Zero, 1, Vector2.Zero);
    private static readonly Vector2 Size = new(Width, Height);

    public static void Run(string folder, Action<bool, string> check)
    {
        var still = Pair(0, 0, 0);
        var pan = Pair(0, 1, 0);
        var moving = Pair(0, 0, 1);
        Verify(still, 0, 0, 0, "alternating jitter/static", check);
        Verify(pan, 0, 1, 0, "1 m camera pan", check);
        Verify(moving, 0, 0, 1, "1 m rigid mover", check);

        // A known pixel is inside the mover at z=-5. Its motion must be
        // -160 px for a +1 m object translation, but +160 for a camera pan.
        var anchor = new Vector2(480.5f, 240.5f);
        var sample = Raster(moving, Scene(1), anchor);
        check(sample.Id == 2 && MathF.Abs(sample.Motion.X + 160) < .01f, "mover anchor = -160 px, signed previous-minus-current");
        var ground = Raster(pan, Scene(0), new(240.5f, 160.5f));
        check(ground.Id == 1 && MathF.Abs(ground.Motion.X - 80) < .01f, "near static anchor = +80 px for 1 m pan at 10 m");
        var reference = Oracle(anchor, moving.Jitter, 0, 0, 1);
        check(Same(sample, reference) &&
            !Same(sample with { Motion = -sample.Motion }, reference) &&
            !Same(sample with { Depth = 1 }, reference) &&
            !Same(sample with { Id = 1 }, reference) &&
            !Same(sample with { Color = Material(1) }, reference), "negative: flipped motion, cleared depth, wrong ID or color refused");

        // Deliberately different screen overlays do not rerender the pre-HUD inputs.
        var pre = Raster(moving, Scene(1), anchor);
        var displayA = Composite(pre.Color, false);
        var displayB = Composite(pre.Color, true);
        check(pre == Raster(moving, Scene(1), anchor) && displayA != displayB &&
            !Same(pre with { Color = displayB }, reference), "HUD-only display change; poisoned scene color rejected");
        // A rigid mover leaves the centre; the newly revealed background point
        // has zero geometric motion but no valid matching previous visible ID.
        // The witness is deliberately away from the edge; a real history mask
        // still has to apply previous jitter, filtering and depth tolerance.
        Vector2 reveal = new(320.5f, 240.5f);
        var beforeReveal = Raster(still, Scene(0), reveal);
        var afterReveal = Raster(moving, Scene(1), reveal);
        check(beforeReveal.Id == 2 && afterReveal.Id == 1 && afterReveal.Motion.Length() < .005f &&
            beforeReveal.Depth < afterReveal.Depth, "near reveal: zero geometric motion is not proof of valid temporal history");
        var empty = Raster(still, Scene(0), new(2.5f, 2.5f));
        check(empty == Uncovered && empty.Id == 0, "uncovered pixel explicitly invalid, not claimed as far/sky history");

        const double distance = 8000, near = .1, far = 25000, localFar = 1000;
        var encoded = far / (far - near) - near * far / ((far - near) * distance);
        var wrongDistance = near * localFar / (localFar - encoded * (localFar - near));
        check(Math.Abs(Focal / distance - .1) < .00001 && Focal / wrongDistance > .86 && Focal / localFar == .8,
            "far 8 km: .100 px true, >.86 px wrong near inverse, .800 px cleared depth; excluded from near witness");

        var vert = Path.Combine(folder, "motion.vert");
        var frag = Path.Combine(folder, "near-input.frag");
        var v = ShaderSources.Compile(vert, ShaderKind.VertexShader, s => s.Replace("#version 450", "#version 450\n#define NEAR_WITNESS\n#define MOVING_PART"));
        var f = ShaderSources.Compile(frag, ShaderKind.FragmentShader);
        check(OutputLocations(v).SequenceEqual(new uint[] { 0, 1, 2 }) && OutputLocations(f).SequenceEqual(new uint[] { 0, 1, 2, 3 }),
            "SPIR-V exports the three varyings and all four diagnostic MRT locations");
        var mutant = ShaderSources.Compile(frag, ShaderKind.FragmentShader, s => s.Replace("location = 3", "location = 4"));
        check(!OutputLocations(mutant).SequenceEqual(new uint[] { 0, 1, 2, 3 }), "negative: relocated compiled ID attachment rejected");
        Console.WriteLine("NEAR INPUT: CPU software raster + compiled MRT only; actual Vulkan color/depth/vector readback NOT_MEASURED.");
    }

    internal static TemporalFrame Pair(float beforeEye, float eye, float moved)
    {
        TemporalView View(float x, float part)
        {
            var near = Matrix4x4.CreatePerspectiveFieldOfView(2*MathF.Atan(Height/(2*Focal)), Width/(float)Height, .1f, 1000);
            near.M22 = -near.M22;
            var far = Matrix4x4.CreatePerspectiveFieldOfView(2*MathF.Atan(Height/(2*Focal)), Width/(float)Height, .1f, 25000);
            far.M22 = -far.M22;
            var view = Matrix4x4.CreateLookTo(new Vector3(x, 0, 0), -Vector3.UnitZ, Vector3.UnitY);
            return new(view*near, view*far, Width, Height, 0, [new Vector4(part, 0, -5, 0)]);
        }
        var history = new TemporalHistory(8);
        history.Commit(history.Begin(View(beforeEye, 0)));
        return history.Begin(View(eye, moved));
    }

    internal static Quad[] Scene(float moved) => [new(1, -10, new(2, 1.5f), 0, 0), new(2, -5, new(.5f, .4f), moved, 0)];

    private static Sample Raster(TemporalFrame frame, Quad[] quads, Vector2 pixel)
    {
        var winner = Uncovered;
        float nearest = float.PositiveInfinity;
        foreach (var q in quads)
        {
            Vector3[] corners = [new(-q.Half.X,-q.Half.Y,q.Z),new(q.Half.X,-q.Half.Y,q.Z),new(q.Half.X,q.Half.Y,q.Z),new(-q.Half.X,q.Half.Y,q.Z)];
            var now = corners.Select(p => p + new Vector3(q.NowX,0,0)).ToArray();
            var clips = now.Select(p => Vector4.Transform(p, frame.RasterNear)).ToArray();
            var screens = now.Select(p => TemporalMath.Pixel(frame.RasterNear,p,Size)!.Value).ToArray();
            foreach (var (i,j,k) in new[] {(0,1,2),(0,2,3)})
            {
                Vector2 a=screens[i], b=screens[j], c=screens[k];
                float area=Cross(b-a,c-a);
                float v=Cross(pixel-a,c-a)/area, w=Cross(b-a,pixel-a)/area, u=1-v-w;
                if (u < 0 || v < 0 || w < 0) continue;
                // Perspective-correct interpolation of the surface point.
                Vector3 weights = new(u/clips[i].W,v/clips[j].W,w/clips[k].W);
                var distance=1/(weights.X+weights.Y+weights.Z);
                weights *= distance;
                if (distance >= nearest) continue;
                var here=now[i]*weights.X+now[j]*weights.Y+now[k]*weights.Z;
                var before=here+new Vector3(q.BeforeX-q.NowX,0,0);
                nearest=distance;
                winner=new(q.Id, Material(q.Id), TemporalMath.Depth(distance), frame.Motion(here,before)!.Value);
            }
        }
        return winner;
        static float Cross(Vector2 a, Vector2 b) => a.X*b.Y-a.Y*b.X;
    }

    internal static Sample Oracle(Vector2 pixel, Vector2 jitter, float beforeEye, float eye, float moved)
    {
        // Separate pinhole ray/planes; nearest plane has priority. No matrices or triangle routine.
        foreach (var (id,d,halfX,halfY,offset) in new[] { (2u,5.0,.5,.4,(double)moved),(1u,10.0,2.0,1.5,0.0) })
        {
            double x=eye+(pixel.X-jitter.X-Width/2.0)*d/Focal;
            double y=-(pixel.Y-jitter.Y-Height/2.0)*d/Focal;
            if (Math.Abs(x-offset)>halfX || Math.Abs(y)>halfY) continue;
            var motion=(float)((eye-beforeEye-offset)*Focal/d);
            var depth=(float)(25000.0/24999.9-2500.0/(24999.9*d));
            return new(id, id == 1 ? new(1,0,0,1) : new(0,1,0,1), depth, new(motion,0));
        }
        return Uncovered;
    }

    private static Vector4 Composite(Vector4 scene, bool hud) => hud ? new(0,0,1,1) : scene;
    internal static bool Same(Sample a, Sample b) => a.Id==b.Id && a.Color==b.Color && MathF.Abs(a.Depth-b.Depth)<2e-6f && Vector2.Distance(a.Motion,b.Motion)<.005f;
    private static void Verify(TemporalFrame f, float priorEye, float eye, float moved, string name, Action<bool,string> check)
    {
        var quads=Scene(moved);
        int count=0, covered=0, occluder=0;
        for(int y=3;y<Height;y+=7) for(int x=3;x<Width;x+=7)
        {
            Vector2 pixel=new(x+.5f,y+.5f);
            var expected=Oracle(pixel,f.Jitter,priorEye,eye,moved);
            var actual=Raster(f,quads,pixel);
            if (!Same(expected,actual)) throw new InvalidOperationException($"FAIL {name} pixel {pixel}: {actual} vs {expected}");
            count++;
            if (actual.Id != 0) covered++;
            if (actual.Id == 2) occluder++;
        }
        check(covered>100 && occluder>25 && covered<count, $"{name}: {count} samples, {covered} covered, {occluder} rigid mover; ID/color/depth/vector agree");
    }

    // SPIR-V OpDecorate Location and OpVariable Output storage class.
    private static uint[] OutputLocations(byte[] bytes)
    {
        var words=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,uint>(bytes);
        var locations=new Dictionary<uint,uint>(); var outputs=new HashSet<uint>();
        for(int i=5;i<words.Length;)
        {
            int length=(int)(words[i]>>16);
            if (length<1 || i+length>words.Length) throw new InvalidDataException("Malformed SPIR-V");
            var op=words[i]&0xffff;
            if(op==71 && length==4 && words[i+2]==30) locations[words[i+1]]=words[i+3];
            if(op==59 && length>=4 && words[i+3]==3) outputs.Add(words[i+2]);
            i+=length;
        }
        return locations.Where(p=>outputs.Contains(p.Key)).Select(p=>p.Value).Order().ToArray();
    }
}

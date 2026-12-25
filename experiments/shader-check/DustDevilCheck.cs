using System.Numerics;
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

/// <summary>
/// Runs the compiled dust devil shaders on the CPU against separate calculations, then breaks them on purpose. It runs
/// their functions, not main, the depth test or the blending: those need a GPU.
/// </summary>
internal static class DustDevilCheck
{
    private const double Thickest = 0.12; // repeated here so that the shader does not check itself
    private const double LeastOpacity = 0.001;
    private const float Seed = 23;
    private static readonly float[] Seconds = [0, 4, 10.5f, 17, 21];

    // Lit ground at a sun 20 degrees up, by terrain.frag's own sum, and the day's horizon from DaySkyGradient.
    private static readonly double[] Ground = [.. new[] { 0.42, 0.22, 0.13 }.Select(c => c * (0.15 + (1.1 * Math.Sin(Math.PI / 9))))];
    private static readonly double[] Horizon = [0.67, 0.49, 0.29];

    public static void Run(string folder, Action<string, bool, string> check)
    {
        Interpreter(check);

        var (vertex, fragment) = Compile(folder);
        Contract(vertex, fragment);
        var probe = PilotShaderSources.DustDevilFragment(folder, probe: true);
        Contract(vertex, probe);
        check("the dust devil's card, its two connections and the push block match C#", true, "nothing added to the push block, no texture read");
        var (least, full) = (new SpirvMath(probe).Call("probeVeil", [(float)LeastOpacity]), new SpirvMath(probe).Call("probeVeil", [(float)(1 - Math.Exp(-Thickest))]));
        check("the probe is opaque magenta, with the opacity in green", (least[0], least[2], least[3], full[0], full[2], full[3]) == (1, 1, 1, 1, 1, 1) && least[1] is > 0 and < 0.01f && Math.Abs(full[1] - 1) < 1e-4,
            $"green {least[1]:F4} at the least opacity drawn, {full[1]:F4} at the most");
        check("the unconfigured dust devil is valid GLSL", ShaderSources.Compile(PilotShaderSources.PathOf(folder, "dust-devil.frag"), ShaderKind.FragmentShader).Length > 20, "no define");

        var (card, dust) = (new SpirvMath(vertex), new SpirvMath(fragment));
        var fault = Fault(card, dust);
        check("the dust devil matches the separate calculations", fault is null, fault ?? "card, opacity, profile, sides, edges and light");
        Amounts(dust, check);
        Gust(folder, vertex, fragment, probe, check);

        var mutants = new[]
        {
            Mutant("opacity taken for optical depth", "return 1.0 - exp(-opticalDepth);", "return opticalDepth;", "opacity"),
            Mutant("twice the dust", "thickestOpticalDepth = 0.12;", "thickestOpticalDepth = 0.24;", "opacity at the thickest"),
            Mutant("a column with hard sides", "return exp(-2.0 * x * x);", "return 1.0 - smoothstep(0.9, 1.0, x * x);", "profile"),
            Mutant("wisps stuck to the screen", "float facing = atan(across.y, across.x);", "float facing = 0.0;", "side"),
            Mutant("a column too wide for its card", "topRadius = 4.0;", "topRadius = 14.0;", "edge"),
            Mutant("nonfinite dust light", "dustColor * mix(0.03, 1.0, smoothstep(-0.10, 0.25, toSun.y))", "dustColor * sqrt(-toSun.y - 2.0)", "light: nonfinite"),
            Mutant("dust that glows at night", "dustColor * mix(0.03, 1.0, smoothstep(-0.10, 0.25, toSun.y))", "dustColor", "light"),
            Mutant("light not dimmed by the opacity", "vec4(dustLight(toSun) * hidden, hidden)", "vec4(dustLight(toSun), hidden)", "veil"),
            Mutant("a card that turns with the head", "+ ahead.xyz * dot(ahead, p);", "+ ahead.xyz;", "card"),
        };
        foreach (var (name, expected, error) in mutants.AsParallel().AsOrdered().Select(m => (m.Name, m.Expected, Fault(m.Card, m.Dust))).ToArray())
            check($"{name}: refused", error?.StartsWith(expected, StringComparison.Ordinal) == true, error ?? "accepted");
        Drift("a moved connection", "dust-devil.frag", "layout(location = 1) flat in", "layout(location = 2) flat in", "inMoment");
        Drift("a vertex input in the wrong place", "dust-devil.vert", "layout(location = ATTR_COLOR) in", "layout(location = 3) in", "inWhen");

        if (Environment.GetEnvironmentVariable("PLANETARY_DUST_DEVIL_PREVIEW") is { Length: > 0 } preview) Preview(dust, preview);

        (string Name, string Expected, SpirvMath Card, SpirvMath Dust) Mutant(string name, string line, string broken, string expected)
        {
            (byte[] Vertex, byte[] Fragment)? compiled = null;
            WithBroken(folder, "dust-devil.glsl", line, broken, copy => compiled = Compile(copy));
            return (name, expected, new SpirvMath(compiled!.Value.Vertex), new SpirvMath(compiled.Value.Fragment));
        }

        void Drift(string name, string file, string line, string broken, string expected) =>
            WithBroken(folder, file, line, broken, copy =>
            {
                var error = "accepted";
                try
                {
                    var (v, f) = Compile(copy);
                    Contract(v, f);
                }
                catch (InvalidDataException e) { error = e.Message; }
                check($"{name}: refused", error.Contains(expected, StringComparison.Ordinal) && error.StartsWith("Shader contract", StringComparison.Ordinal), error);
            });
    }

    internal static void GustOnly(string folder, Action<string,bool,string> check)
    {
        Interpreter(check);
        var (vertex,legacy)=Compile(folder);
        Gust(folder,vertex,legacy,PilotShaderSources.DustDevilFragment(folder,true),check);
    }

    private static void Gust(string folder, byte[] vertex, byte[] legacy, byte[] probe, Action<string, bool, string> check)
    {
        var variant = PilotShaderSources.DustDevilFragment(folder,false,gust:true);
        var diagnostic = PilotShaderSources.DustDevilFragment(folder,true,gust:true);
        Contract(vertex,variant);
        Contract(vertex,diagnostic);
        var m = new SpirvMath(variant);
        var old = new SpirvMath(legacy);
        var probeMath = new SpirvMath(diagnostic);
        check("gust uses existing veil contract, legacy variant separate", !variant.SequenceEqual(legacy), $"legacy {legacy.Length}B, gust {variant.Length}B");
        if(Environment.GetEnvironmentVariable("PLANETARY_DUST_GUST_BASELINE_SHADER_ROOT") is { Length:>0 } baseline)
        {
            // The caller supplies the previously built, unchanged base shader folder.
            var previousShader=PilotShaderSources.DustDevilFragment(baseline,false);
            var previousProbe=PilotShaderSources.DustDevilFragment(baseline,true);
            check("legacy dust and probe SPIR-V unchanged against base", previousShader.SequenceEqual(legacy)&&previousProbe.SequenceEqual(probe), "compile from distinct base and candidate shader trees");
        }
        int broadened=0, above=0;
        double maximum=0, maxSkirt=0, maxMirrorError=0, maxOpticalError=0, maxVeilError=0;
        bool finite=true, bounded=true, replay=true;
        foreach(var second in new[]{1f,4,8,15,20})
        foreach(var degrees in new[]{0,60,120,180,240,300})
        foreach(var y in new[]{-2f,0,0.25f,1,2.7f,2.8f,6,40})
        foreach(var x in new[]{-9f,-6,-3,0,3,6,9})
        {
            var moment=Moment(second,degrees);
            float[] at=[x,y];
            double skirt=m.Call("gustOpticalDepth",at,moment)[0];
            double combined=m.Call("combinedOpticalDepth",at,moment)[0];
            double before=old.Call("columnOpticalDepth",at,moment)[0];
            double mirror=m.Call("gustOpticalDepth",[-x,y],[second,Seed,-moment[2],-moment[3]])[0];
            double preCap=Math.Min(Thickest,before+skirt);
            var veil=m.Call("dustVeil",[x,y,1],moment,[0,1,0]);
            var expectedAlpha=1-Math.Exp(-combined);
            var alpha=expectedAlpha<LeastOpacity?0:expectedAlpha;
            var rgba=alpha==0?new[]{0d,0,0,0}:new[]{.44*alpha,.30*alpha,.18*alpha,alpha};
            finite&=double.IsFinite(skirt)&&double.IsFinite(combined)&&veil.All(float.IsFinite);
            bounded&=skirt>=0&&skirt<=.075001&&combined>=before-1e-6&&combined<=Thickest+1e-6;
            maxSkirt=Math.Max(maxSkirt,skirt);maximum=Math.Max(maximum,combined);
            maxMirrorError=Math.Max(maxMirrorError,Math.Abs(skirt-mirror));
            maxOpticalError=Math.Max(maxOpticalError,Math.Abs(preCap-combined));
            maxVeilError=Math.Max(maxVeilError,veil.Zip(rgba,(a,b)=>Math.Abs(a-b)).Max());
            if(Math.Abs(x)>=3&&Math.Abs(x)<8.8&&y>=0&&y<2.8&&skirt>0.003&&before<0.002)broadened++;
            if(y>=2.8||y<=-2||Math.Abs(x)>=8.8){if(skirt!=0)above++;}
        }
        var sampleMoment=Moment(8,30);
        var sample=m.Call("dustVeil",[4,0.4f,1],sampleMoment,[0,1,0]);
        replay=sample.SequenceEqual(m.Call("dustVeil",[4,0.4f,1],sampleMoment,[0,1,0]));
        var differing=(from second in new[]{5,8,11,16} from x in new[]{1,2,3,4,5,6} select Math.Abs(m.Call("gustOpticalDepth",[x,0.5f],Moment(4,30))[0]-m.Call("gustOpticalDepth",[x,0.5f],Moment(second,30))[0])).Count(delta=>delta>0.001);
        check("localized low dust is wider than the original column",broadened>10&&maxSkirt>.01&&above==0,$"{broadened} low edge witnesses, {above} outside support, skirt maximum {maxSkirt:F5}");
        check("gust total optical depth bounded by the observed-event ceiling",finite&&bounded&&maxOpticalError<1e-6&&maximum>.06,$"max {maximum:F6}, independent sum/cap error {maxOpticalError:G3}");
        check("gust in world not in screen coordinates",maxMirrorError<1e-5&&replay&&differing>=6,$"mirrored observer error {maxMirrorError:G3}, replay exact {replay}, {differing}/24 moving samples");
        check("gust blends in linear premultiplied RGB, zero outside presence",maxVeilError<1e-5&&m.Call("dustVeil",[3,1,0],sampleMoment,[0,1,0]).All(v=>v==0),$"independent transmission/color error {maxVeilError:G3}");
        var alphaMax=1-Math.Exp(-Thickest);
        var mapped=probeMath.Call("probeVeil",[(float)alphaMax]);
        check("gust probe preserves opacity diagnostic scale", mapped[0]==1 && mapped[2]==1 && mapped[3]==1 && Math.Abs(mapped[1]-1)<1e-5,"same cap and no changed diagnostic encoding");
        WithBroken(folder,"dust-devil.glsl","skirtHeight = 2.8;","skirtHeight = 8.0;",copy=>
        {
            var wrong=new SpirvMath(PilotShaderSources.DustDevilFragment(copy,false,gust:true));
            var lofted=wrong.Call("gustOpticalDepth",[0,4],Moment(4,0))[0];
            check("gust height mutation refused",lofted>.001,"nonzero lifted dust above the certified 2.8 m visual cap");
        });
        WithBroken(folder,"dust-devil.glsl","min(thickestOpticalDepth, columnOpticalDepth(card, moment) + gustOpticalDepth(card, moment))","columnOpticalDepth(card, moment) + gustOpticalDepth(card, moment)",copy=>
        {
            var wrong=new SpirvMath(PilotShaderSources.DustDevilFragment(copy,false,gust:true));
            var escaped=(from t in new[]{1,4,8,15,20} from x in new[]{-3f,0,3} from y in new[]{0f,.25f,1} from angle in new[]{0,60,120,180,240,300} select wrong.Call("combinedOpticalDepth",[x,y],Moment(t,angle))[0]).Max();
            check("gust optical-depth cap mutation refused",escaped>.120001,$"uncapped maximum {escaped:F6}");
        });
    }
    // The two instructions the dust devil added to the interpreter, on values with a known answer.
    private static void Interpreter(Action<string, bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("planetary-dust-math-");
        try
        {
            var path = Path.Combine(folder.FullName, "math.frag");
            File.WriteAllText(path, """
                #version 450
                layout(location = 0) in vec4 v;
                layout(location = 0) out vec4 o;
                float wrapped(float x, float y) { return mod(x, y); }
                float turned(float y, float x) { return atan(y, x); }
                float cappedMagnitude(float x, float y) { return min(abs(x), y); }
                void main() { o = vec4(wrapped(v.x, v.y), turned(v.z, v.w), cappedMagnitude(v.x,v.y), 1.0); }
                """);
            var math = new SpirvMath(ShaderSources.Compile(path, ShaderKind.FragmentShader));
            float One(string name, float a, float b) => math.Call(name, [a], [b])[0];
            check("the interpreter's mod keeps the sign of the divisor", (One("wrapped", -1, 5), One("wrapped", 7, 5), One("wrapped", -10, 5)) == (4, 2, 0), "-1, 7 and -10 over 5");
            check("the interpreter's signed magnitude and minimum", (One("cappedMagnitude",-7,4),One("cappedMagnitude",-3,4),One("cappedMagnitude",2,4))==(4,3,2), "negative, positive, and capped");
            check("the interpreter's atan knows the four quarters",
                new[] { (1f, 1f, 45), (1f, -1f, 135), (-1f, -1f, -135), (-1f, 1f, -45) }.All(q => Math.Abs(One("turned", q.Item1, q.Item2) - double.DegreesToRadians(q.Item3)) < 1e-6), "45, 135, -135 and -45 degrees");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static (byte[] Vertex, byte[] Fragment) Compile(string folder) =>
        (ShaderSources.Compile(PilotShaderSources.PathOf(folder, "dust-devil.vert"), ShaderKind.VertexShader),
            PilotShaderSources.DustDevilFragment(folder, probe: false));

    private static void Contract(byte[] vertex, byte[] fragment)
    {
        var (v, f) = (new SpirvInterface(vertex), new SpirvInterface(fragment));
        v.DustDevilVertex();
        v.PushLayout();
        f.DustDevilFragment();
        f.PushLayout();
    }

    // The first thing that is wrong, or nothing. The first word says which.
    private static string? Fault(SpirvMath card, SpirvMath dust) =>
        CardFault(card) ?? OpacityFault(dust) ?? ProfileFault(dust) ?? SideFault(dust) ?? EdgeFault(card, dust) ?? LightFault(dust);

    // The card against the app's own camera matrices: it faces the eye wherever the eye looks.
    private static string? CardFault(SpirvMath card)
    {
        var devil = DustDevil.OnGround(DustDevil.Read("1", "4")!.Value, (_, _) => -1.5f);
        foreach (var eye in new Vector3[] { new(5, 2, 5), new(150, 30, -90), new(-60, 1, 200) })
        {
            float[]? first = null;
            foreach (var turn in new[] { -0.4f, 0, 0.3f })
            {
                var way = devil.Foot - eye;
                var look = Vector3.Normalize(Vector3.Transform(way, Matrix4x4.CreateRotationY(turn)) with { Y = way.Y + (20 * turn) });
                var projection = Matrix4x4.CreatePerspectiveFieldOfView(0.66f, 16 / 9f, 0.1f, 1200);
                projection.M22 = -projection.M22;
                var m = Matrix4x4.CreateLookTo(eye, look, Vector3.UnitY) * projection;
                var found = card.Call("fromEye", [m.M11, m.M21, m.M31, m.M41], [m.M12, m.M22, m.M32, m.M42], [m.M14, m.M24, m.M34, m.M44], [devil.Foot.X, devil.Foot.Y, devil.Foot.Z]);
                var off = Vector3.Distance(new(found), way);
                if (!(off < 0.02f)) return $"card: the way from the eye {eye} is {off:F3} m off";

                var across = card.Call("cardAcross", [found[0], found[2]]);
                var right = Vector3.Normalize(Vector3.Cross(way, Vector3.UnitY));
                if (!(Math.Abs(across[0] - right.X) < 1e-3 && Math.Abs(across[1] - right.Z) < 1e-3)) return $"card: across is {across[0]:F3}, {across[1]:F3}, not {right.X:F3}, {right.Z:F3}";
                first ??= across;
                if (!(Math.Abs(across[0] - first[0]) < 1e-3 && Math.Abs(across[1] - first[1]) < 1e-3)) return "card: it turns with the head";
            }
        }

        foreach (var corner in devil.Card())
        {
            var meters = card.Call("cardMeters", [corner.Normal.X, corner.Normal.Y]);
            var place = card.Call("cardPlace", [corner.Position.X, corner.Position.Y, corner.Position.Z], [0.6f, -0.8f], meters);
            var up = corner.Normal.Y == 1 ? 40 : -2;
            var expected = devil.Foot + new Vector3(0.6f * 9 * corner.Normal.X, up, -0.8f * 9 * corner.Normal.X);
            if (!(Vector3.Distance(new(place), expected) < 1e-3f)) return $"card: a corner is at {new Vector3(place)}, not {expected}";
        }

        float Shown(float meters) => card.Call("presence", [meters * 0.6f, meters * 0.8f])[0];
        return Shown(0) == 0 && Shown(9.9f) == 0 && Shown(15) is > 0.4f and < 0.6f && Shown(20.1f) == 1 ? null : "card: it does not fade out between 20 and 10 m";
    }

    private static string? OpacityFault(SpirvMath dust)
    {
        foreach (var depth in new[] { 0, 0.01f, 0.06f, 0.12f, 1, 3 })
        {
            var hidden = dust.Call("opacity", [depth])[0];
            if (Math.Abs(hidden - (1 - Math.Exp(-(double)depth))) > 1e-6) return $"opacity: {hidden:F6} at optical depth {depth}, not {1 - Math.Exp(-(double)depth):F6}";
        }

        double thickest = 0;
        foreach (var (at, moment) in Places())
        {
            var depth = dust.Call("columnOpticalDepth", at, moment)[0];
            if (!(depth >= 0)) return $"opacity: optical depth {depth}";
            thickest = Math.Max(thickest, depth);
        }

        return thickest <= Thickest + 1e-6 ? null : $"opacity at the thickest: optical depth {thickest:F3}, more than {Thickest}";
    }

    // Adds up a round column's dust along straight looks at growing distances from its axis.
    private static string? ProfileFault(SpirvMath dust)
    {
        static double Through(double x)
        {
            double sum = 0;
            for (var z = -5.0; z <= 5; z += 0.001) sum += Math.Exp(-2 * ((x * x) + (z * z))) * 0.001;
            return sum;
        }

        var middle = Through(0);
        for (var x = -2.5f; x <= 2.5f; x += 0.125f)
        {
            var expected = Through(x) / middle;
            var found = dust.Call("columnProfile", [x])[0];
            if (Math.Abs(found - expected) > 1e-4) return $"profile: {found:F4} at {x} radii, not {expected:F4}";
        }

        return null;
    }

    // The wisps belong to places around the column. Those places are worked out here with vectors instead of angles.
    private static string? SideFault(SpirvMath dust)
    {
        foreach (var second in Seconds)
        foreach (var up in new[] { 0.5f, 6, 17 })
        for (var degrees = 0; degrees < 360; degrees += 40)
        for (var x = -0.95f; x <= 0.96f; x += 0.38f)
        {
            var (sin, cos) = Math.SinCos(double.DegreesToRadians(degrees));
            var (away, depth) = ((X: sin, Z: -cos), Math.Sqrt(1 - (x * x))); // level, from the eye to the column
            float Wisps(double side) => dust.Call("wisps", [(float)Math.Atan2((x * sin) + (side * depth * away.Z), (x * cos) + (side * depth * away.X))], [up], [second], [Seed])[0];
            var t = Math.Clamp(((Wisps(-1) + Wisps(1)) / 2 - 0.25) / 0.5, 0, 1);
            var expected = 0.25 + (0.75 * t * t * (3 - (2 * t)));
            var found = dust.Call("columnPattern", [x], [up], [second], [Seed], [(float)cos, (float)sin])[0];
            if (Math.Abs(found - expected) > 2e-3) return $"side: pattern {found:F4} from {degrees} degrees at {x:F2} radii, not {expected:F4}";
        }

        // Someone on the other side sees the same column mirrored.
        foreach (var (at, moment) in Places())
        {
            var (here, there) = (dust.Call("columnOpticalDepth", at, moment)[0], dust.Call("columnOpticalDepth", [-at[0], at[1]], [moment[0], moment[1], -moment[2], -moment[3]])[0]);
            if (Math.Abs(here - there) > 2e-4) return $"side: optical depth {here:F4} from here, {there:F4} from the other side";
        }

        return null;
    }

    // No straight edge may show: along all four sides of the card there is no dust left to draw.
    private static string? EdgeFault(SpirvMath card, SpirvMath dust)
    {
        foreach (var second in Seconds)
        for (var degrees = 0; degrees < 360; degrees += 30)
        for (var step = 0; step <= 20; step++)
        foreach (var corner in new float[][] { [-1, step / 20f], [1, step / 20f], [(step / 10f) - 1, 0], [(step / 10f) - 1, 1] })
        {
            var at = card.Call("cardMeters", corner);
            var veil = dust.Call("dustVeil", [at[0], at[1], 1], Moment(second, degrees), [0, 1, 0]);
            if (veil.Any(v => v != 0)) return $"edge: opacity {veil[3]:F4} at {at[0]:F1} m across, {at[1]:F1} m up";
        }

        return null;
    }

    private static string? LightFault(SpirvMath dust)
    {
        float[] Light(double degrees) => dust.Call("dustLight", [(float)Math.Cos(double.DegreesToRadians(degrees)), (float)Math.Sin(double.DegreesToRadians(degrees)), 0]);
        var (night, day) = (Light(-12), Light(20));
        if (night.Any(c => !float.IsFinite(c)) || day.Any(c => !float.IsFinite(c))) return "light: nonfinite sample";
        if (night.Any(c => c > 0.02f)) return $"light: {night[0]:F3} red at night";
        if (day.Zip(Horizon, (d, h) => d >= h).Any(x => x)) return "light: brighter than the day's horizon";
        if (!(day[0] > day[1] && day[1] > day[2] && Light(5)[0] < day[0] && Light(5)[0] > night[0])) return "light: not warm, or not dimmer with a lower sun";

        foreach (var (at, moment) in Places())
        {
            var veil = dust.Call("dustVeil", [at[0], at[1], 1], moment, [0.94f, 0.342f, 0]);
            var hidden = 1 - Math.Exp(-(double)dust.Call("columnOpticalDepth", at, moment)[0]);
            if (!double.IsFinite(hidden) || veil.Any(v => !float.IsFinite(v))) return "veil: nonfinite sample";
            if (hidden < LeastOpacity - 1e-6 ? veil.Any(v => v != 0) : hidden > LeastOpacity + 1e-6 && Math.Abs(veil[3] - hidden) > 1e-6) return $"veil: opacity {veil[3]:F4}, not {hidden:F4}";
            for (var c = 0; c < 3; c++)
                if (Math.Abs(veil[c] - (day[c] * veil[3])) > 1e-6) return $"veil: light {veil[c]:F4}, not {day[c] * veil[3]:F4}";
        }

        return dust.Call("dustVeil", [0, 2, 0], Moment(4, 0), [0, 1, 0]).All(v => v == 0) ? null : "veil: drawn with no presence";
    }

    // How much there is to see, over the whole card at five seconds from six sides.
    private static void Amounts(SpirvMath dust, Action<string, bool, string> check)
    {
        var veils = Places().Select(p => (p.At, p.Moment, Veil: dust.Call("dustVeil", [p.At[0], p.At[1], 1], p.Moment, [0.94f, 0.342f, 0]))).ToArray();
        var most = veils.Max(v => v.Veil[3]);
        check("at the most, the column hides a little of what is behind it", most is > 0.08f and <= 0.1131f, $"opacity {most:F4}; exp(-0.12) leaves {Math.Exp(-Thickest):F4}");

        var narrow = Enumerable.Range(0, 41).Select(up => 2 * dust.Call("columnRadius", [up])[0]).ToArray();
        check("the visible width stays within the 2 to 11 m reported", narrow.Min() >= 2 && narrow.Max() <= 11, $"{narrow.Min():F1} to {narrow.Max():F1} m");

        int Steps(double[] behind) => veils.Max(v => Enumerable.Range(0, 3).Max(c => Math.Abs(Encoded(v.Veil[c] + ((1 - v.Veil[3]) * behind[c])) - Encoded(behind[c]))));
        var (ground, sky) = (Steps(Ground), Steps(Horizon));
        check("faint but visible on lit ground and on the day's horizon", ground is >= 3 and <= 14 && sky is >= 3 and <= 14, $"at most {ground} and {sky} of 255 on screen, sun 20 degrees up");

        var pattern = Enumerable.Range(0, 400).Select(i => dust.Call("columnPattern", [((i % 20) / 10f) - 0.95f], [i / 20], [4], [Seed], [1, 0])[0]).ToArray();
        check("the dust is uneven", pattern.Min() < 0.45f && pattern.Max() > 0.8f, $"{pattern.Min():F2} to {pattern.Max():F2} of the bell curve");

        float[] still = dust.Call("dustVeil", [0.5f, 6, 1], Moment(4, 0), [0, 1, 0]);
        var moved = Enumerable.Range(0, 30).Count(up => Math.Abs(dust.Call("columnOpticalDepth", [0.5f, up], Moment(4, 0))[0] - dust.Call("columnOpticalDepth", [0.5f, up], Moment(16, 0))[0]) > 0.005);
        check("a second always gives the same dust, another second does not", still.SequenceEqual(dust.Call("dustVeil", [0.5f, 6, 1], Moment(4, 0), [0, 1, 0])) && moved > 5, $"{moved} of 30 heights differ between seconds 4 and 16");
    }

    private static IEnumerable<(float[] At, float[] Moment)> Places()
    {
        foreach (var second in Seconds)
        for (var degrees = 0; degrees < 360; degrees += 60)
        for (var up = -1.5f; up < 40; up += 2.75f)
        for (var x = -8.5f; x < 9; x += 0.85f)
            yield return ([x, up], Moment(second, degrees));
    }

    private static float[] Moment(float second, double degrees)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(degrees));
        return [second, Seed, (float)cos, (float)sin];
    }

    private static int Encoded(double linear) =>
        (int)Math.Round(255 * (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(Math.Min(linear, 1), 1 / 2.4)) - 0.055));

    private static void WithBroken(string folder, string file, string line, string broken, Action<string> run)
    {
        var copy = Directory.CreateTempSubdirectory("planetary-dust-");
        try
        {
            Directory.CreateDirectory(Path.Combine(copy.FullName, "pilot"));
            foreach (var source in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder, "pilot"))))
                File.Copy(source, Path.Combine(copy.FullName, Path.GetRelativePath(folder, source)));
            var path = PilotShaderSources.PathOf(copy.FullName, file);
            var text = File.ReadAllText(path).ReplaceLineEndings("\n");
            if (!text.Contains(line, StringComparison.Ordinal)) throw new InvalidOperationException($"Missing line to break: {line}");
            File.WriteAllText(path, text.Replace(line, broken, StringComparison.Ordinal));
            run(copy.FullName);
        }
        finally
        {
            copy.Delete(recursive: true);
        }
    }

    // For the eye only, on request: opacity at seconds 4, 10.5 and 17 with white as the most there can be. It is about
    // nine times as strong as in the app, has no ground or sky, and is not a GPU picture.
    private static void Preview(SpirvMath dust, string path)
    {
        const int wide = 180, high = 420;
        const float size = 0.1f; // metres per pixel
        float[] seconds = [4, 10.5f, 17];
        var pixels = new byte[wide * seconds.Length * high * 4];
        Parallel.For(0, high, row =>
        {
            for (var i = 0; i < wide * seconds.Length; i++)
            {
                var veil = dust.Call("dustVeil", [((i % wide) + 0.5f - (wide / 2)) * size, 40 - ((row + 0.5f) * size), 1], Moment(seconds[i / wide], 10), [0, 1, 0]);
                pixels.AsSpan(((row * wide * seconds.Length) + i) * 4, 4).Fill((byte)Math.Round(255 * veil[3] / (1 - Math.Exp(-Thickest))));
            }
        });
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Png.Save(path, pixels, wide * seconds.Length, high);
        Console.WriteLine($"PREVIEW {path}: opacity only, contrast raised about nine times, from the CPU");
    }
}

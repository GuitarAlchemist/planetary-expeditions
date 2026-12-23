using System.Runtime.InteropServices;
using PlanetaryExpeditions;

/// <summary>Runs mars-clouds.glsl on the CPU against a separate ray and sphere calculation, then breaks it on purpose.</summary>
internal static class MarsCloudCheck
{
    private const double Radius = 3389.5, Height = 45; // km, repeated here so that the shader does not check itself
    private const double ClearOfTheEdge = 0.2; // degrees; the sun's disc is half out of sight within 0.175 of the limit

    public static void Run(string folder, Action<string, bool, string> check)
    {
        foreach (var sky in new[] { PilotShaderSources.CloudySky, PilotShaderSources.CloudProbe })
        {
            var contract = new SpirvInterface(Compile(folder, sky));
            contract.TerrainFragment("v");
            contract.PushLayout();
        }

        check("the cloud and probe skies use the same inputs, shadow map and push constants", true, "nothing added to the contract with C#");

        var compiled = Compile(folder, PilotShaderSources.CloudySky);
        var shader = new SpirvMath(compiled);
        Refusal("unknown extended instruction set", 12, words => words[3] = uint.MaxValue);
        Refusal("unsupported variable storage", 59, words => words[3] = 0);
        Refusal("uninitialized local read", 62, words => words[0] = (words[0] & 0xffff0000) | 247);

        void Refusal(string name, uint opcode, Action<uint[]> change)
        {
            var words = MemoryMarshal.Cast<byte, uint>(compiled).ToArray();
            for (var i = 5; i < words.Length; i += (int)(words[i] >> 16))
            {
                if ((words[i] & 0xffff) != opcode) continue;
                // Mutate every occurrence of the selected instruction so one on the exercised path is reached.
                var instruction = words[i..(i + (int)(words[i] >> 16))];
                change(instruction);
                instruction.CopyTo(words, i);
            }
            var refused = false;
            try { new SpirvMath(MemoryMarshal.AsBytes(words.AsSpan()).ToArray()).Call("cloudPoint", Look(90, 0)); }
            catch (NotSupportedException) { refused = true; }
            check($"interpreter refuses {name}", refused, "mutated compiled instruction");
        }
        var overhead = shader.Call("cloudPoint", Look(90, 0));
        check("the sheet is 45 km overhead", Math.Abs(overhead[1] - Radius - Height) < 0.001, $"{overhead[1] - Radius:F4} km");
        var wrong = LightingError(shader);
        check("direct light on the sheet matches the separate calculation", wrong is null, wrong ?? "4 overhead suns, then 29 looks in 4 directions under 121 suns");

        double lit = -5, dark = -15; // halve the interval until the sun is half hidden overhead
        while (lit - dark > 1e-4)
        {
            var middle = (lit + dark) / 2;
            if (Direct(shader, 90, 0, middle) > 0.5) lit = middle; else dark = middle;
        }

        check("overhead, the direct light goes out at the geometric limit", Math.Abs(lit + 9.285) < 0.01, $"{lit:F3} degrees");
        Amounts(shader, check);

        Mutant("a cutoff at the ground's own sunset", "float sunSine = dot(normalize(point), toSun);\n    return smoothstep(limbSine - sunHalfWidthSine, limbSine + sunHalfWidthSine, sunSine);", "return step(0.0, toSun.y);", "sun -5");
        Mutant("clouds that are always lit", "return smoothstep(limbSine - sunHalfWidthSine, limbSine + sunHalfWidthSine, sunSine);", "return 1.0;", "sun -10");
        Mutant("one switch for the whole sky", "dot(normalize(point), toSun)", "toSun.y", "look");

        void Mutant(string name, string line, string broken, string expected)
        {
            var copy = Directory.CreateTempSubdirectory("planetary-clouds-");
            try
            {
                Directory.CreateDirectory(Path.Combine(copy.FullName, "pilot"));
                foreach (var file in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder, "pilot"))))
                    File.Copy(file, Path.Combine(copy.FullName, Path.GetRelativePath(folder, file)));
                var path = PilotShaderSources.PathOf(copy.FullName, "mars-clouds.glsl");
                var source = File.ReadAllText(path).ReplaceLineEndings("\n");
                if (!source.Contains(line, StringComparison.Ordinal)) throw new InvalidOperationException($"Missing line to break: {line}");
                File.WriteAllText(path, source.Replace(line, broken, StringComparison.Ordinal));
                var error = LightingError(new SpirvMath(Compile(copy.FullName, PilotShaderSources.CloudySky)));
                check($"{name}: refused", error?.StartsWith(expected, StringComparison.Ordinal) == true, error ?? "accepted");
            }
            finally
            {
                copy.Delete(recursive: true);
            }
        }
    }

    private static byte[] Compile(string folder, string sky) =>
        PilotShaderSources.Terrain(folder, dust: false, grain: false, atmosphere: true, cloudSky: sky);

    // The first place where the shader and the calculation disagree about direct light, or nothing.
    private static string? LightingError(SpirvMath shader)
    {
        foreach (var (sun, expected) in new[] { (5, 1), (-5, 1), (-9, 1), (-10, 0) })
        {
            if (Direct(shader, 90, 0, sun) is var light && light != expected) return $"sun {sun} degrees, overhead: direct light {light}, not {expected}";
        }

        for (var look = 5; look <= 89; look += 3)
        for (var turn = 0; turn < 360; turn += 90)
        for (var sun = -20.0; sun <= 10; sun += 0.25)
        {
            var past = DegreesPastTheEdge(look, turn, sun);
            if (Math.Abs(past) < ClearOfTheEdge) continue;
            var light = Direct(shader, look, turn, sun);
            if (light != (past > 0 ? 1 : 0)) return $"look {look} degrees up, {turn} from the sun, sun {sun}: direct light {light}, {past:F2} degrees past the edge";
        }

        return null;
    }

    // How far the sun stands above Mars's edge at the place looked at. Angles at the center of Mars, in double
    // precision: another way to the answer than the shader's distance along the look.
    private static double DegreesPastTheEdge(double look, double turn, double sun)
    {
        var up = double.DegreesToRadians(look);
        var away = (Math.PI / 2) - up - Math.Asin(Radius * Math.Cos(up) / (Radius + Height)); // angle from the eye to that place
        var s = double.DegreesToRadians(sun);
        var sine = (Math.Cos(away) * Math.Sin(s)) + (Math.Sin(away) * Math.Cos(s) * Math.Cos(double.DegreesToRadians(turn)));
        return double.RadiansToDegrees(Math.Asin(sine) + Math.Acos(Radius / (Radius + Height)));
    }

    // Bounds on what the sheet adds, over the whole sky and the suns that matter.
    private static void Amounts(SpirvMath shader, Action<string, bool, string> check)
    {
        double[] suns = [5, -5, -10];
        foreach (var (sun, least, most, steps, still) in suns.AsParallel().AsOrdered().Select(Added).ToArray())
        {
            check($"sun {sun}: the sheet only adds a little light", least >= 0 && most is > 0.005f and < 0.06f && still > 0.1,
                $"at most {most:F3} linear, {steps} of 255 on screen; {100 * still:F0}% of the sky moves by less than 2");
        }

        (double Sun, float Least, float Most, int Steps, double Still) Added(double sun)
        {
            float most = 0, least = float.MaxValue;
            int clear = 0, looks = 0, steps = 0;
            for (var look = 2; look <= 88; look += 2)
            for (var turn = 0; turn < 360; turn += 5)
            {
                var (direction, toSun) = (Look(look, turn), Look(sun, 0));
                var (plain, cloudy) = (shader.Call("dustySky", direction, toSun), shader.Call("cloudySky", direction, toSun));
                for (var c = 0; c < 3; c++)
                {
                    most = Math.Max(most, cloudy[c] - plain[c]);
                    least = Math.Min(least, cloudy[c] - plain[c]);
                    steps = Math.Max(steps, Encoded(cloudy[c]) - Encoded(plain[c]));
                }

                looks++;
                if (Encoded(cloudy[1]) - Encoded(plain[1]) < 2) clear++;
            }

            return (sun, least, most, steps, (double)clear / looks);
        }

        var level = new[] { -90.0, -10, 0 }.SelectMany(look => new[] { 0.0, 90, 180 }.Select(turn => Look(look, turn)));
        check("at and below the horizon the sky keeps its exact color",
            level.All(d => shader.Call("cloudySky", d, Look(-5, 0)).SequenceEqual(shader.Call("dustySky", d, Look(-5, 0)))), "9 looks, same bits");

        // Overhead with the sun 10 degrees down the direct part is gone; what is left is the share of the sky's light.
        float[] sky = [0.1f, 0.2f, 0.3f];
        var night = shader.Call("cloudLight", shader.Call("cloudPoint", Look(90, 0)), Look(90, 0), Look(-10, 0), sky);
        var dawn = shader.Call("cloudLight", shader.Call("cloudPoint", Look(90, 0)), Look(90, 0), Look(-5, 0), sky);
        check("without direct light the diffuse part stays", night.Zip(sky, (l, s) => Math.Abs(l - (0.3f * s)) < 1e-6f).All(x => x) && dawn[0] > night[0] + 0.1f,
            $"red {night[0]:F3} at -10 degrees, {dawn[0]:F3} at -5");
    }

    private static float Direct(SpirvMath shader, double look, double turn, double sun) =>
        shader.Call("sunOnCloud", shader.Call("cloudPoint", Look(look, turn)), Look(sun, 0))[0];

    // A unit vector with y up, turned from the sun's side.
    private static float[] Look(double up, double turn)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(up));
        var (across, towards) = Math.SinCos(double.DegreesToRadians(turn));
        return [(float)(cos * towards), (float)sin, (float)(cos * across)];
    }

    private static int Encoded(float linear) =>
        (int)Math.Round(255 * (linear <= 0.0031308f ? 12.92 * linear : (1.055 * Math.Pow(Math.Min(linear, 1), 1 / 2.4)) - 0.055));
}

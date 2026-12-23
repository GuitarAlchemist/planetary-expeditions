using System.Globalization;
using System.Numerics;
using Brutal.ShaderCApi;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

/// <summary>
/// Runs solar-disc.vert's functions on the CPU with the light matrix the app would send, against directions and sizes worked
/// out separately from the scene's azimuth and elevation. Then breaks the shader on purpose. No picture is drawn here.
/// </summary>
internal static class SolarDiscCheck
{
    // Degrees. The disc is 0.35 wide, so an error this small moves it by a thousandth of its width.
    private const double DirectionError = 0.0004, SizeError = 0.0001;

    private static readonly LightingSettings[] Suns =
    [
        new(280, 20), new(280, 2), new(95, -5), new(0, 0), new(180, 45), new(33, 81.8), new(33, 82), new(12, 90), new(12, -90),
        new(138, 38), new(100, 12), // the moons' two suns, MoonDestinationPilot.Sun
    ];

    public static void Run(string folder, Action<string, bool, string> check)
    {
        var path = PilotShaderSources.PathOf(folder, "solar-disc.vert");
        var compiled = ShaderSources.Compile(path, ShaderKind.VertexShader);
        new SpirvInterface(compiled).PushLayout();
        check("the solar disc uses the same push constants", true, "nothing added to the contract with C#");

        var shader = new SpirvMath(compiled);
        var width = 2 * double.RadiansToDegrees(SolarDisc.AngularRadius(SolarDisc.MeanDistanceKm));
        check("the disc is 0.350 degrees wide at 1.524 AU", Math.Abs(width - 0.3497) < 0.0001, $"{width:F5} degrees");
        var wrong = Disagreement(shader, sun => sun);
        check("the disc's center and rim follow the light of the scene", wrong is null, wrong ?? $"{Suns.Length} suns, 2 places, 16 points of the rim");

        Mutant("the disc opposite the sun", "return -normalize(lightDepth);", "return normalize(lightDepth);", "direction");
        Mutant("the disc mirrored from east to west", "return -normalize(lightDepth);", "return -normalize(lightDepth * vec3(-1.0, 1.0, 1.0));", "direction");
        Mutant("the sun's diameter taken for its radius", "solarRadiusKm = 695700.0", "solarRadiusKm = 1391400.0", "size");
        Mutant("the sun seen from Earth's distance", "1.524 * 149597870.7", "149597870.7", "size");
        var stale = Disagreement(shader, sun => sun with { Azimuth = sun.Azimuth + 0.5 });
        check("a disc that stays behind when the light moves by half a degree: refused", stale?.StartsWith("direction", StringComparison.Ordinal) == true, stale ?? "accepted");

        OnScreen(shader, check);
        Air(shader, folder, check);
        Inputs(check);

        void Mutant(string name, string line, string broken, string expected)
        {
            var mutant = ShaderSources.Compile(path, ShaderKind.VertexShader, source => source.Contains(line, StringComparison.Ordinal)
                ? source.Replace(line, broken, StringComparison.Ordinal)
                : throw new InvalidOperationException($"Missing line to break: {line}"));
            var error = Disagreement(new SpirvMath(mutant), sun => sun);
            check($"{name}: refused", error?.StartsWith(expected, StringComparison.Ordinal) == true, error ?? "accepted");
        }
    }

    // The first sun the shader puts in the wrong place or draws at the wrong size, or nothing. Lit changes the sun that
    // reaches the shader, but not the one expected.
    private static string? Disagreement(SpirvMath shader, Func<LightingSettings, LightingSettings> lit)
    {
        var radius = double.RadiansToDegrees(SolarDisc.AngularRadius(SolarDisc.MeanDistanceKm));
        foreach (var sun in Suns)
        foreach (var (center, size) in new[] { (Vector3.Zero, 150f), (new Vector3(700, -20, 500), 400f) })
        {
            var toSun = shader.Call("towardsSun", LightDepth(lit(sun), center, size));
            var off = Degrees(toSun, Expected(sun));
            if (!double.IsFinite(off) || off > DirectionError) return $"direction for azimuth {sun.Azimuth}, elevation {sun.Elevation}: {off:F4} degrees off";
            for (var i = 0; i < 16; i++)
            {
                var (y, x) = MathF.SinCos(MathF.Tau * i / 16);
                var rim = Degrees(shader.Call("sunRay", toSun, [x, y]), [.. toSun.Select(v => (double)v)]);
                if (!double.IsFinite(rim) || Math.Abs(rim - radius) > SizeError) return $"size for azimuth {sun.Azimuth}, elevation {sun.Elevation}: radius {rim:F5} degrees, not {radius:F5}";
            }
        }

        return null;
    }

    // Through the app's camera matrix: the same steps as Program.ViewProjection, which needs a window's stage.
    private static void OnScreen(SpirvMath shader, Action<string, bool, string> check)
    {
        var sun = new LightingSettings(280, 20);
        var toSun = shader.Call("towardsSun", LightDepth(sun, Vector3.Zero, 150));
        double worst = 0;
        foreach (var field in new[] { 60, 57, 49, 45, 38, 4 })
        {
            var widths = new List<string>();
            foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (2560, 1440), (3840, 2160) })
            {
                var look = Geometry.SunDirection(new(280 + (field / 8.0), 20 - (field / 8.0)));
                var camera = Camera(look, field, width, height);
                var at = SolarDisc.Screen(sun, look, double.DegreesToRadians(field), width, height)!.Value;
                var middle = Pixel(shader, toSun, camera, 0, 0, width, height)!.Value;
                worst = Math.Max(worst, Math.Max(Math.Abs(middle.X - at.X), Math.Abs(middle.Y - at.Y)));

                var rim = Enumerable.Range(0, 360).Select(i => MathF.SinCos(MathF.Tau * i / 360))
                    .Select(p => Pixel(shader, toSun, camera, p.Cos, p.Sin, width, height)!.Value)
                    .Select(p => 2 * Math.Sqrt(Math.Pow(p.X - at.X, 2) + Math.Pow(p.Y - at.Y, 2))).ToArray();
                // Allow a hundredth of a pixel, or 1% through a long lens, for single precision.
                double Allowed(double size) => 0.01 + (0.01 * size);
                check($"{field} degrees, {width}x{height}: the rim has the expected widths",
                    Math.Abs(rim.Min() - at.Narrow) < Allowed(at.Narrow) && Math.Abs(rim.Max() - at.Wide) < Allowed(at.Wide),
                    string.Create(CultureInfo.InvariantCulture, $"{rim.Min():F2} by {rim.Max():F2} pixels"));
                widths.Add(string.Create(CultureInfo.InvariantCulture, $"{height}p {SolarDisc.Screen(sun, Geometry.SunDirection(sun), double.DegreesToRadians(field), width, height)!.Value.Narrow:F2}"));
            }

            Console.WriteLine($"INFO disc in the middle of a view {field} degrees high, in pixels: {string.Join(", ", widths)}");
        }

        check("the disc's center lands on the expected pixel", worst < 0.05, $"at most {worst:F4} pixels off");

        var away = Geometry.SunDirection(new(100, -20));
        var behind = Camera(away, 45, 1280, 720);
        check("a sun behind the eye has no place on screen",
            SolarDisc.Screen(sun, away, Math.PI / 4, 1280, 720) is null
            && SolarDisc.Vertices(atmosphere: false).All(v => Pixel(shader, toSun, behind, v.Position.X, v.Position.Y, 1280, 720) is null), "all 12 corners have w < 0");
    }

    private static void Air(SpirvMath shader, string folder, Action<string, bool, string> check)
    {
        // Rim points above level ground. The fragment shader hides the rest at Jezero.
        int Above(double elevation)
        {
            var toSun = shader.Call("towardsSun", LightDepth(new(95, elevation), Vector3.Zero, 150));
            return Enumerable.Range(0, 64).Count(i => MathF.SinCos(MathF.Tau * (i + 0.5f) / 64) is var p && shader.Call("sunRay", toSun, [p.Cos, p.Sin])[1] >= 0);
        }

        var heights = new[] { 0.2, 0.1, 0.0, -0.1, -0.2 };
        var above = heights.Select(Above).ToArray();
        check("the disc sets over a third of a degree, not at once", above[0] == 64 && above[2] == 32 && above[4] == 0 && above[1] > 32 && above[3] is > 0 and < 32,
            $"{string.Join(", ", above)} of 64 rim points up at {string.Join(", ", heights.Select(h => h.ToString(CultureInfo.InvariantCulture)))} degrees");

        var quads = SolarDisc.Vertices(atmosphere: true);
        var (moon, jezero) = (quads[0].Color, quads[SolarDisc.VerticesPerPlace].Color);
        float Light(double elevation, Vector3 air) => shader.Call("sunlight", [(float)Math.Sin(double.DegreesToRadians(elevation))], [air.X], [air.Y])[0];
        var bare = 1 / Math.Pow(Math.Sin(SolarDisc.AngularRadius(SolarDisc.MeanDistanceKm)), 2);
        check("without air the sun is as bright at every height", new[] { -30.0, 0, 20, 90 }.All(e => Math.Abs((Light(e, moon) / bare) - 1) < 1e-4), $"{bare:F0} times white");
        var dusty = new[] { 90.0, 20, 5, 2, 1, 0 }.Select(e => Light(e, jezero)).ToArray();
        check("dust dims a lower sun more", dusty.Zip(dusty.Skip(1)).All(p => p.First > p.Second) && dusty[0] < bare, string.Join(", ", dusty.Select(v => v.ToString("G3", CultureInfo.InvariantCulture))));
        check("the sun still shows white 2 degrees up, and paler on the horizon", dusty[3] > 1 && dusty[5] is > 0.2f and < 1, $"{dusty[3]:F1} and {dusty[5]:F2} times white");
        check("the first quad is for the moons, the second for Jezero", quads.Length == 2 * SolarDisc.VerticesPerPlace
            && quads.Take(SolarDisc.VerticesPerPlace).All(v => v.Color == Vector3.Zero) && quads.Skip(SolarDisc.VerticesPerPlace).All(v => v.Color == jezero && v.Color.Z == 1), "air and horizon only at Jezero");

        var dust = File.ReadAllText(PilotShaderSources.PathOf(folder, "mars-atmosphere.glsl"));
        check("the sky and the disc share one amount of dust",
            dust.Contains(FormattableString.Invariant($"const float dustOpticalDepth = {SolarDisc.DustOpticalDepth:0.0};"), StringComparison.Ordinal)
            && dust.Contains(FormattableString.Invariant($"const float dustScaleHeightMeters = {SolarDisc.DustScaleHeightMeters:0.0};"), StringComparison.Ordinal), "read from mars-atmosphere.glsl");
    }

    private static void Inputs(Action<string, bool, string> check)
    {
        check("the disc is off unless asked for", !SolarDisc.Enabled(null) && !SolarDisc.Enabled("") && !SolarDisc.Enabled("0") && SolarDisc.Enabled("1"), "unset, empty and 0 are off; 1 is on");
        foreach (var value in new[] { "true", "2", " 1", "probe" })
            check($"{SolarDisc.Variable}='{value}' is refused", Throws<InvalidDataException>(() => SolarDisc.Enabled(value)), "no guess");
        foreach (var distance in new[] { 0, SolarDisc.SunRadiusKm, double.NaN, double.PositiveInfinity })
            check($"a distance of {distance} km is refused", Throws<ArgumentOutOfRangeException>(() => SolarDisc.AngularRadius(distance)), "no size");
        check("a light without direction is refused", Throws<ArgumentException>(() => SolarDisc.Direction(default)) && Throws<ArgumentException>(() => SolarDisc.Direction(new Matrix4x4 { M13 = float.NaN })), "zero and NaN");
        check("invalid projection is refused", Throws<InvalidDataException>(() => SolarDisc.Screen(new(280,20), Vector3.Zero, Math.PI/4,1280,720)) && Throws<InvalidDataException>(() => SolarDisc.Screen(new(280,20), Vector3.UnitY, Math.PI/4,1280,720)) && Throws<InvalidDataException>(() => SolarDisc.Screen(new(280,20), Vector3.UnitX, double.NaN,1280,720)), "zero/vertical camera or invalid field");
    }

    // The push constant exactly as VulkanRenderer.DrawFrame fills it.
    private static float[] LightDepth(LightingSettings sun, Vector3 center, float radius)
    {
        var view = Geometry.SunView(sun, center, radius);
        return [view.M13, view.M23, view.M33];
    }

    // Written out again in double precision, so that Geometry does not check itself: x east, y up, z south.
    private static double[] Expected(LightingSettings sun)
    {
        var (azimuth, elevation) = (sun.Azimuth * Math.PI / 180, sun.Elevation * Math.PI / 180);
        return [Math.Sin(azimuth) * Math.Cos(elevation), Math.Sin(elevation), -Math.Cos(azimuth) * Math.Cos(elevation)];
    }

    // From the cross product: an arc cosine loses angles this small.
    private static double Degrees(float[] a, double[] b)
    {
        var (x, y, z) = ((a[1] * b[2]) - (a[2] * b[1]), (a[2] * b[0]) - (a[0] * b[2]), (a[0] * b[1]) - (a[1] * b[0]));
        return Math.Atan2(Math.Sqrt((x * x) + (y * y) + (z * z)), (a[0] * b[0]) + (a[1] * b[1]) + (a[2] * b[2])) * 180 / Math.PI;
    }

    private static Matrix4x4 Camera(Vector3 look, double field, int width, int height)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView((float)double.DegreesToRadians(field), width / (float)height, 0.1f, 60_000);
        projection.M22 = -projection.M22;
        return Matrix4x4.CreateLookTo(new Vector3(5, 2, 5), look, Vector3.UnitY) * projection;
    }

    private static (double X, double Y)? Pixel(SpirvMath shader, float[] toSun, Matrix4x4 camera, float x, float y, int width, int height)
    {
        var ray = shader.Call("sunRay", toSun, [x, y]);
        var clip = Vector4.Transform(new Vector4(ray[0], ray[1], ray[2], 0), camera);
        return clip.W > 0 ? (((clip.X / clip.W) + 1.0) * width / 2, ((clip.Y / clip.W) + 1.0) * height / 2) : null;
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }
}

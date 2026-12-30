using System.Text.Json;
using PlanetaryExpeditions;

/// <summary>
/// The two fragment shaders of every place with bricks, compiled as the app compiles them: what they really read, against what
/// the renderer binds. No window, no GPU. PLANETARY_SITE_SPIRV=<folder> also writes them there, for spirv-val or any other reader.
/// </summary>
internal static class SiteShaders
{
    // What VulkanRenderer.SiteBricks.cs binds: the shadow map, then the three maps of the place. All combined image samplers.
    private static readonly string[] Bound = ["set 0 binding 0: 2D depth", "set 1 binding 0: 2D array", "set 1 binding 1: 2D array", "set 1 binding 2: 2D array"];
    // With the detail seen in the photo, the measured ground has a set of its own: VulkanRenderer.SiteMeasured.cs.
    private static readonly string[] BoundWithDetail = [.. Bound, "set 2 binding 0: 2D array", "set 2 binding 1: 2D array"];
    private static readonly (string Look, string Blend)[] Looks = [("ground", "siteSurface(litTerrain,n,toSun,visibility,sky)"), ("stones", "standingStone(n,toSun,visibility,sky)")];

    /// <summary>Needs the shaders alone: settings that nobody measured, once with every newer one absent and once with all of them.</summary>
    public static void MadeUp(string shaders, Action<string, bool, string> check)
    {
        check("what is bound passes", Same(Bound), "");
        foreach (var (what, read) in new (string, string[])[]
        {
            ("a shader that reads nothing", []), ("one that lacks a map", Bound[..^1]), ("one that names a map twice", [.. Bound, Bound[^1]]), ("one map twice in place of another", [.. Bound[..^1], Bound[^2]]),
            ("one that reads a map more", [.. Bound, "set 1 binding 3: 2D array"]), ("a plain picture where an array is bound", [.. Bound[..^1], "set 1 binding 2: 2D"]), ("another set", [Bound[0], .. Bound[1..].Select(b => b.Replace("set 1", "set 2"))]),
        }) check($"{what} is refused", !Same(read), string.Join("; ", read));

        foreach (var (id, newer) in new[] { ("made up, older settings", false), ("made up, every setting", true) })
        {
            var constants = new Dictionary<string, object> { ["SITE_WIND"] = new[] { 1f, 0f }, ["SITE_START"] = new[] { 0f, 0f } };
            foreach (var name in SiteBricks.Colors) constants[name] = new[] { .5f, .4f, .3f };
            foreach (var name in SiteBricks.Numbers.Concat(newer ? SiteBricks.Newer : [])) constants[name] = 1f;
            using var file = JsonDocument.Parse(JsonSerializer.Serialize(new { constants }));
            var glsl = SiteBricks.Settings(file.RootElement, out _);
            Check(id, glsl, shaders, check, "const vec3 SOL_SLAB = vec3(0.3);\nconst vec3 SOL_SAND = vec3(0.2);\nconst float SOL_SHARE = 0.5;\nconst int SOL_STATES = 0;\n");
            // The witness: the same bricks as the picture study compiles them, with plain pictures that the app never binds.
            var study = glsl.Replace("#define SITE_IN_ENGINE\n", "", StringComparison.Ordinal);
            foreach (var (look, blend) in Looks)
            {
                var read = Read(PilotShaderSources.SiteTerrain(shaders, study, blend, false));
                check($"{id}: the {look} shader of the picture study is refused", study != glsl && !Same(read), string.Join("; ", read));
            }
        }
    }

    // The app compiles without optimizing, so both name all four, also the map of stones that a stone's own look never asks for.
    // Vulkan would let a shader read less than is bound. This does not: the app's own never do, and a shader that lost a map would pass unseen.
    private static bool Same(string[] read) => read.SequenceEqual(Bound, StringComparer.Ordinal);

    public static void Check(string id, string glsl, string shaders, Action<string, bool, string> check, string? measured = null)
    {
        foreach (var air in new[] { false, true })
        {
            if (measured is not null)
            {
                var read = Read(PilotShaderSources.SiteTerrain(shaders, glsl + measured, "measuredGround(n,toSun,visibility,sky)", air, VulkanRenderer.MeasuredInclude(false)));
                check($"{id}: the shader of ground measured in a rover's photos reads what is bound{(air ? ", in the air of Mars" : "")}", Same(read), string.Join("; ", read));
                if (measured.Contains("SOL_FINE", StringComparison.Ordinal)) throw new InvalidOperationException($"run this without {MeasuredGround.DetailVariable}: it is tried here both ways");
                var sharp = Read(PilotShaderSources.SiteTerrain(shaders, glsl + measured + "const vec4 SOL_FINE = vec4(0, 0, 8, 0.004);\nconst vec4 SOL_SEEN = vec4(0, 0, 32, 0.02);\nconst float SOL_SOWN = 1.0;\n", "measuredGround(n,toSun,visibility,sky)", air, VulkanRenderer.MeasuredInclude(true)));
                check($"{id}: the same with the detail seen in the photo{(air ? ", in the air of Mars" : "")}", sharp.SequenceEqual(BoundWithDetail, StringComparer.Ordinal), string.Join("; ", sharp));
            }

            foreach (var (look, blend) in Looks)
            {
                var code = PilotShaderSources.SiteTerrain(shaders, glsl, blend, air);
                var read = Read(code);
                check($"{id}: the {look} shader reads what is bound{(air ? ", in the air of Mars" : "")}", Same(read), string.Join("; ", read));
                if (Environment.GetEnvironmentVariable("PLANETARY_SITE_SPIRV") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"{id}-{look}{(air ? "-air" : "")}.spv"), code);
            }
        }
    }

    public static string[] Read(byte[] code)
    {
        var words = new uint[code.Length / 4];
        Buffer.BlockCopy(code, 0, words, 0, words.Length * 4);
        if (words.Length < 6 || words[0] != 0x07230203) throw new InvalidDataException("not SPIR-V");
        var (types, sets, bindings, variables) = (new Dictionary<uint, uint[]>(), new Dictionary<uint, uint>(), new Dictionary<uint, uint>(), new List<(uint Type, uint Id)>());
        for (var i = 5; i < words.Length;)
        {
            var (op, length) = (words[i] & 0xffff, (int)(words[i] >> 16));
            if (length == 0 || i + length > words.Length) throw new InvalidDataException("cut SPIR-V");
            var a = words[(i + 1)..(i + length)];
            if (op is 25 or 27 or 32) types[a[0]] = [op, .. a[1..]]; // image, sampled image, pointer
            if (op == 71 && a[1] == 34) sets[a[0]] = a[2];
            if (op == 71 && a[1] == 33) bindings[a[0]] = a[2];
            if (op == 59 && a[2] == 0) variables.Add((a[0], a[1])); // resources only
            i += length;
        }

        return [.. variables.Select(v =>
        {
            var target = types[v.Type][2];
            var image = types.TryGetValue(target, out var combined) && combined[0] == 27 ? types[combined[1]] : null;
            var kind = image is null ? "not a combined sampler" : $"{(image[2] == 1 ? "2D" : $"dimension {image[2]}")}{(image[4] == 1 ? " array" : "")}{(image[3] == 1 ? " depth" : "")}";
            return $"set {sets.GetValueOrDefault(v.Id, 99u)} binding {bindings.GetValueOrDefault(v.Id, 99u)}: {kind}";
        }).Order(StringComparer.Ordinal)];
    }
}

using PlanetaryExpeditions;

/// <summary>
/// The two fragment shaders of every place with bricks, compiled as the app compiles them: what they really read, against what
/// the renderer binds. No window, no GPU. PLANETARY_SITE_SPIRV=<folder> also writes them there, for spirv-val or any other reader.
/// </summary>
internal static class SiteShaders
{
    // What VulkanRenderer.SiteBricks.cs binds: the shadow map, then the three maps of the place. All combined image samplers.
    private static readonly string[] Bound = ["set 0 binding 0: 2D depth", "set 1 binding 0: 2D array", "set 1 binding 1: 2D array", "set 1 binding 2: 2D array"];

    public static void Check(string id, SiteBricks site, string shaders, Action<string, bool, string> check)
    {
        foreach (var air in new[] { false, true })
        {
            foreach (var (look, blend) in new[] { ("ground", "siteSurface(litTerrain,n,toSun,visibility,sky)"), ("stones", "standingStone(n,toSun,visibility,sky)") })
            {
                var code = PilotShaderSources.SiteTerrain(shaders, site.Glsl, blend, air);
                var read = Read(code);
                // The app compiles without optimizing, so both name all four, also the map of stones that a stone's own look never asks for.
                // An optimizer may drop that one: Vulkan allows a layout that offers more than a shader reads, never less or another kind.
                check($"{id}: the {look} shader reads what is bound{(air ? ", in the air of Mars" : "")}", read.All(Bound.Contains) && (look == "stones" || read.Length == Bound.Length), string.Join("; ", read));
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

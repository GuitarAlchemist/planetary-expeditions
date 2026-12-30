using System.Diagnostics;
using System.Text;
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

/// <summary>
/// The Slang terrain modules against the GLSL ones: what Vulkan sees from outside must be the same. No window, no GPU.
/// Needs a build made with -p:SlangCompiler=... Then: --slang-terrain [slangc shaders/slang obj/.../terrain-contract.hlsli].
/// With the three paths, deliberately wrong copies are compiled too, and each must be refused.
/// </summary>
internal static class SlangTerrainCheck
{
    private static readonly (string Entry, ShaderKind Kind, string Stage)[] Entries =
        [("terrainVertex", ShaderKind.VertexShader, "vertex"), ("terrainFragment", ShaderKind.FragmentShader, "fragment"), ("moonFragment", ShaderKind.FragmentShader, "fragment")];

    public static bool Available(string folder) => Entries.All(e => File.Exists(Path.Combine(folder, "slang", e.Entry + ".spv")));

    public static void Run(string folder, string? slangc, string? sources, string? contract, Action<string, bool, string> check)
    {
        var glsl = Entries.ToDictionary(e => e.Entry, e => new Ports(Glsl(folder, e.Entry)));
        foreach (var (entry, _, _) in Entries)
        {
            var bytes = SlangTerrain.Read(folder, entry);
            var difference = glsl[entry].DifferenceFrom(new Ports(bytes));
            check($"Slang {entry}: same entry, locations, set/binding, push offsets, matrix layout and capabilities as the GLSL", difference is null, difference ?? $"{bytes.Length} bytes; {glsl[entry]}");
        }

        if (slangc is null || sources is null || contract is null) return;
        (string Name, string Entry, string File, string Old, string New)[] broken =
        [
            ("shadow map moved to binding 1", "terrainFragment", "terrain_contract.slang", "[[vk::binding(SHADOW_MAP_BINDING,", "[[vk::binding(1 + SHADOW_MAP_BINDING,"),
            ("matrix read the other way", "terrainVertex", "terrain-contract.hlsli", "row_major", "column_major"),
            ("viewport four bytes later", "terrainVertex", "terrain-contract.hlsli", "[[vk::offset(112)]]", "[[vk::offset(116)]]"),
            ("color expected on location 3", "terrainFragment", "terrain-contract.hlsli", "#define VARYING_COLOR 2", "#define VARYING_COLOR 3"),
            ("shadow read as an ordinary texture", "terrainFragment", "terrain.slang", "shadowMap.SampleCmp(at.xy + float2(x, y) * texel, at.z)", "shadowMap.SampleCmpLevelZero(at.xy + float2(x, y) * texel, at.z)"),
        ];
        foreach (var (name, entry, file, old, replacement) in broken)
        {
            var copy = Directory.CreateTempSubdirectory("slang-terrain-");
            try
            {
                foreach (var source in Directory.GetFiles(sources, "*.slang").Append(contract)) File.Copy(source, Path.Combine(copy.FullName, Path.GetFileName(source)));
                var path = Path.Combine(copy.FullName, file);
                var text = File.ReadAllText(path);
                if (text.Split(old).Length != 2) throw new InvalidDataException($"{file}: the line to break is not there exactly once: {old}");
                File.WriteAllText(path, text.Replace(old, replacement));
                var problem = Compile(slangc, copy.FullName, entry, Entries.Single(e => e.Entry == entry).Stage, out var bytes);
                // A copy that does not compile proves nothing about the comparison: that is a failure of this check.
                var difference = problem is null ? glsl[entry].DifferenceFrom(new Ports(bytes)) : null;
                check($"Slang broken on purpose, refused: {name}", difference is not null, difference ?? problem ?? "accepted");
            }
            finally { copy.Delete(recursive: true); }
        }

        // What text replacement cannot promise: a variant with a wrong signature does not compile.
        var typed = Directory.CreateTempSubdirectory("slang-terrain-");
        try
        {
            foreach (var source in Directory.GetFiles(sources, "*.slang").Append(contract)) File.Copy(source, Path.Combine(typed.FullName, Path.GetFileName(source)));
            var path = Path.Combine(typed.FullName, "moon_ground.slang");
            File.WriteAllText(path, File.ReadAllText(path).Replace("inout float3 n, inout float3 material", "inout float3 n, inout float4 material"));
            var problem = Compile(slangc, typed.FullName, "moonFragment", "fragment", out _);
            check("Slang: a ground variant that breaks its interface does not compile", problem?.Contains("moon_ground.slang") == true && problem.Contains("interface requirement"), problem?.Split('\n')[0].Trim() ?? "accepted");
        }
        finally { typed.Delete(recursive: true); }
    }

    private static byte[] Glsl(string folder, string entry) => entry switch
    {
        "terrainVertex" => ShaderSources.Compile(Path.Combine(folder, "terrain.vert"), ShaderKind.VertexShader),
        "terrainFragment" => ShaderSources.Compile(Path.Combine(folder, "terrain.frag"), ShaderKind.FragmentShader),
        _ => PilotShaderSources.MoonSurfaceFragment(folder),
    };

    private static string? Compile(string slangc, string folder, string entry, string stage, out byte[] bytes)
    {
        var output = Path.Combine(folder, entry + ".spv");
        var start = new ProcessStartInfo(slangc, [Path.Combine(folder, "terrain.slang"), "-I", folder, "-target", "spirv", "-profile", "spirv_1_3", "-entry", entry, "-stage", stage, "-o", output])
            { RedirectStandardError = true, RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        var ignored = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        bytes = process.ExitCode == 0 ? File.ReadAllBytes(output) : [];
        return process.ExitCode == 0 ? null : errors;
    }

    /// <summary>Everything a pipeline depends on, read by number: names differ between the two compilers and Vulkan ignores them.</summary>
    private sealed class Ports
    {
        private readonly SortedDictionary<string, string> seen = new(StringComparer.Ordinal);
        private readonly List<(uint Op, uint[] A)> ops = [];
        private readonly Dictionary<uint, (uint Op, uint[] A)> types = [];

        public Ports(byte[] spirv)
        {
            var w = new uint[spirv.Length / 4];
            Buffer.BlockCopy(spirv, 0, w, 0, w.Length * 4);
            if (w.Length < 5 || w[0] != 0x07230203) throw new InvalidDataException("not SPIR-V");
            for (var i = 5; i < w.Length; i += (int)(w[i] >> 16))
            {
                if (w[i] >> 16 == 0 || i + (w[i] >> 16) > w.Length) throw new InvalidDataException("invalid SPIR-V instruction length");
                ops.Add((w[i] & 0xffff, w[(i + 1)..(int)(i + (w[i] >> 16))]));
            }
            foreach (var o in ops.Where(o => o.Op is >= 19 and <= 33)) types[o.A[0]] = o;
            foreach (var o in ops.Where(o => o.Op == 17)) seen[$"capability {o.A[0]}"] = "";
            foreach (var o in ops.Where(o => o.Op == 15)) seen[$"entry model {o.A[0]}"] = Encoding.UTF8.GetString(o.A[2..].SelectMany(BitConverter.GetBytes).TakeWhile(b => b != 0).ToArray());
            foreach (var o in ops.Where(o => o.Op == 16)) seen[$"execution mode {string.Join(' ', o.A[1..])}"] = "";
            var decorations = ops.Where(o => o.Op == 71).ToLookup(o => o.A[0], o => o.A[1..]);
            string Of(uint id, uint decoration) => string.Join(' ', decorations[id].FirstOrDefault(d => d[0] == decoration)?[1..] ?? []);
            foreach (var (_, a) in ops.Where(o => o.Op == 59))
            {
                var type = types[a[0]].A[2];
                if (a[2] is 1 or 3) // Input, Output
                {
                    var direction = a[2] == 1 ? "input" : "output";
                    if (Of(a[1], 30) is { Length: > 0 } location) seen[$"{direction} location {location}"] = Name(type) + (decorations[a[1]].Any(d => d[0] == 14) ? " flat" : "");
                    else if (Of(a[1], 11) is { Length: > 0 } builtin) seen[$"{direction} builtin {builtin}"] = Name(type);
                    else // GLSL keeps gl_Position in a block with point size and clip distances that nothing writes.
                        foreach (var m in ops.Where(o => o.Op == 72 && o.A[0] == type && o.A[2] == 11 && o.A[3] == 0)) seen[$"{direction} builtin 0"] = Name(types[type].A[(int)m.A[1] + 1]);
                }
                else if (a[2] == 0) seen[$"set {Of(a[1], 34)} binding {Of(a[1], 33)}"] = Name(type);
                else if (a[2] == 9)
                    foreach (var m in ops.Where(o => o.Op == 72 && o.A[0] == type)) // offset 35, column major 5, row major 4, stride 7
                        seen[$"push member {m.A[1]} decoration {m.A[2]}"] = string.Join(' ', m.A[3..]) + " " + Name(types[type].A[(int)m.A[1] + 1]);
            }
            foreach (var g in ops.Where(o => o.Op is >= 87 and <= 97).GroupBy(o => o.Op)) seen[$"image instruction {g.Key}"] = "";
        }

        private string Name(uint id) => types[id] switch
        {
            (22, var a) => $"float{a[1]}", (21, var a) => $"int{a[1]}", (23, var a) => $"{Name(a[1])}x{a[2]}", (24, var a) => $"matrix {a[2]} of {Name(a[1])}",
            (25, var a) => $"image {Name(a[1])} {string.Join(' ', a[2..])}", (27, var a) => "sampled " + Name(a[1]), (var op, _) => $"type {op}",
        };

        public string? DifferenceFrom(Ports other)
        {
            var lines = seen.Keys.Union(other.seen.Keys).Where(k => seen.GetValueOrDefault(k) != other.seen.GetValueOrDefault(k))
                .Select(k => $"{k}: GLSL {seen.GetValueOrDefault(k) ?? "absent"}, Slang {other.seen.GetValueOrDefault(k) ?? "absent"}").ToArray();
            return lines.Length == 0 ? null : string.Join("; ", lines);
        }

        public override string ToString() => $"{seen.Count} properties compared";
    }
}

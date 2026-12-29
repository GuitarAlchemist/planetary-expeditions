using Brutal.ShaderCApi;
using Brutal.Strings;

namespace PlanetaryExpeditions;

/// <summary>The terrain's three shaders as SPIR-V, compiled from the GLSL files in the app's shaders folder.</summary>
internal sealed record TerrainShaders(byte[] Vertex, byte[] Fragment, byte[] Shadow);

/// <summary>
/// Compiles the GLSL files that ship next to the app. It runs before any window opens, so a broken file stops the app
/// with its path and line instead of reaching Vulkan. The files share declarations through #include.
/// </summary>
internal static unsafe class ShaderSources
{
    /// <summary>Where the build puts the files.</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "shaders");

    /// <exception cref="InvalidDataException">A file is missing or does not compile. The message says where.</exception>
    public static TerrainShaders LoadTerrain(string folder) => new(
        TerrainVertex(folder),
        SlangTerrain.Enabled ? SlangTerrain.Read(folder, "terrainFragment") : Compile(Path.Combine(folder, "terrain.frag"), ShaderKind.FragmentShader),
        Compile(Path.Combine(folder, "shadow.vert"), ShaderKind.VertexShader));

    /// <summary>The vertex stage that every terrain and label pipeline shares.</summary>
    public static byte[] TerrainVertex(string folder) =>
        SlangTerrain.Enabled ? SlangTerrain.Read(folder, "terrainVertex") : Compile(Path.Combine(folder, "terrain.vert"), ShaderKind.VertexShader);

    /// <exception cref="InvalidDataException">The file is missing or does not compile. The message says where.</exception>
    public static byte[] Compile(string path, ShaderKind kind, Func<string,string>? configure=null)
    {
        path = Path.GetFullPath(path);
        byte[] source;
        try
        {
            source = configure is null ? File.ReadAllBytes(path) : System.Text.Encoding.UTF8.GetBytes(configure(File.ReadAllText(path)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"{path}: {e.Message}", e);
        }

        var compiler = ShaderC.CreateCompiler();
        var options = ShaderC.CreateCompilerOptions();
        try
        {
            // Includes are read from disk next to the including file, which is why its full path is its name.
            options.SetDefaultIncludeCallbacks();
            CompilationResult result;
            try
            {
                result = compiler.Compile(source, kind, Utf8.GetBytes(path + "\0"), Utf8.GetBytes("main\0"), options);
            }
            catch (ShaderException e)
            {
                // shaderc's own text: path:line: error: ...
                throw new InvalidDataException(e.Message.TrimEnd(), e);
            }

            try
            {
                return new ReadOnlySpan<byte>((void*)result.GetBytes(), checked((int)result.GetLength())).ToArray();
            }
            finally
            {
                result.Dispose();
            }
        }
        finally
        {
            options.Dispose();
            compiler.Dispose();
        }
    }
}

/// <summary>
/// Opt-in SPIR-V from shaders/slang, compiled by slangc when the app is built. Off, nothing here is read and the GLSL
/// runs as before. On, the same pipelines, bindings and push constants receive another module.
/// </summary>
internal static class SlangTerrain
{
    public const string Variable = "PLANETARY_SLANG_TERRAIN";

    /// <exception cref="InvalidDataException">The variable is neither empty, 0 nor 1.</exception>
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable) switch
    {
        null or "" or "0" => false,
        "1" => true,
        var other => throw new InvalidDataException($"{Variable}='{other}': expected 0 or 1."),
    };

    /// <exception cref="InvalidDataException">The build made no such file, or it is not SPIR-V. There is no silent return to GLSL.</exception>
    public static byte[] Read(string folder, string entry)
    {
        var path = Path.GetFullPath(Path.Combine(folder, "slang", entry + ".spv"));
        if (!File.Exists(path))
            throw new InvalidDataException($"{path}: missing. {Variable}=1 needs a build with -p:SlangCompiler=<path to slangc>.");
        var spirv = File.ReadAllBytes(path);
        if (spirv.Length < 20 || spirv.Length % 4 != 0 || BitConverter.ToUInt32(spirv) != 0x07230203)
            throw new InvalidDataException($"{path}: not SPIR-V.");
        return spirv;
    }
}

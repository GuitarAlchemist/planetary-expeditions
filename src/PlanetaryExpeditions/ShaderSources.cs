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
        Compile(Path.Combine(folder, "terrain.vert"), ShaderKind.VertexShader),
        Compile(Path.Combine(folder, "terrain.frag"), ShaderKind.FragmentShader),
        Compile(Path.Combine(folder, "shadow.vert"), ShaderKind.VertexShader));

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

// The box builder is adapted from GuitarAlchemist/ga-brutal, HallSlice (MIT). See THIRD_PARTY.md.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>One mesh corner. A zero normal marks label text, placed in window pixels and drawn without lighting.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector3 Color);

/// <summary>Attribute locations and byte offsets for each part of a <see cref="Vertex"/>.</summary>
internal static partial class VertexLayout
{
    public const int Position = 0;
    public const int Normal = 12;
    public const int Color = 24;
    public const int Size = 36;
    // Optional flight-only per-instance binding; ordinary terrain keeps its original three attributes.
    public const int FlightPoseLocation = 3;
    public const int FlightLeanLocation = 4;
    // Separate fictional-only per-vertex local coordinate binding (never used with flight).
    public const int FictionalSurfaceLocation = 3;

    /// <summary>Throws if the struct no longer lies in memory as the Vulkan attributes say.</summary>
    public static void Check()
    {
        // Writes a vertex with a different number in each part, then reads it back as bytes.
        var probe = new Vertex(new Vector3(1, 2, 3), new Vector3(4, 5, 6), new Vector3(7, 8, 9));
        var floats = MemoryMarshal.Cast<Vertex, float>(MemoryMarshal.CreateReadOnlySpan(ref probe, 1)).ToArray();
        int At(float first) => Array.IndexOf(floats, first) * sizeof(float);
        var actual = (At(1), At(4), At(7), Unsafe.SizeOf<Vertex>());
        if (actual != (Position, Normal, Color, Size))
        {
            throw new InvalidOperationException($"Vertex lies at {actual}, not at ({Position}, {Normal}, {Color}, {Size}) as the shaders read it");
        }
    }
}

/// <summary>
/// What the app can show: a mesh with the view it opens on. The sun and the marker come from the scene file instead.
/// Ground gives the height in metres at a place east and north, or nothing where there is none. Without it the view
/// is fixed.
/// Gravity is in m/s2; at 0 there is no hopping.
/// Shadows are drawn within a radius of one point; beyond it the ground is fully sunlit.
/// </summary>
internal sealed record Stage(
    string Title,
    Vector3 Eye,
    Vector3 Target,
    float ViewDistance,
    Vector3 ShadowCenter,
    float ShadowRadius,
    Func<LandingMarker, StageMesh> BuildMesh,
    Func<float, float, float?>? Ground = null,
    float FieldOfView = MathF.PI / 4,
    float Gravity = 0,
    float EyeHeight = 2, // metres: WalkCamera.EyeHeight, which some checks build without
    float WalkSpeed = 3, // metres per second
    IWalkContact? Contact = null, Vector3? FixedViewUp = null);

/// <summary>Ground that can refuse a step, and that sets the eye's height and the pace. Places are east and north.</summary>
internal interface IWalkContact
{
    bool TryMove(Vector2 from, Vector2 to);

    float Speed(Vector2 at);

    /// <summary>The height the eye settles at, or null where there is nothing to stand on.</summary>
    float? EyeAt(Vector2 at);
}


/// <summary>Coordinates and shapes the stages share.</summary>
internal static class Geometry
{
    /// <summary>Local east/north/up metres to the renderer's right-handed axes: x east, y up, z south.</summary>
    public static Vector3 World(float east, float north, float up) => new(east, up, -north);

    /// <summary>The unit vector towards the sun: azimuth clockwise from north, elevation above the horizon.</summary>
    public static Vector3 SunDirection(LightingSettings sun)
    {
        var (azimuthSin, azimuthCos) = Math.SinCos(double.DegreesToRadians(sun.Azimuth));
        var (elevationSin, elevationCos) = Math.SinCos(double.DegreesToRadians(sun.Elevation));
        return World((float)(azimuthSin * elevationCos), (float)(azimuthCos * elevationCos), (float)elevationSin);
    }

    /// <summary>The surroundings of a point as seen from the sun, for its shadow map.</summary>
    public static Matrix4x4 SunView(LightingSettings sun, Vector3 center, float radius)
    {
        var direction = SunDirection(sun);
        var up = MathF.Abs(direction.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        return Matrix4x4.CreateLookAt(center + (direction * radius), center, up) * Matrix4x4.CreateOrthographic(2 * radius, 2 * radius, 0, 2 * radius);
    }

    /// <summary>The 3 m orange post that marks the scene file's marker position.</summary>
    public static void AddMarkerPost(List<Vertex> mesh, LandingMarker marker, float ground) =>
        AddBlock(mesh, (float)marker.East, (float)marker.North, ground, new Vector3(0.3f, 3f, 0.3f), yaw: 0, new Vector3(0.9f, 0.3f, 0.05f));

    /// <summary>A block standing slightly sunk in the ground. Size is width, height, depth.</summary>
    public static void AddBlock(List<Vertex> mesh, float east, float north, float ground, Vector3 size, float yaw, Vector3 color)
    {
        var center = World(east, north, ground - 0.2f + (size.Y / 2));
        var frame = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(center);
        var half = size / 2;
        ReadOnlySpan<(Vector3 N, Vector3 U, Vector3 V)> faces =
        [
            (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
            (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
            (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX),
            (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
            (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
            (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX),
        ];
        foreach (var (n, u, v) in faces)
        {
            var normal = Vector3.TransformNormal(n, frame);
            Vertex Corner(float su, float sv) => new(Vector3.Transform(half * (n + (su * u) + (sv * v)), frame), normal, color);
            AddQuad(mesh, Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1));
        }
    }

    /// <summary>Set only by the opt-in real text prototype, to draw labels in place of the block letters.</summary>
    internal static Action<List<Vertex>, string, int>? LabelWriter { get; set; }

    /// <summary>Block letters in window pixels, so every capture carries the label at the same size.</summary>
    public static void AddLabel(List<Vertex> mesh, string text, int row)
    {
        if (LabelWriter is { } write)
        {
            write(mesh, text, row);
            return;
        }

        const float size = 4;
        const float margin = 25;
        var color = new Vector3(1f, 0.85f, 0.2f);
        for (var i = 0; i < text.Length; i++)
        {
            for (var dot = 0; dot < 25 && text[i] != ' '; dot++)
            {
                if (Glyph(text[i])[dot] != '1')
                {
                    continue;
                }

                var x = margin + (((i * 6) + (dot % 5)) * size);
                var y = margin + (((row * 8) + (dot / 5)) * size);
                Vertex Corner(float dx, float dy) => new(new Vector3(x + dx, y + dy, 0), Vector3.Zero, color);
                AddQuad(mesh, Corner(0, 0), Corner(size, 0), Corner(size, size), Corner(0, size));
            }
        }
    }

    /// <summary>The 5 x 5 dots of the letters the label uses, row by row from the top.</summary>
    internal static string Glyph(char letter) => letter switch
    {
        'A' => "0111010001111111000110001",
        'C' => "0111110000100001000001111",
        'D' => "1111010001100011000111110",
        'E' => "1111110000111101000011111",
        'G' => "0111110000100111000101111",
        'H' => "1000110001111111000110001",
        'I' => "1111100100001000010011111",
        'J' => "0011100010000101001001100",
        'K' => "1000110010111001001010001",
        'L' => "1000010000100001000011111",
        'M' => "1000111011101011000110001",
        'N' => "1000111001101011001110001",
        'O' => "0111010001100011000101110",
        'P' => "1111010001111101000010000",
        'R' => "1111010001111101001010001",
        'S' => "0111110000011100000111110",
        'T' => "1111100100001000010000100",
        'U' => "1000110001100011000101110",
        'Y' => "1000101010001000010000100",
        'Z' => "1111100010001000100011111",
        _ => throw new ArgumentOutOfRangeException(nameof(letter), letter, "No glyph for this letter"),
    };

    public static void AddQuad(List<Vertex> mesh, Vertex a, Vertex b, Vertex c, Vertex d) => mesh.AddRange([a, b, c, a, c, d]);
}

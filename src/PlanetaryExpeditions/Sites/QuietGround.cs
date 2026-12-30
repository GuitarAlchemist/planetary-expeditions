using System.Numerics;
using System.Runtime.InteropServices;

namespace PlanetaryExpeditions;

/// <summary>
/// For the eye only. Under about 4 m the bumps of Argyre's 1 m survey are its own noise: two photos taken from orbit show next to
/// nothing of them (agreement 0.03 at 1 to 2 m, 0.24 at 2 to 4 m, against 0.67 to 0.86 above). Drawn as they are, they threw soft
/// shadows of hollows that are on no photo. This holds the metres to add to each post of the tile, when drawing and nowhere else.
/// No file of heights changes, and nothing that measures, stands on or keeps clear of the ground knows of it.
/// Pangboche is the same story: away from the boulders its relief agrees with neither photo at 1 to 2 m (-0.01 and -0.02), while the
/// two photos agree with each other (0.79).
/// Hellas goes one step further. Its survey agrees with the photos at 0.23 from 1 to 2 m, and at 0.53 from 2 to 4 m, but there the
/// photos show ribs and ledges that are really on the ground. The noise is smoothed, and those shapes are given back their height, as
/// told by the light on them: where they are is read, how high is worked out for a ground of one colour.
/// </summary>
internal static class QuietGround
{
    public const string Folder = "adouci";
    public const float MostMeters = 1;
    private static readonly CameraPlaceFile[] Known =
    [
        new("argyre-galle-adouci.f32", 1643524, "415aced072124069112b2532b72c4c70aa0dd312c7ed8aebc0fab766b5a9873c"),
        new("olympus-pangboche-adouci.f32", 1048576, "dd04f36d27ee0c18feb07404499f622cb9a9f12a56033d9dff92ff382e800729"),
        new("hellas-rubans-adouci.f32", 1643524, "e9f191da90fd4ae4a454a2aa5c20909badf7bc8f90648b5dbb3553de5cb18526"),
    ];

    /// <summary>The metres to add, row by row from the north-west.</summary>
    /// <exception cref="InvalidDataException">The file is not the one the app knows, or breaks a rule.</exception>
    public static float[] Load(string placeFolder, int side, string id = "argyre-galle", CancellationToken stop = default)
    {
        var known = Known.Single(f => f.Name == $"{id}-adouci.f32");
        using var held = new PinnedFolder(Path.GetFullPath(Path.Combine(placeFolder, Folder)), [known.Pinned], stop);
        var added = MemoryMarshal.Cast<byte, float>(held.Bytes(known.Name)).ToArray();
        Guard(added, side);
        return added;
    }

    /// <summary>Whatever the bytes say of themselves: nothing farther than a metre, and nothing on the two outer rows, where the tile meets the next grid.</summary>
    internal static void Guard(float[] added, int side)
    {
        if (added.Length != side * side) throw new InvalidDataException("the quiet ground has another size than its tile");
        for (var i = 0; i < added.Length; i++)
        {
            if (!(MathF.Abs(added[i]) <= MostMeters)) throw new InvalidDataException("the quiet ground moves a post too far");
            var (row, column) = (i / side, i % side);
            if (added[i] != 0 && (Math.Min(row, column) < 2 || Math.Max(row, column) > side - 3)) throw new InvalidDataException("the quiet ground moves the edge of the tile");
        }
    }

    /// <summary>
    /// The tile's own triangles with their corners raised or lowered, and lit by the slopes between the new corners. A corner whose
    /// neighbours do not move keeps its very bytes.
    /// </summary>
    public static Vertex[] Draw(Vertex[] mesh, float[] added, int side)
    {
        // The mesh is whole: its extreme corners are the tile's.
        float west = float.MaxValue, east = float.MinValue, north = float.MaxValue, south = float.MinValue;
        foreach (var v in mesh) (west, east, north, south) = (MathF.Min(west, v.Position.X), MathF.Max(east, v.Position.X), MathF.Min(north, v.Position.Z), MathF.Max(south, v.Position.Z));
        var (stepEast, stepSouth) = ((east - west) / (side - 1), (south - north) / (side - 1));
        int Post(Vector3 at) => ((int)MathF.Round((at.Z - north) / stepSouth) * side) + (int)MathF.Round((at.X - west) / stepEast);
        var up = new float[side * side];
        Array.Fill(up, float.NaN);
        foreach (var v in mesh) up[Post(v.Position)] = v.Position.Y + added[Post(v.Position)];
        if (up.Any(float.IsNaN)) throw new InvalidDataException("the quiet ground was made for a tile without holes");
        var drawn = new Vertex[mesh.Length];
        for (var i = 0; i < mesh.Length; i++)
        {
            var (v, at) = (mesh[i], Post(mesh[i].Position));
            var inside = at / side is var row && at % side is var column && row > 0 && row < side - 1 && column > 0 && column < side - 1;
            drawn[i] = !inside || (added[at] == 0 && added[at - 1] == 0 && added[at + 1] == 0 && added[at - side] == 0 && added[at + side] == 0) ? v : v with
            {
                Position = v.Position with { Y = up[at] },
                Normal = Vector3.Normalize(new((up[at - 1] - up[at + 1]) / (2 * stepEast), 1, (up[at - side] - up[at + side]) / (2 * stepSouth))),
            };
        }

        return drawn;
    }
}

using System.Numerics;
using PlanetaryExpeditions;

/// <summary>The small dunes of a site folder that has some: where they lie, that no wheel can meet one, and what is refused.</summary>
internal static class DunesCheck
{
    public static void Run(string bricks, TerrainTile terrain, Func<float, float, float?> ground, SiteBricks site, Action<string, bool, string> check)
    {
        if (site.Dunes.Length == 0) return;
        var above = site.Dunes.Select(v => v.Position.Y - ground(v.Position.X, -v.Position.Z)!.Value).ToArray();
        check("the small dunes lie on the ground, half a metre high at most", above.Min() > -.06f && above.Max() < .5f, $"{above.Min() * 100:F0} to {above.Max() * 100:F0} cm");
        check("no dune is among the stones that stop a wheel", site.Dunes.All(v => v.Color == PebbleLayout.GroundColor) && site.Stones.All(v => v.Color != PebbleLayout.GroundColor), "");
        var copy = Directory.CreateTempSubdirectory("dunes").FullName;
        try
        {
            foreach (var file in Directory.GetFiles(bricks)) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
            var (whole, json) = (File.ReadAllBytes(Path.Combine(copy, "dunes.f32")), File.ReadAllText(Path.Combine(copy, "site.json")));
            bool Bad(byte[] bytes, bool named)
            {
                File.WriteAllBytes(Path.Combine(copy, "dunes.f32"), bytes);
                static string Mark(byte[] b) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(b));
                File.WriteAllText(Path.Combine(copy, "site.json"), named ? json.Replace(Mark(whole), Mark(bytes)) : json);
                return Refused(copy, terrain);
            }

            check("the same dunes are taken", !Bad(whole, true), "");
            var other = whole.ToArray();
            other[5] ^= 1;
            check("a changed byte in the dunes is refused", Bad(other, false), "");
            check("dunes cut in the middle of a triangle are refused", Bad(whole[..^24], true), "");
            other = whole.ToArray();
            BitConverter.GetBytes(-1f).CopyTo(other, 16);
            check("a dune that faces down is refused", Bad(other, true), "");
        }
        finally { Directory.Delete(copy, true); }
    }

    /// <summary>The delta's ledges: on its ground, never among its stones, and wearing the look of rock.</summary>
    public static void Ledges(string places, Action<string, bool, string> check)
    {
        var entry = SiteCatalog.All.First(e => e.Id == "jezero-delta");
        var folder = Path.Combine(places, entry.Folder);
        if (entry.Load(folder).Bricks is not { Ledges.Length: > 0 } site) return;
        var ground = TerrainTile.Load(Path.Combine(folder, "relief.json")).GroundLevelStage().Ground!;
        var above = site.Ledges.Select(v => v.Position.Y - ground(v.Position.X, -v.Position.Z)!.Value).ToArray();
        check("jezero-delta: the ledges come out of the slope, half a metre at most", above.Min() > -.45f && above.Max() is > .05f and < .5f, $"{above.Min() * 100:F0} to {above.Max() * 100:F0} cm");
        var stones = site.Stones.Select(v => v.Position).ToHashSet();
        check("jezero-delta: no ledge is among the stones", !site.Ledges.Any(v => stones.Contains(v.Position)), $"{site.Ledges.Length / 3} triangles");
        if (site.Dunes.Length > 0)
        {
            var sand = site.Dunes.Select(v => v.Position.Y - ground(v.Position.X, -v.Position.Z)!.Value).ToArray();
            check("jezero-delta: the sand at their foot lies on the ground", sand.Min() > -.06f && sand.Max() < .35f, $"{sand.Min() * 100:F0} to {sand.Max() * 100:F0} cm");
        }

        check("jezero-delta: every ledge wears the look of rock", site.Ledges.All(v => v.Color.X > 2), "");
    }

    /// <summary>Gale: the ripples lie on the dune, no stone stands on the slip face, and the mountain's own grid is needed.</summary>
    public static void Gale(string places, Action<string, bool, string> check)
    {
        var entry = SiteCatalog.All.First(e => e.Id == "gale-namib");
        var folder = Path.Combine(places, entry.Folder);
        var scene = entry.Load(folder);
        if (scene.Bricks is not { } site) return;
        Func<float, float, float?> ground = TerrainTile.Load(Path.Combine(folder, "gale-namib.json")).DrawnHeight;
        var above = site.Dunes.Select(v => v.Position.Y - ground(v.Position.X, -v.Position.Z)!.Value).ToArray();
        check("gale-namib: the ripples lie on the dune, 40 cm high at most", above.Min() > -.06f && above.Max() is > .1f and < .4f, $"{above.Min() * 100:F0} to {above.Max() * 100:F0} cm");
        var steep = site.Stones.Count(v => MathF.Abs(v.Position.X) < 300 && MathF.Abs(v.Position.Z) < 300 && Slope(ground, v.Position.X, -v.Position.Z) > .45f);
        check("gale-namib: no stone on the slip face", steep < site.Stones.Length / 1000, $"{steep} corners of {site.Stones.Length}");
        var farthest = scene.Around!.Max(v => MathF.Max(MathF.Abs(v.Position.X), MathF.Abs(v.Position.Z)));
        check("gale-namib: the ground around reaches the crater's rim", farthest > 50_000, $"{farthest / 1000:F0} km");
        var copy = Directory.CreateTempSubdirectory("gale").FullName;
        try
        {
            foreach (var file in Directory.GetFiles(folder).Where(f => !f.Contains("loin", StringComparison.Ordinal))) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
            Directory.CreateDirectory(Path.Combine(copy, "briques"));
            foreach (var file in Directory.GetFiles(Path.Combine(folder, "briques"))) File.Copy(file, Path.Combine(copy, "briques", Path.GetFileName(file)));
            var refused = false;
            try { entry.Load(copy); }
            catch (IOException) { refused = true; }
            check("gale-namib: without the mountain's grid the place is refused", refused, "");
        }
        finally { Directory.Delete(copy, true); }
    }

    private static float Slope(Func<float, float, float?> ground, float east, float north) => new Vector2(
        (ground(east + 4, north) - ground(east - 4, north) ?? 0) / 8, (ground(east, north + 4) - ground(east, north - 4) ?? 0) / 8).Length();

    private static bool Refused(string folder, TerrainTile terrain)
    {
        try { SiteBricks.Load(folder, terrain.SamplesSha256); }
        catch (InvalidDataException) { return true; }
        return false;
    }
}

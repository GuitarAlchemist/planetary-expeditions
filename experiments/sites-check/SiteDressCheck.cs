using System.Numerics;
using System.Text.RegularExpressions;
using PlanetaryExpeditions;

/// <summary>Candor's look, without a window: it may paint the measured ground, set stones on it and add hills past it, and never move it.</summary>
internal static class SiteDressCheck
{
    /// <summary>The noise and pebbles copied from the soil must stay those of the soil.</summary>
    public static void Copies(string app, Action<string, bool, string> check)
    {
        static string Function(string text, string name)
        {
            // The options that are off here are left out, as the compiler would.
            var (kept, blocks) = (new List<string>(), new Stack<bool>());
            foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
            {
                if (line.StartsWith("#if", StringComparison.Ordinal)) blocks.Push(false);
                else if (line.StartsWith("#else", StringComparison.Ordinal)) { blocks.Pop(); blocks.Push(true); }
                else if (line.StartsWith("#endif", StringComparison.Ordinal)) blocks.Pop();
                else if (blocks.All(on => on)) kept.Add(line);
            }

            return Regex.Match(string.Join('\n', kept), $@"^(vec3|void|struct) ?{name}\b.*?^\}};?$", RegexOptions.Multiline | RegexOptions.Singleline).Value;
        }

        var (soil, copy) = (File.ReadAllText(Path.Combine(app, "shaders/pilot/local-soil.glsl")), File.ReadAllText(Path.Combine(app, "shaders/pilot/candor-bands.glsl")));
        foreach (var name in new[] { "slopedBand", "turnedBand", "Stones", "addStones" })
        {
            var (a, b) = (Function(soil, name), Function(copy, name));
            check($"dress: {name} is still the soil's", a.Length > 40 && a == b, "");
        }
    }

    public static void Place(string folder, string? shaders, Action<string, bool, string> check)
    {
        const string id = "valles-candor";
        var place = MeasuredPlace.Load(Path.GetFullPath(folder), MeasuredPlace.Candor);
        var scene = SiteCatalog.All.Single(e => e.Id == id).Load(folder);
        if (!Directory.Exists(Path.Combine(folder, OrbitalDress.Folder)))
        {
            check($"{id}: without its look it opens bare, as before", scene.Dress is null && scene.Near.SequenceEqual(place.BuildGround(tone: true)) && scene.Around!.SequenceEqual(place.BuildAround(tone: true)), "");
            return;
        }

        var dress = scene.Dress!;
        var start = new Vector2((float)place.Place.Start.East, -(float)place.Place.Start.North);
        float? Up(Vector3 at) => place.Grid.At(at.X, -at.Z);
        var worst = scene.Near.Max(v => MathF.Abs(Up(v.Position) is { } up ? v.Position.Y - up : 0));
        var bare = place.BuildGround(tone: false);
        check($"{id}: the painted ground is the measured one", worst < .001f && Math.Abs(Area(scene.Near) - Area(bare)) < .5, $"farthest {worst * 1000:F2} mm, {Area(scene.Near):F0} m2 for {Area(bare):F0}");
        var stops = place.Ground(start.X, -start.Y);
        check($"{id}: what the walk stands on does not know of the look", stops == MeasuredPlace.Load(Path.GetFullPath(folder), MeasuredPlace.Candor).Ground(start.X, -start.Y) && Math.Abs(scene.View.AboveRelief - (scene.View.Eye.Y - stops!.Value)) < .001f, "");

        // A stone's color says which it is: more blue than any ground, and one tone for all its corners.
        var stones = dress.Stones.Where(v => v.Color.Z > 1).ToArray();
        var (count, floating, buried, lift) = (0, 0, 0, 0f);
        for (int i = 0, end; i < stones.Length; i = end)
        {
            for (end = i + 1; end < stones.Length && (stones[end].Color.X, stones[end].Color.Z) == (stones[i].Color.X, stones[i].Color.Z); end++) { }
            var (low, high) = (float.MaxValue, float.MinValue);
            for (var k = i; k < end; k++)
            {
                var above = stones[k].Position.Y - Up(stones[k].Position)!.Value;
                (low, high) = (Math.Min(low, above), Math.Max(high, above));
                if (stones[k].Color.Y <= 0) lift = Math.Max(lift, above);
            }

            count++;
            if (low > 0) floating++;
            if (high < 0) buried++;
        }

        check($"{id}: every stone stands in the ground and out of it", count > 1000 && floating == 0 && buried == 0, $"{count} stones, {stones.Length / 3} triangles; on a slope the lower edge of one is {lift * 100:F0} cm up at most");
        var nearest = stones.Min(v => (new Vector2(v.Position.X, v.Position.Z) - start).Length());
        check($"{id}: no stone at the start", nearest > .5f, $"the nearest is {nearest:F2} m away");
        var drifts = dress.Stones.Where(v => v.Color.Z <= 1).ToArray();
        var pile = drifts.Max(v => MathF.Abs(v.Position.Y - Up(v.Position)!.Value));
        check($"{id}: the sand at their foot is a few centimetres", drifts.Length > 1000 && pile < .35f, $"at most {pile * 100:F0} cm");

        var over = 0;
        double sum = 0, off = 0;
        for (var i = 0; i < dress.Hills.Length; i += 3)
        {
            var (a, b, c) = (dress.Hills[i].Position, dress.Hills[i + 1].Position, dress.Hills[i + 2].Position);
            if (Up(a) is not null && Up(b) is not null && Up(c) is not null) over++;
            var (x, z) = ((a.X + b.X + c.X) / 3, (a.Z + b.Z + c.Z) / 3);
            var gap = ((a.Y + b.Y + c.Y) / 3) - place.Around(x, -z)!.Value;
            (sum, off) = (sum + (gap * gap), Math.Max(off, Math.Abs(gap)));
        }

        var spread = Math.Sqrt(sum / (dress.Hills.Length / 3));
        // One row of cells straddles the tile's end on purpose, so that no sky shows between the two.
        check($"{id}: the hills lie past the tile, on the relief of the grids", over < 2600 && spread < .6 && off < 6, $"{dress.Hills.Length / 3} triangles, {over} just inside the tile's end, {spread:F2} m apart on average, {off:F1} m at most");
        var again = OrbitalDress.Candor(Path.GetFullPath(folder), place)!;
        check($"{id}: twice the same stones", again.Stones.AsSpan().SequenceEqual(dress.Stones), "");
        check($"{id}: what is invented is said on the picture", scene.Lines(true).Any(l => l.Contains("INVENTÉ") && l.Contains("pierres")) && scene.Lines(false).Any(l => l.Contains("INVENTED") && l.Contains("stones")), "");

        Faults(Path.Combine(folder, OrbitalDress.Folder), place, check);
        var (lightX, lightY) = (new Vector4(.01f, .002f, .003f, 4), new Vector4(-.002f, .01f, 0, 5));
        var (nx, ny) = CloseShadow.Axes(lightX, lightY, dress.CloseShadow);
        bool Fits(Vector4 n, Vector4 wide) => MathF.Abs(Vector4.Dot(n, new(dress.CloseShadow, 1))) < 1e-4f && MathF.Abs(new Vector3(n.X, n.Y, n.Z).Length() - (1 / CloseShadow.Half)) < 1e-5f && Vector3.Dot(Vector3.Normalize(new(n.X, n.Y, n.Z)), Vector3.Normalize(new(wide.X, wide.Y, wide.Z))) > .9999f;
        check($"{id}: the fine shadow map lies around the start, 14 m wide", Fits(nx, lightX) && Fits(ny, lightY) && (new Vector2(dress.CloseShadow.X, dress.CloseShadow.Z) - start).Length() < 4, "");
        if (shaders is null) return;
        var code = dress.Fragment(Path.GetFullPath(shaders));
        string[] bound = ["set 0 binding 0: 2D depth", "set 1 binding 0: 2D"];
        var read = SiteShaders.Read(code);
        check($"{id}: its surface reads what is bound, and nothing else", read.SequenceEqual(bound), string.Join("; ", read));
        if (Environment.GetEnvironmentVariable("PLANETARY_SITE_SPIRV") is { Length: > 0 } to) File.WriteAllBytes(Path.Combine(to, $"{id}-dress.spv"), code);
    }

    // Each file with one other byte, one byte short, one more, gone; then the folder itself gone, or no folder at all.
    private static void Faults(string good, MeasuredPlace place, Action<string, bool, string> check)
    {
        var temporary = Directory.CreateTempSubdirectory("dress-").FullName;
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(temporary, OrbitalDress.Folder)).FullName;
            foreach (var file in OrbitalDress.CandorFiles) File.Copy(Path.Combine(good, file.Name), Path.Combine(folder, file.Name));
            var (tried, refused) = (0, 0);
            foreach (var file in OrbitalDress.CandorFiles)
            {
                var path = Path.Combine(folder, file.Name);
                var bytes = File.ReadAllBytes(path);
                var other = (byte[])bytes.Clone();
                other[bytes.Length / 2] ^= 1;
                foreach (var fault in (byte[]?[])[other, bytes[..^1], [.. bytes, 0], null])
                {
                    if (fault is null) File.Delete(path);
                    else File.WriteAllBytes(path, fault);
                    tried++;
                    try { OrbitalDress.Candor(temporary, place); }
                    catch (Exception e) when (e is InvalidDataException or IOException) { refused++; }
                    catch (Exception) { } // it went on with a bad file and fell later: that is no refusal
                }

                File.WriteAllBytes(path, bytes);
            }

            check($"valles-candor: a look changed by one byte, cut, longer or missing a file is refused", refused == tried, $"{refused} of {tried}");
            check($"valles-candor: put right again, it opens", OrbitalDress.Candor(temporary, place) is not null, "");
            Directory.Delete(folder, true);
            check($"valles-candor: no folder is no look, not a fault", OrbitalDress.Candor(temporary, place) is null, "");
            File.WriteAllText(folder, "");
            var stopped = false;
            try { OrbitalDress.Candor(temporary, place); }
            catch (Exception e) when (e is InvalidDataException or IOException) { stopped = true; }
            check($"valles-candor: a file in the place of the folder is refused", stopped, "");
        }
        finally { Directory.Delete(temporary, true); }
    }

    private static double Area(Vertex[] mesh)
    {
        var area = 0.0;
        for (var i = 0; i < mesh.Length; i += 3) area += Vector3.Cross(mesh[i + 1].Position - mesh[i].Position, mesh[i + 2].Position - mesh[i].Position).Length() / 2;
        return area;
    }
}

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
        // The finer hills follow the producer's own 1 m posts, crags included, where the grid only has one post in four.
        var (most, far) = dress.Pictures.Count > 0 ? (1.1, 14.0) : (.6, 6.0);
        check($"{id}: the hills lie past the tile, on the relief of the grids", over < 2600 && spread < most && off < far, $"{dress.Hills.Length / 3} triangles, {over} just inside the tile's end, {spread:F2} m apart on average, {off:F1} m at most");
        var again = OrbitalDress.Candor(Path.GetFullPath(folder), place)!;
        check($"{id}: twice the same stones", again.Stones.AsSpan().SequenceEqual(dress.Stones), "");
        check($"{id}: what is invented is said on the picture", scene.Lines(true).Any(l => l.Contains("INVENTÉ") && l.Contains("pierres")) && scene.Lines(false).Any(l => l.Contains("INVENTED") && l.Contains("stones")), "");

        Faults(Path.Combine(folder, OrbitalDress.Folder), null, shaders, place, check);
        var finer = dress.Pictures.Count > 0;
        if (finer) Finer(folder, shaders, place, dress, Up, check);
        var (lightX, lightY) = (new Vector4(.01f, .002f, .003f, 4), new Vector4(-.002f, .01f, 0, 5));
        var (nx, ny) = CloseShadow.Axes(lightX, lightY, dress.CloseShadow);
        bool Fits(Vector4 n, Vector4 wide) => MathF.Abs(Vector4.Dot(n, new(dress.CloseShadow, 1))) < 1e-4f && MathF.Abs(new Vector3(n.X, n.Y, n.Z).Length() - (1 / CloseShadow.Half)) < 1e-5f && Vector3.Dot(Vector3.Normalize(new(n.X, n.Y, n.Z)), Vector3.Normalize(new(wide.X, wide.Y, wide.Z))) > .9999f;
        check($"{id}: the fine shadow map lies around the start, 14 m wide", Fits(nx, lightX) && Fits(ny, lightY) && (new Vector2(dress.CloseShadow.X, dress.CloseShadow.Z) - start).Length() < 4, "");
        if (shaders is null) return;
        var code = dress.Fragment(Path.GetFullPath(shaders));
        string[] bound = ["set 0 binding 0: 2D depth", "set 1 binding 0: 2D", .. Enumerable.Range(1, dress.Pictures.Count).Select(i => $"set 1 binding {i}: 2D array")];
        var read = SiteShaders.Read(code);
        check($"{id}: its surface reads what is bound, and nothing else", read.SequenceEqual(bound), string.Join("; ", read));
        if (Environment.GetEnvironmentVariable("PLANETARY_SITE_SPIRV") is { Length: > 0 } to) File.WriteAllBytes(Path.Combine(to, $"{id}-dress.spv"), code);
    }

    // The second look: what the photos gave it, and that it leaves the first one alone.
    private static void Finer(string folder, string? shaders, MeasuredPlace place, SiteDress dress, Func<Vector3, float?> up, Action<string, bool, string> check)
    {
        const string id = "valles-candor, finer";
        var finer = FinerCandor.Open(Path.GetFullPath(folder))!;
        var widths = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(folder, OrbitalDress.Folder, "blocs.f32"))).ToArray();
        foreach (var (name, slope) in new[] { ("flat ground", 0f), ("a slope of 22 degrees", .4f) })
        {
            // Each boulder alone, as the visit makes it.
            var (tall, wide, hanging) = (new List<float>(), new List<float>(), 0);
            for (var i = 0; i < finer.BoulderHeights.Count; i++)
            {
                var alone = new List<Vertex>();
                FinerStones.Add(alone, new(new(0, 0), widths[(3 * i) + 2], OrbitalDress.Mix(i, 77), true, .5f, 1, .3f), .1f, finer.BoulderHeights[i], (x, _) => x * slope);
                tall.Add(alone.Max(v => v.Position.Y) / finer.BoulderHeights[i]);
                var seen = alone.Where(v => v.Position.Y > v.Position.X * slope).ToArray();
                wide.Add(MathF.Max(seen.Max(v => v.Position.X) - seen.Min(v => v.Position.X), seen.Max(v => v.Position.Z) - seen.Min(v => v.Position.Z)) / widths[(3 * i) + 2]);
                if (alone.Min(v => v.Position.Y - (v.Position.X * slope)) > 0) hanging++;
            }

            tall.Sort();
            wide.Sort();
            float At(List<float> of, float share) => of[(int)(share * (of.Count - 1))];
            check($"{id}: on {name}, the boulders are as high as their shadows say and as wide as listed", tall.Count == 458 && hanging == 0 && MathF.Abs(At(tall, .5f) - 1) < .15f && At(tall, .05f) > .7f && At(tall, .95f) < 1.6f && At(wide, .05f) > .7f && At(wide, .95f) < 1.35f,
                $"height, times what was read: {At(tall, .05f):F2}, {At(tall, .5f):F2}, {At(tall, .95f):F2}; width: {At(wide, .05f):F2}, {At(wide, .5f):F2}, {At(wide, .95f):F2} (5, 50 and 95 %)");
        }

        var even = FinerCandor.Smaller([.. Enumerable.Repeat((byte)77, 13 * 6 * 4)], 13, 6, 4);
        check($"{id}: a picture's smaller sizes keep its brightness", even.Length == 4 * ((13 * 6) + (6 * 3) + (3 * 1) + 1) && even.All(b => b == 77), "");
        check($"{id}: each picture holds all its sizes", dress.Pictures.All(p => p.Texels.Length == p.BytesPerTexel * Enumerable.Range(0, p.Mips ? BitOperations.Log2((uint)Math.Max(p.Width, p.Height)) + 1 : 1).Sum(l => Math.Max(1, p.Width >> l) * Math.Max(1, p.Height >> l))), string.Join(", ", dress.Pictures.Select(p => $"{p.Width} x {p.Height}")));
        // Shadows past the wide map. A block 2 m wide and 1 m high, the sun 45 degrees up in the west: its shadow goes east.
        var west = Vector3.Normalize(new(-1, 1, 0));
        float Ends(float slope) { var x = 0f; while (x < 20 && FarShade.Hides(new(x, 0), x * slope, 2, 1, west)) x += .01f; return x; }
        var (level, falls) = (Ends(0), Ends(-.3f));
        check($"{id}: a far shadow is as long as the sun and the slope make it", MathF.Abs(level - MathF.Sqrt(1 + (.92f * .92f))) < .03f && falls > level * 1.2f && !FarShade.Hides(new(-1.2f, 0), 0, 2, 1, west), $"{level:F2} m on flat ground, {falls:F2} m on ground that falls away by 30 %");
        var (off, count) = (0f, 0);
        for (var i = 0; i < 400; i++)
        {
            var stone = new OrbitalDress.Stone(new(0, 0), .3f + (.004f * i), OrbitalDress.Mix(i, 991), false, i % 3 == 0 ? -1 : i / 400f, .5f, .3f);
            var alone = new List<Vertex>();
            FinerStones.Add(alone, stone, .03f, null, (_, _) => 0);
            off += alone.Max(v => v.Position.Y) / FinerStones.Tall(stone, null);
            count++;
        }

        check($"{id}: far shadows count each stone as high as it is drawn", MathF.Abs((off / count) - 1) < .12f, $"{off / count:F2} times on average");
        var shade = dress.Pictures.Single(p => p.Name == "candor far shade");
        var places = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(folder, OrbitalDress.Folder, "blocs.f32"))).ToArray();
        var sun = Geometry.SunDirection(MeasuredPlace.Candor.Sun);
        var (dark, clear, looked) = (0, 0, 0);
        for (var i = 0; i < finer.BoulderHeights.Count; i++)
        {
            var at = new Vector2(places[3 * i], places[(3 * i) + 1]);
            if (at.Length() < 60) continue;
            var away = -Vector2.Normalize(new(sun.X, sun.Z));
            int Shade(Vector2 p) { var g = (p - finer.ShadeFirst) / FarShade.Step; var (c, r) = ((int)MathF.Round(g.X), (int)MathF.Round(g.Y)); return c < 0 || r < 0 || c >= FarShade.Side || r >= FarShade.Side ? -1 : shade.Texels[(r * FarShade.Side) + c]; }
            var (behind, before) = (Shade(at + (away * ((.5f * widths[(3 * i) + 2]) + (.3f * finer.BoulderHeights[i])))), Shade(at - (away * ((.8f * widths[(3 * i) + 2]) + .5f))));
            if (behind < 0 || before < 0) continue;
            looked++;
            if (behind > 127) dark++;
            if (before < 64) clear++;
        }

        check($"{id}: past the wide map every boulder lays a shadow away from the sun", looked > 300 && dark > .9f * looked && clear > .8f * looked, $"{looked} boulders: {dark} dark behind, {clear} clear before");
        Faults(Path.Combine(folder, OrbitalDress.Folder), Path.Combine(folder, FinerCandor.Folder), shaders, place, check);
    }

    // Each file with one other byte, one byte short, one more, gone; then the folder itself gone, or no folder at all. With a
    // second folder, the first stays good and the faults go into the second.
    private static void Faults(string good, string? second, string? shaders, MeasuredPlace place, Action<string, bool, string> check)
    {
        var what = second is null ? "valles-candor" : "valles-candor, finer";
        var temporary = Directory.CreateTempSubdirectory("dress-").FullName;
        try
        {
            string Copy(string from, string name, PinnedFile[] files)
            {
                var to = Directory.CreateDirectory(Path.Combine(temporary, name)).FullName;
                foreach (var file in files) File.Copy(Path.Combine(from, file.Name), Path.Combine(to, file.Name));
                return to;
            }

            var folder = Copy(good, OrbitalDress.Folder, OrbitalDress.CandorFiles);
            var known = OrbitalDress.CandorFiles;
            if (second is not null) (folder, known) = (Copy(second, FinerCandor.Folder, FinerCandor.Files), FinerCandor.Files);
            var (tried, refused) = (0, 0);
            foreach (var file in known)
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

            check($"{what}: a look changed by one byte, cut, longer or missing a file is refused", refused == tried, $"{refused} of {tried}");
            check($"{what}: put right again, it opens", OrbitalDress.Candor(temporary, place) is { } whole && whole.Pictures.Count > 0 == second is not null, "");
            Directory.Delete(folder, true);
            if (second is null) check($"{what}: no folder is no look, not a fault", OrbitalDress.Candor(temporary, place) is null, "");
            else
            {
                var first = OrbitalDress.Candor(temporary, place)!;
                var alone = shaders is null || SiteShaders.Read(first.Fragment(Path.GetFullPath(shaders))).Count() == 2;
                check($"{what}: without its folder the first look is back", first.Pictures.Count == 0 && alone && Math.Abs((first.Stones.Length / 3) - 122488) < 60 && Math.Abs((first.Hills.Length / 3) - 931580) < 60, $"{first.Stones.Length / 3} triangles of stones and {first.Hills.Length / 3} of hills, as before this look existed");
            }

            File.WriteAllText(folder, "");
            var stopped = false;
            try { OrbitalDress.Candor(temporary, place); }
            catch (Exception e) when (e is InvalidDataException or IOException) { stopped = true; }
            check($"{what}: a file in the place of the folder is refused", stopped, "");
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

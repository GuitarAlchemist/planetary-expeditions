using System.Numerics;
using System.Runtime.InteropServices;
using PlanetaryExpeditions;

/// <summary>The far seam of Hellas may change what is drawn far away, and nothing else.</summary>
internal static class SeamCheck
{
    private static readonly (int Posts, double PostMeters)[] Small = [(5, 20), (5, 40)];

    /// <summary>Made-up grids: what the guard lets through and what it refuses.</summary>
    public static void Rules(Action<string, bool, string> check)
    {
        check("a far seam that keeps to its rules is taken", Taken(_ => { }, _ => { }), "");
        check("one that moves a measured post is refused", !Taken(a => a[0][12] = a[1][12] = -1, _ => { }), "");
        check("one post with two heights is refused", !Taken(a => a[1][12 - 1] = -3, _ => { }), "");
        check("a wild value is refused", !Taken(a => a[1][0] = -201, _ => { }), "");
        check("a hole is refused", !Taken(a => a[1][0] = float.NaN, _ => { }), "");
        check("another size is refused", !Taken(a => a[1] = new float[24], _ => { }), "");
        check("a mask of another size is refused", !Taken(_ => { }, s => s[0] = new byte[24]), "");

        // The two grids share nine posts; the middle one is HiRISE, the others MOLA.
        static bool Taken(Action<float[][]> change, Action<byte[][]> mask)
        {
            float[][] added = [new float[25], new float[25]];
            byte[][] sources = [new byte[25], new byte[25]];
            (sources[0][12], sources[1][12]) = (1, 1);
            for (var i = 0; i < 25; i++) if (i != 12) (added[0][i], added[1][i]) = (-2, -2);
            change(added);
            mask(sources);
            try { FarSeam.Guard(added, sources, Small); }
            catch (InvalidDataException) { return false; }
            return true;
        }
    }

    public static void Hellas(string folder, Action<string, bool, string> check)
    {
        const string id = "hellas-rubans";
        var entry = SiteCatalog.All.Single(e => e.Id == id);
        var place = CameraPlace.LoadForTheMenu(Path.Combine(folder, "hellas-rubans-2m-camera.json"));
        var (scene, plain) = (entry.Load(folder), place.BuildAround());
        var said = string.Join(" ", scene.Lines(true)) + string.Join(" ", scene.Lines(false));
        if (FarSeam.Load(folder, place.Place) is not { } added)
        {
            check($"{id}: without its far seam, the false step is drawn and said", Same(scene.Around!, plain) && said.Contains("fausse marche") && said.Contains("false step"), "");
            return;
        }

        var joined = scene.Around!;
        check($"{id}: the screen says the far relief is joined for the eye", said.Contains("POUR L'OEIL") && said.Contains("FOR THE EYE") && !said.Contains("fausse marche"), "");
        var (moved, sideways) = (0, 0);
        for (var i = 0; i < plain.Length; i++)
        {
            if (plain[i].Position.Y != joined[i].Position.Y) moved++;
            if (plain[i].Position.X != joined[i].Position.X || plain[i].Position.Z != joined[i].Position.Z || plain[i].Color != joined[i].Color) sideways++;
        }

        check($"{id}: the far seam moves corners up and down only", joined.Length == plain.Length && moved > 0 && sideways == 0, $"{moved} of {plain.Length} corners");
        var drawn = plain.Zip(joined, (a, b) => b.Position.Y - a.Position.Y).ToArray();
        check($"{id}: what is drawn is what the files say, the right way up", MathF.Abs(drawn.Min() - added.Min(a => a.Min())) < .01f && MathF.Abs(drawn.Max() - added.Max(a => a.Max())) < .01f, $"{drawn.Min():F2} to {drawn.Max():F2} m");
        check($"{id}: the place keeps its own scenery and heights", Same(place.BuildAround(), plain), "drawn again without it, byte for byte");

        // Every step across the edge of the survey in the finest grid, before and after.
        var grid = place.Place.Around[^3];
        var up = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(folder, grid.Heights.Name))).ToArray();
        var source = File.ReadAllBytes(Path.Combine(folder, grid.Source.Name));
        var (before, after) = (new List<float>(), new List<float>());
        for (var i = 0; i < up.Length - 1; i++)
        {
            if ((i + 1) % grid.Posts == 0 || source[i] == source[i + 1]) continue;
            before.Add(MathF.Abs(up[i + 1] - up[i]));
            after.Add(MathF.Abs(up[i + 1] + added[^3][i + 1] - up[i] - added[^3][i]));
        }

        check($"{id}: no step is left where the two surveys meet", before.Max() > 40 && after.Max() < 5, $"{before.Count} places, the highest {before.Max():F1} m before, {after.Max():F1} m after");

        // The same flight with and without it: the camera's own limits do not know of the seam.
        var (one, two, apart) = (scene.View, new PlaceView(new PlaceCamera(place)), 0);
        var random = new Random(5);
        for (var i = 0; i < 20_000; i++)
        {
            var (turn, climb, ahead, side, rise) = (random.NextSingle() - .5f, (random.NextSingle() - .5f) * .2f, random.Next(-1, 2), random.Next(-1, 2), random.Next(-1, 2));
            foreach (var view in (ISiteView[])[one, two])
            {
                view.Turn(turn, climb);
                view.Move(ahead, side, rise, .1f, true);
            }

            if (one.Eye != two.Eye || one.AboveRelief != two.AboveRelief || one.Stopped != two.Stopped) apart++;
        }

        check($"{id}: the camera flies exactly as without it", apart == 0, "20000 moves");
        Faults(folder, place, check);
    }

    private static void Faults(string folder, CameraPlace place, Action<string, bool, string> check)
    {
        var copy = Directory.CreateTempSubdirectory("planetary-seam-").FullName;
        try
        {
            var seam = Directory.CreateDirectory(Path.Combine(copy, FarSeam.Folder)).FullName;
            foreach (var grid in place.Place.Around) File.Copy(Path.Combine(folder, grid.Source.Name), Path.Combine(copy, grid.Source.Name));
            var files = Directory.GetFiles(Path.Combine(folder, FarSeam.Folder), "*.f32").Order().ToArray();
            foreach (var file in files) File.Copy(file, Path.Combine(seam, Path.GetFileName(file)));
            var good = FarSeam.Load(copy, place.Place) is not null;
            var refused = 0;
            foreach (var file in files.Select(f => Path.Combine(seam, Path.GetFileName(f))))
            {
                var bytes = File.ReadAllBytes(file);
                var flipped = (byte[])bytes.Clone();
                flipped[4] ^= 1; // the last bit of a far post: only the fingerprint can tell
                foreach (var wrong in new[] { flipped, bytes[..^4], null })
                {
                    if (wrong is null) File.Delete(file);
                    else File.WriteAllBytes(file, wrong);
                    try { FarSeam.Load(copy, place.Place); }
                    catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { refused++; }
                }

                File.WriteAllBytes(file, bytes);
            }

            check($"{place.Place.Id}: a far seam altered, cut or not whole is refused", good && refused == 3 * files.Length && files.Length == 3, $"{refused} of {3 * files.Length}, and the whole one is taken");
        }
        finally
        {
            Directory.Delete(copy, true); // the new folder only
        }
    }

    private static bool Same(Vertex[] a, Vertex[] b) => MemoryMarshal.AsBytes(a.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.AsSpan()));
}

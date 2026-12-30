using System.Numerics;
using System.Runtime.InteropServices;
using PlanetaryExpeditions;

/// <summary>The quiet ground of a place may change what is drawn of the tile, and nothing else.</summary>
internal static class QuietCheck
{
    private const int Side = 641;

    /// <summary>A made-up tile of 9 posts a side: what the guard refuses, and what drawing does.</summary>
    public static void Rules(Action<string, bool, string> check)
    {
        check("a quiet ground that keeps to its rules is taken", Taken(_ => { }, 81), "");
        check("one that moves the edge of the tile is refused", !Taken(a => a[9 + 4] = .1f, 81) && !Taken(a => a[(4 * 9) + 7] = .1f, 81) && !Taken(a => a[4] = .1f, 81), "");
        check("one that moves a post more than a metre is refused", !Taken(a => a[40] = -1.01f, 81), "");
        check("one with a hole is refused", !Taken(a => a[40] = float.NaN, 81), "");
        check("one of another size is refused", !Taken(_ => { }, 80), "");

        // A plane that climbs to the east, one post raised in its middle.
        var added = new float[81];
        added[40] = .5f;
        var flat = Plane();
        var drawn = QuietGround.Draw(flat, added, 9);
        Vertex At(Vertex[] mesh, int column, int row) => mesh.First(v => v.Position.X == column * .7f && v.Position.Z == row * 1.1f);
        check("a raised post goes up by what the file says, and nothing goes sideways", MathF.Abs(At(drawn, 4, 4).Position.Y - At(flat, 4, 4).Position.Y - .5f) < 1e-5f && flat.Zip(drawn).All(p => p.First.Position.X == p.Second.Position.X && p.First.Position.Z == p.Second.Position.Z && p.First.Color == p.Second.Color), "");
        var (west, east, north, south) = (At(drawn, 3, 4).Normal, At(drawn, 5, 4).Normal, At(drawn, 4, 3).Normal, At(drawn, 4, 5).Normal);
        check("the ground beside it faces away from it", west.X < At(flat, 3, 4).Normal.X && east.X > At(flat, 5, 4).Normal.X && north.Z < 0 && south.Z > 0, "");
        check("far from it, nothing changes, to the byte", flat.Zip(drawn).Where(p => Math.Abs(p.First.Position.X - 2.8f) + Math.Abs(p.First.Position.Z - 4.4f) > 2.3f).All(p => p.First.Equals(p.Second)), "");

        static bool Taken(Action<float[]> change, int length)
        {
            var added = new float[length];
            added[40] = 1;
            change(added);
            try { QuietGround.Guard(added, 9); }
            catch (InvalidDataException) { return false; }
            return true;
        }

        static Vertex[] Plane()
        {
            var normal = Vector3.Normalize(new(-.1f, 1, 0));
            Vertex Corner(int c, int r) => new(new(c * .7f, c * .07f, r * 1.1f), normal, new(.42f, .22f, .13f));
            return [.. from r in Enumerable.Range(0, 8) from c in Enumerable.Range(0, 8) from v in new[] { Corner(c, r), Corner(c, r + 1), Corner(c + 1, r + 1), Corner(c, r), Corner(c + 1, r + 1), Corner(c + 1, r) } select v];
        }
    }

    public static void Argyre(string folder, Action<string, bool, string> check) => Whole(folder, "argyre-galle", check);

    /// <summary>Only when its bricks were laid on the drawn ground: older bricks still show the measured one.</summary>
    public static void Hellas(string folder, Action<string, bool, string> check)
    {
        const string id = "hellas-rubans";
        if (!Directory.Exists(Path.Combine(folder, QuietGround.Folder))) return;
        Whole(folder, id, check);
        var copy = Directory.CreateTempSubdirectory("planetary-quiet-").FullName;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + QuietGround.Folder + Path.DirectorySeparatorChar)))
            {
                var to = Path.Combine(copy, Path.GetRelativePath(folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            var refused = false;
            try { SiteCatalog.All.Single(e => e.Id == id).Load(copy); }
            catch (InvalidDataException) { refused = true; }
            check($"{id}: these bricks without the ground they were laid on are refused", refused, "");
        }
        finally
        {
            Directory.Delete(copy, true); // the new folder only
        }
    }

    private static void Whole(string folder, string id, Action<string, bool, string> check)
    {
        var scene = SiteCatalog.All.Single(e => e.Id == id).Load(folder);
        var tile = TerrainTile.Load(Path.Combine(folder, $"{id}.json"));
        var (plain, added) = (tile.RegionalNativeGroundMesh(), QuietGround.Load(folder, Side, id));
        check($"{id}: the screen says the small bumps are smoothed for the eye", string.Join(" ", scene.Lines(true)).Contains("POUR L'OEIL") && string.Join(" ", scene.Lines(false)).Contains("FOR THE EYE"), "");
        UpAndDown(id, plain, scene.Near, added, check);

        // What stands on the ground stands on the ground that is drawn.
        var place = CameraPlace.LoadForTheMenu(Path.Combine(folder, $"{id}-2m-camera.json"));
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

        check($"{id}: the camera flies exactly as over the measured ground", apart == 0, "20000 moves");
        check($"{id}: the stones stand on the drawn ground", Standing(scene, out var said), said);
        Faults(folder, id, Side, check);
    }

    /// <summary>The same place with and without its bricks: the camera must not know which ground is drawn.</summary>
    public static void Pangboche(string folder, SiteScene bare, SiteScene scene, Action<string, bool, string> check)
    {
        const string id = "olympus-pangboche";
        check($"{id}: the screen says the small bumps are smoothed for the eye", string.Join(" ", scene.Lines(true)).Contains("POUR L'OEIL") && string.Join(" ", scene.Lines(false)).Contains("FOR THE EYE") && !string.Join(" ", bare.Lines(true)).Contains("POUR L'OEIL"), "");
        UpAndDown(id, bare.Near, scene.Near, QuietGround.Load(folder, 512, id), check);
        bare.View.Reset();
        scene.View.Reset();
        check($"{id}: the height over the ground is still told from the measured relief", bare.View.Eye == scene.View.Eye && bare.View.AboveRelief == scene.View.AboveRelief, $"{scene.View.AboveRelief:F2} m");
        Faults(folder, id, 512, check);
        var copy = Directory.CreateTempSubdirectory("planetary-quiet-").FullName;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + QuietGround.Folder + Path.DirectorySeparatorChar)))
            {
                var to = Path.Combine(copy, Path.GetRelativePath(folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            var refused = false;
            try { SiteCatalog.All.Single(e => e.Id == id).Load(copy); }
            catch (InvalidDataException) { refused = true; }
            check($"{id}: these bricks without the ground they were laid on are refused", refused, "");
        }
        finally
        {
            Directory.Delete(copy, true); // the new folder only
        }
    }

    private static void UpAndDown(string id, Vertex[] plain, Vertex[] drawn, float[] added, Action<string, bool, string> check)
    {
        var (moved, sideways, worst, edge) = (0, 0, 0f, 0);
        var (low, high) = (new Vector2(plain.Min(v => v.Position.X), plain.Min(v => v.Position.Z)), new Vector2(plain.Max(v => v.Position.X), plain.Max(v => v.Position.Z)));
        for (var i = 0; i < plain.Length; i++)
        {
            var (a, b) = (plain[i], drawn[i]);
            var rise = b.Position.Y - a.Position.Y;
            if (rise != 0) moved++;
            worst = MathF.Max(worst, MathF.Abs(rise));
            if (a.Position.X != b.Position.X || a.Position.Z != b.Position.Z || a.Color != b.Color) sideways++;
            if ((a.Position.X == low.X || a.Position.X == high.X || a.Position.Z == low.Y || a.Position.Z == high.Y) && !a.Equals(b)) edge++;
        }

        check($"{id}: corners go up and down only, a metre at most, and the edge keeps its bytes", drawn.Length == plain.Length && moved > 0 && sideways == 0 && edge == 0 && worst <= QuietGround.MostMeters + .001f, $"{moved} of {plain.Length} corners, {worst:F2} m at most, {MathF.Sqrt(added.Average(v => v * v)):F2} m on average");
    }

    // Each stone's lowest corner is in the ground and its highest above it, by the drawn triangles' own corners around it.
    private static bool Standing(SiteScene scene, out string said)
    {
        var up = new Dictionary<(int, int), float>();
        var (west, north) = (scene.Near.Min(v => v.Position.X), scene.Near.Min(v => v.Position.Z));
        var (stepEast, stepSouth) = ((scene.Near.Max(v => v.Position.X) - west) / (Side - 1), (scene.Near.Max(v => v.Position.Z) - north) / (Side - 1));
        foreach (var v in scene.Near) up[((int)MathF.Round((v.Position.X - west) / stepEast), (int)MathF.Round((v.Position.Z - north) / stepSouth))] = v.Position.Y;
        var (floating, buried, stones) = (0, 0, 0);
        var all = scene.Bricks!.Stones;
        // Every triangle under or over the ground it covers; a stone is a run of triangles of one width, told apart by leaps of more than a metre.
        for (var start = 0; start < all.Length;)
        {
            var (end, lowest, highest) = (start, float.MaxValue, float.MinValue);
            while (end < all.Length && MathF.Floor(all[end].Color.X / 2) == MathF.Floor(all[start].Color.X / 2) && Vector3.Distance(all[end].Position, all[start].Position) < 1)
            {
                var at = all[end++].Position;
                var (x, z) = ((at.X - west) / stepEast, (at.Z - north) / stepSouth);
                var (c, r) = (Math.Clamp((int)x, 0, Side - 2), Math.Clamp((int)z, 0, Side - 2));
                (x, z) = (x - c, z - r);
                float a = up[(c, r)], b = up[(c + 1, r)], d = up[(c + 1, r + 1)], e = up[(c, r + 1)];
                var over = at.Y - (x >= z ? a + ((b - a) * x) + ((d - b) * z) : a + ((d - e) * x) + ((e - a) * z));
                (lowest, highest) = (MathF.Min(lowest, over), MathF.Max(highest, over));
            }

            (stones, floating, buried, start) = (stones + 1, floating + (lowest > 0 ? 1 : 0), buried + (highest < 0 ? 1 : 0), end);
        }

        said = $"{stones} stones, {floating} above the ground, {buried} wholly under it";
        return floating <= stones / 1000 && buried <= stones / 1000;
    }

    private static void Faults(string folder, string id, int side, Action<string, bool, string> check)
    {
        var copy = Directory.CreateTempSubdirectory("planetary-quiet-").FullName;
        try
        {
            var inside = Directory.CreateDirectory(Path.Combine(copy, QuietGround.Folder)).FullName;
            var file = Path.Combine(inside, $"{id}-adouci.f32");
            var bytes = File.ReadAllBytes(Path.Combine(folder, QuietGround.Folder, $"{id}-adouci.f32"));
            File.WriteAllBytes(file, bytes);
            var good = QuietGround.Load(copy, side, id).Length == side * side;
            var flipped = (byte[])bytes.Clone();
            flipped[(side / 2 * side * 4) + (side / 2 * 4)] ^= 1; // the last bit of a post in the middle: only the fingerprint can tell
            var refused = 0;
            foreach (var wrong in new[] { flipped, bytes[..^4], null })
            {
                if (wrong is null) File.Delete(file);
                else File.WriteAllBytes(file, wrong);
                try { QuietGround.Load(copy, side, id); }
                catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { refused++; }
            }

            check($"{id}: a quiet ground altered, cut or absent is refused", good && refused == 3, $"{refused} of 3, and the whole one is taken");
        }
        finally
        {
            Directory.Delete(copy, true); // the new folder only
        }
    }
}

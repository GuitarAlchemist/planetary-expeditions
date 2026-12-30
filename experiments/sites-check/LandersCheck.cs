using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Landing places, some full of real rocks taller than the eye: Viking 1, Viking 2, Pathfinder, Spirit, InSight. Victoria, whose drawn ground is smoothed. And a list that grew longer.</summary>
internal static class LandersCheck
{
    public static readonly string[] Places = ["viking1", "viking2", "pathfinder", "spirit", "insight", "victoria"];

    /// <summary>The list fits the picture whatever its length, its rows answer where they are drawn, and up to twelve rows it is as it was.</summary>
    public static void List(Action<string, bool, string> check)
    {
        foreach (var (size, rows) in new[] { ((1280, 720), SiteCatalog.All.Count + 2), ((1280, 720), 18), ((1920, 1080), 16), ((3840, 2160), 16) })
        {
            var frame = SiteMenu.Frame(size, rows);
            var inside = frame.Y >= 4 && frame.Y + frame.Height <= size.Item2 - 4;
            var seen = Enumerable.Range(0, frame.Height).Select(y => SiteMenu.RowAt(size, rows, new(frame.X + 40, frame.Y + y + .5f))).Where(row => row >= 0).ToArray();
            var ordered = seen.SequenceEqual(seen.Order()) && seen.Distinct().Count() == rows && seen.GroupBy(row => row).Select(g => g.Count()).Distinct().Count() == 1;
            check($"the list of {rows} rows fits {size.Item1} by {size.Item2}, and each row answers", inside && ordered, $"{frame.Height} pixels high, {seen.Length / rows} a row");
        }

        check("up to twelve rows the list keeps its size", Enumerable.Range(1, 12).All(rows => SiteMenu.Frame((1280, 720), rows).Height == 48 + (46 * rows) + 74), "");
    }

    /// <summary>What the smoothed relief may and may not do, on a made-up tile of 6 by 5 posts.</summary>
    public static void Smoothed(Action<string, bool, string> check)
    {
        static bool Taken(Action<float[]> change)
        {
            var added = new float[30];
            change(added);
            try { SmoothedRelief.Guard(added, 6, 5, 2.5f); }
            catch (InvalidDataException) { return false; }
            return true;
        }

        check("a smoothed relief that keeps to its rules is taken", Taken(a => a[(2 * 6) + 2] = 2.5f), "");
        check("one that moves a post too far, moves the edge, holds a hole or has another size is refused", !Taken(a => a[(2 * 6) + 2] = 2.51f) && !Taken(a => a[(1 * 6) + 2] = .1f) && !Taken(a => a[(2 * 6) + 4] = .1f) && !Taken(a => a[(2 * 6) + 2] = float.NaN)
            && !Refuses(new float[29]), "");

        static bool Refuses(float[] added)
        {
            try { SmoothedRelief.Guard(added, 6, 5, 2.5f); }
            catch (InvalidDataException) { return false; }
            return true;
        }
    }

    /// <summary>Victoria: the camera keeps clear of the drawn ground too, and the tile's edge is drawn where it is measured.</summary>
    private static void Drawn(SiteScene scene, Action<string, bool, string> check)
    {
        var posts = scene.Near.GroupBy(v => ((int)MathF.Floor(v.Position.X), (int)MathF.Floor(v.Position.Z))).ToDictionary(g => g.Key, g => g.Max(v => v.Position.Y));
        var (random, view, lowest) = (new Random(9), scene.View, float.MaxValue);
        view.Reset();
        for (var i = 0; i < 40_000; i++)
        {
            if (i % 60 == 0) view.Turn((random.NextSingle() - .5f) * 3, 0);
            view.Move(1, 0, i % 3 == 0 ? -1 : 0, .05f, i % 7 == 0);
            var eye = view.Eye;
            if (posts.TryGetValue(((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)), out var ground)) lowest = MathF.Min(lowest, eye.Y - ground);
        }

        view.Reset();
        check("victoria: the camera keeps clear of the drawn ground too", lowest > 1, $"nearest drawn post under the eye {lowest:F2} m");
    }

    /// <summary>Flown low on purpose, and measured against the corners of the rocks themselves.</summary>
    public static void Place(SiteScene scene, Action<string, bool, string> check)
    {
        var tops = scene.Bricks!.Stones.GroupBy(v => ((int)MathF.Floor(v.Position.X), (int)MathF.Floor(v.Position.Z))).ToDictionary(g => g.Key, g => g.Select(v => v.Position).ToArray());
        var (random, view, nearest, climbed, moved) = (new Random(5), scene.View, float.MaxValue, 0f, 0f);
        view.Reset();
        for (var i = 0; i < 40_000; i++)
        {
            if (i % 40 == 0) view.Turn((random.NextSingle() - .5f) * 3, 0);
            var before = view.Eye;
            view.Move(1, 0, i % 3 == 0 ? -1 : 0, .05f, false);
            var eye = view.Eye;
            moved += Vector3.Distance(before, eye);
            if (view.AboveRelief > climbed) climbed = view.AboveRelief;
            var (x, z) = ((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z));
            for (var j = 0; j < 9; j++)
            {
                if (!tops.TryGetValue((x + (j % 3) - 1, z + (j / 3) - 1), out var near)) continue;
                foreach (var p in near) nearest = MathF.Min(nearest, Vector3.DistanceSquared(p, eye));
            }
        }

        check($"{scene.Id}: the low camera goes over the rocks, never into one", MathF.Sqrt(nearest) >= SiteCatalog.LowOver - .01f && moved > 300, $"{moved:F0} m flown low, nearest corner of a rock {MathF.Sqrt(nearest):F2} m, up to {climbed:F1} m over the relief to pass");
        view.Reset();
        if (scene.Id == "victoria") Drawn(scene, check);
        var reach = scene.Id switch { "victoria" => 500, "insight" => 60, _ => 80 };
        check($"{scene.Id}: shadows reach {reach} m", scene.Shadow(view.Eye, 2048).Radius == reach, "");
    }

    /// <summary>One bit changed in any grid, or any file gone, or another place's bricks: refused.</summary>
    public static void Damaged(SiteEntry entry, string places, Action<string, bool, string> check)
    {
        var copy = Path.Combine(Path.GetTempPath(), "landers-" + Guid.NewGuid().ToString("N"));
        var from = Path.Combine(places, entry.Folder);
        Directory.CreateDirectory(Path.Combine(copy, "briques"));
        var files = Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(from, f)).Order().ToArray();
        foreach (var file in files) Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, file))!);
        foreach (var file in files) File.Copy(Path.Combine(from, file), Path.Combine(copy, file));
        var accepted = new List<string>();
        foreach (var file in files)
        {
            var (path, whole) = (Path.Combine(copy, file), File.ReadAllBytes(Path.Combine(from, file)));
            File.Delete(path);
            if (Opens(entry, copy)) accepted.Add(file + " absent");
            if (!file.EndsWith(".json", StringComparison.Ordinal))
            {
                var changed = (byte[])whole.Clone();
                changed[changed.Length / 2] ^= 1;
                File.WriteAllBytes(path, changed);
                if (Opens(entry, copy)) accepted.Add(file + " changed");
            }

            File.WriteAllBytes(path, whole);
        }

        var other = Path.Combine(places, Places[(Array.IndexOf(Places, entry.Id) + 1) % Places.Length], "briques");
        foreach (var file in Directory.EnumerateFiles(other)) File.Copy(file, Path.Combine(copy, "briques", Path.GetFileName(file)), true);
        if (Opens(entry, copy)) accepted.Add("the bricks of another place");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(from, "briques"))) File.Copy(file, Path.Combine(copy, "briques", Path.GetFileName(file)), true);
        check($"{entry.Id}: a damaged, missing or mixed file is refused, and the place opens again once repaired", accepted.Count == 0 && Opens(entry, copy), $"{files.Length} files{(accepted.Count == 0 ? "" : ", taken: " + string.Join(", ", accepted))}");
        Directory.Delete(copy, true);
    }

    private static bool Opens(SiteEntry entry, string folder)
    {
        try { return entry.Load(folder).Near.Length > 0; }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IOException) { return false; }
    }
}

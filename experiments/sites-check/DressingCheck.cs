using System.Runtime.CompilerServices;
using PlanetaryExpeditions;

/// <summary>A place without what it wears: never silently. Each folder is taken away from a copy, then put back.</summary>
internal static class DressingCheck
{
    public static void Rules(Action<string, bool, string> check) => Rules(check, "");

    private static void Rules(Action<string, bool, string> check, string _, [CallerFilePath] string here = "")
    {
        var named = SiteCatalog.All.SelectMany(e => SiteDressing.Of(e.Id).Select(f => $"{e.Folder}/{f}")).ToHashSet();
        var forgotten = SitePins.All.Keys.Where(k => k.Contains('/') && !named.Contains(k) && !SiteDressing.OnlyWhenAsked.Contains(k)).ToArray();
        check("every pinned folder beside a relief is one whose absence is said", forgotten.Length == 0, string.Join(", ", forgotten));

        var list = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../scripts/places.sha256"));
        var sums = File.ReadLines(list).Select(l => l.Split("  ", 2)).ToDictionary(l => l[1], l => l[0]);
        var other = SitePins.All.SelectMany(f => f.Value.Select(file => (Path: $"{f.Key}/{file.Name}", file.Forms))).Where(f => !sums.TryGetValue(f.Path, out var sum) || f.Forms.All(form => form.Sha256 != sum)).Select(f => f.Path).ToArray();
        check("the list that Start-Sites.ps1 compares with has the fingerprints of the app", other.Length == 0, string.Join(", ", other.Take(5)));

        var nowhere = Path.Combine(Path.GetTempPath(), $"planetary-no-places-{Guid.NewGuid():N}");
        var report = SiteDressing.Report(nowhere, null).ToArray();
        check("the report at the start has a line for Jezero and one for each place", report.Length == 1 + SiteCatalog.All.Count && report[0].Contains("BARE") && report.Skip(1).All(l => l.EndsWith("NOT THERE", StringComparison.Ordinal)), string.Join("; ", report.Take(2)));
    }

    public static void Places(string root, Action<string, bool, string> check)
    {
        foreach (var entry in SiteCatalog.All.Where(e => SiteDressing.Of(e.Id).Count > 0))
        {
            var copy = Path.Combine(Path.GetTempPath(), $"planetary-dressing-{Guid.NewGuid():N}");
            try
            {
                Copy(Path.Combine(root, entry.Folder), Path.Combine(copy, entry.Folder));
                var place = Path.Combine(copy, entry.Folder);
                check($"{entry.Id}: whole, it misses nothing and says nothing of it", Whole(entry, place) && Said(copy, entry).EndsWith(")", StringComparison.Ordinal), Said(copy, entry));
                foreach (var name in SiteDressing.Of(entry.Id))
                {
                    var aside = Path.Combine(copy, "aside");
                    Directory.Move(Path.Combine(place, name), aside);
                    var (told, how) = Told(entry, place, name);
                    var logged = Said(copy, entry).Contains($"INCOMPLETE, no folder {name}");
                    Directory.Move(aside, Path.Combine(place, name));
                    check($"{entry.Id} without {name}: said by its name in both languages, and never shown by a tour", told && logged, how);
                }

                check($"{entry.Id}: all of it back, it opens whole again", Whole(entry, place), "");
            }
            finally { if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true); }
        }
    }

    private static bool Whole(SiteEntry entry, string place)
    {
        var scene = SiteGuide.Load(entry, place, french: true);
        SiteGuide.Whole(scene, french: true);
        return scene.Missing is null && SiteGuide.Words(scene, true).SequenceEqual(scene.Lines(true));
    }

    private static (bool Told, string How) Told(SiteEntry entry, string place, string name)
    {
        SiteScene scene;
        try { scene = SiteGuide.Load(entry, place, french: true); }
        catch (InvalidDataException e) { return (e.Message == $"dossier absent : {name}", $"refused: {e.Message}"); }

        var (fr, en) = (SiteGuide.Words(scene, true), SiteGuide.Words(scene, false));
        var shown = fr.Length == 5 && en.Length == 5 && fr[0].EndsWith($": dossier {name} absent", StringComparison.Ordinal) && en[0].EndsWith($": folder {name} is not there", StringComparison.Ordinal);
        try { SiteGuide.Whole(scene, french: true); }
        catch (InvalidDataException e) { return (shown && e.Message == fr[0], $"opens and says: {fr[0]}"); }

        return (false, "a tour would show it");
    }

    private static string Said(string root, SiteEntry entry) => SiteDressing.Report(root, null).Single(l => l.StartsWith(entry.Id + ":", StringComparison.Ordinal));

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.EnumerateDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
    }
}

namespace PlanetaryExpeditions;

/// <summary>What a place wears, and lies in a folder of its own beside the relief: nobody sees from the picture alone that it was forgotten.</summary>
/// <param name="Folder">The folder that is not there.</param>
/// <param name="Bare">Whether the relief is then naked, and not only less finished.</param>
internal readonly record struct MissingDress(string Folder, bool Bare)
{
    public string Said(bool french) => french
        ? $"{(Bare ? "RELIEF NU" : "HABILLAGE INCOMPLET")} : dossier {Folder} absent"
        : $"{(Bare ? "BARE RELIEF" : "UNFINISHED LOOK")}: folder {Folder} is not there";
}

/// <summary>
/// The folders that each place was delivered with. Pangboche, Candor and Hellas open without some of theirs, and say so on screen;
/// every other place is refused then. TO ADD A PLACE WITH SUCH A FOLDER: name it here, sites-check compares this with what is pinned.
/// </summary>
internal static class SiteDressing
{
    private const string Bricks = "briques";

    private static readonly Dictionary<string, string[]> Worn = new()
    {
        ["valles-candor"] = [OrbitalDress.Folder, FinerCandor.Folder],
        ["olympus-pangboche"] = [Bricks, QuietGround.Folder],
        ["hellas-rubans"] = [Bricks, QuietGround.Folder, FarSeam.Folder],
        ["argyre-galle"] = [Bricks, QuietGround.Folder],
        ["victoria"] = [Bricks, QuietGround.Folder],
        ["opportunity-eagle"] = [Bricks],
        ["phoenix"] = [Bricks],
        ["viking1"] = [Bricks],
        ["viking2"] = [Bricks],
        ["pathfinder"] = [Bricks],
        ["spirit"] = [Bricks],
        ["gale-namib"] = [Bricks],
        ["insight"] = [Bricks],
    };

    /// <summary>Read only when a setting of its own asks for it, and the place is as it was judged without: its absence is no fault.</summary>
    public static readonly string[] OnlyWhenAsked = [$"jezero-sol-709/{MeasuredGround.DetailFolder}"];

    public static IReadOnlyList<string> Of(string id) => Worn.GetValueOrDefault(id, []);

    public static string[] Absent(string id, string folder) => [.. Of(id).Where(name => !Directory.Exists(Path.Combine(folder, name)))];

    /// <summary>One line a place, for the log: are its folders there? Their files are only checked when it opens, or by Start-Sites.ps1 -Verifier.</summary>
    public static IEnumerable<string> Report(string root, string? jezeroBricks)
    {
        yield return string.IsNullOrEmpty(jezeroBricks) ? $"jezero: BARE, {SiteBricks.Variable} is not set" : $"jezero: dressed ({Path.GetFileName(Path.TrimEndingDirectorySeparator(jezeroBricks))})";
        foreach (var entry in SiteCatalog.All)
        {
            var folder = Path.Combine(root, entry.Folder);
            var state = !Directory.Exists(folder) ? "NOT THERE"
                : Absent(entry.Id, folder) is { Length: > 0 } absent ? $"INCOMPLETE, no folder {string.Join(", ", absent)}"
                : Of(entry.Id).Count > 0 ? $"dressed ({string.Join(", ", Of(entry.Id))})" : "dressed";
            yield return $"{entry.Id}: {state}";
        }
    }
}

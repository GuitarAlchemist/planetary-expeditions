namespace PlanetaryExpeditions;

/// <summary>
/// What the capture of Candor may read and write. Nothing here is chosen by whoever starts it, except the name of the run.
/// </summary>
/// <param name="Place">The folder of Candor's eleven files.</param>
/// <param name="Cache">The folder of Jezero's landing tile.</param>
/// <param name="Output">A new folder for this run alone.</param>
internal sealed record CandorCapture(string Place, string Cache, string Output)
{
    public const string Argument = "--candor-capture";
    public const string Variable = "PLANETARY_CANDOR_CAPTURE";
    public const string Usage = "Usage: PLANETARY_CANDOR_CAPTURE=1 PlanetaryExpeditions --candor-capture RUN, from the repository's folder. RUN: 1 to 40 of a-z, 0-9 and -.";
    public const int Width = 3840, Height = 2160;

    /// <summary>The Jezero landing tile, as tools/TerrainImport writes it. Its description ends its lines as the system does.</summary>
    public static readonly PinnedFile JezeroTile = new("jezero-landing.json", new(950, "01872ddff3e555f92fa82736d3c8ef0e41aed34af83fa7f8f39179d6a1746998"), new(976, "9e0204827cea7017c0d8be1051b7b024687d7f2aadfa0f6d7e5933ddb7ccdeb2"));
    public static readonly PinnedFile JezeroPosts = new("jezero-landing.f32", new PinnedForm(512 * 512 * sizeof(float), "5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802"));

    /// <summary>Refuses everything but the one way in. Writes nothing.</summary>
    public static CandorCapture Plan(string[] args, IEnumerable<string> variables, string? allowed, string from)
    {
        if (allowed != "1") throw new InvalidDataException($"{Variable} is not 1. {Usage}");
        if (args is not [Argument, var run] || run.Length is < 1 or > 40 || !run.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')) throw new InvalidDataException(Usage);
        // The other settings of the app are looks made for Jezero, or name files. Some are read before this line.
        if (variables.FirstOrDefault(v => v.StartsWith("PLANETARY_", StringComparison.OrdinalIgnoreCase) && v.ToUpperInvariant() is not (Variable or "PLANETARY_REAL_TEXT" or "PLANETARY_TEXT_LANG")) is { } other) throw new InvalidDataException($"{other} is set, and this start takes no such setting");
        PinnedFolder.Straight(from);
        var output = Path.Combine(from, "artifacts", "candor-capture", $"run-{run}");
        return Exists(output) ? throw new InvalidDataException("this run already has a folder: choose another name") : new(Path.Combine(from, "data", "cache", "valles-candor"), Path.Combine(from, "data", "cache"), output);
    }

    /// <summary>Makes the new folder, and nothing if a folder above it leads elsewhere.</summary>
    public void Create()
    {
        var parent = Path.GetDirectoryName(Output)!;
        foreach (var folder in new[] { Path.GetDirectoryName(parent)!, parent })
        {
            if (!Exists(folder)) Directory.CreateDirectory(folder);
            PinnedFolder.Straight(folder);
        }

        if (Exists(Output)) throw new InvalidDataException("this run already has a folder: choose another name");
        Directory.CreateDirectory(Output);
        PinnedFolder.Straight(Output);
        if (Directory.EnumerateFileSystemEntries(Output).Any()) throw new InvalidDataException("the new folder is not empty");
    }

    // A link that leads nowhere counts too.
    private static bool Exists(string path) => Path.Exists(path) || new FileInfo(path).LinkTarget is not null;
}

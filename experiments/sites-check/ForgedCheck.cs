using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

/// <summary>
/// Files that agree with each other and are still not the ones the app knows: a description that lies about its tile, a map changed
/// together with the fingerprint written beside it, a file too long, a link. Each must be refused before any of it is believed.
/// </summary>
internal static class ForgedCheck
{
    /// <summary>Without any measured file: the list of what is known, and the way a file is held.</summary>
    public static void Rules(Action<string, bool, string> check)
    {
        var all = SitePins.All;
        var wanted = SiteCatalog.All.Where(e => e.Id is not "valles-candor").Select(e => e.Id is "jezero-delta" or "jezero-sol-709" ? e.Folder : e.Folder + "/briques").ToArray();
        check("every place with bricks has its files known to the byte, descriptions included", wanted.All(w => all.TryGetValue(w, out var files) && files.Any(f => f.Name == SitePins.SiteFile)), $"{all.Count} folders, {all.Sum(f => f.Value.Length)} files");
        check("every known file has a plain name, a length and a whole fingerprint", all.Values.SelectMany(f => f).All(f => Path.GetFileName(f.Name) == f.Name && f.Forms is [{ Bytes: > 0, Sha256.Length: 64 }]) && all.Values.All(f => f.Select(x => x.Name).Distinct().Count() == f.Length), "");

        var folder = Directory.CreateTempSubdirectory("planetary-held-").FullName;
        try
        {
            var file = Path.Combine(folder, "made-up.f32");
            var bytes = new byte[4096];
            new Random(3).NextBytes(bytes);
            PinnedFile[] known = [new("made-up.f32", new PinnedForm(bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))))];
            File.WriteAllBytes(file, bytes);
            var kept = false;
            using (var held = new PinnedFolder(folder, known))
            {
                try
                {
                    File.Delete(file);
                    File.WriteAllBytes(file, new byte[bytes.Length]);
                }
                catch (IOException) { kept = true; }

                check("what is read is what was checked, whatever happens to the file meanwhile", held.Bytes("made-up.f32").AsSpan().SequenceEqual(bytes) && (kept || !OperatingSystem.IsWindows()), kept ? "nobody could replace it while it was held" : "it was replaced on this system, and the checked bytes were kept");
            }

            var refused = 0;
            foreach (var wrong in new[] { new byte[bytes.Length], [.. bytes, 0], bytes[..^1] })
            {
                File.WriteAllBytes(file, wrong);
                if (Refused(() => new PinnedFolder(folder, known).Dispose())) refused++;
            }

            check("another file of the same length, a longer and a shorter one are refused", refused == 3, $"{refused} of 3");
            using (var sparse = new FileStream(file, FileMode.Create)) sparse.SetLength(400_000_000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var long_ = Refused(() => new PinnedFolder(folder, known).Dispose()) && Refused(() => PinnedFolder.ReadUpTo(file, 64 * 1024));
            check("a file of 400 MB is refused by its length, before any room is made for it", long_ && GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000, $"{(GC.GetAllocatedBytesForCurrentThread() - before) / 1000} kB used");
        }
        finally { Directory.Delete(folder, true); } // the new folder only
    }

    /// <summary>With the measured places: forged as somebody would who knows how the files refer to each other.</summary>
    public static void Places(string places, Action<string, bool, string> check)
    {
        var links = MayLink();
        if (!links) Console.WriteLine("NOT_RUN links in place of files and folders: this account may not make any (Windows asks for a right). The other forgeries go on.");
        foreach (var id in new[] { "jezero-delta", "viking1", "gale-namib", "argyre-galle", "hellas-rubans", "olympus-pangboche", "insight", "victoria", "jezero-sol-709" })
        {
            var entry = SiteCatalog.All.Single(e => e.Id == id);
            var from = Path.GetFullPath(Path.Combine(places, entry.Folder));
            var bricks = id is "jezero-delta" or "jezero-sol-709" ? "" : "briques";
            var tile = id switch { "jezero-delta" or "jezero-sol-709" => "relief.json", "olympus-pangboche" => null, _ => id + ".json" };
            var site = Path.Combine(bricks, SitePins.SiteFile);
            var taken = new List<string>();
            var tried = 0;
            var copy = Directory.CreateTempSubdirectory("planetary-forged-").FullName;
            void Whole()
            {
                foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(copy, Path.GetRelativePath(from, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    if (!File.Exists(to)) File.Copy(file, to);
                }
            }

            // One thing at a time: what was forged is taken away and copied again.
            void Try(string what, string[] touched, Action<string> forge)
            {
                Whole();
                forge(copy);
                tried++;
                if (!Refused(() => _ = entry.Load(copy).Near.Length)) taken.Add(what);
                foreach (var name in touched)
                {
                    var path = Path.Combine(copy, name);
                    if (Directory.Exists(path)) Directory.Delete(path); // only ever a link here
                    else File.Delete(path);
                }
            }

            if (tile is not null)
            {
                Try("another height of the anchor", [tile], c => Json(Path.Combine(c, tile), j => j["anchor"]!["elevationMeters"] = j["anchor"]!["elevationMeters"]!.GetValue<double>() + 100));
                Try("a tile moved 50 m east", [tile], c => Json(Path.Combine(c, tile), j => j["localFrame"]!["firstPixelEast"] = j["localFrame"]!["firstPixelEast"]!.GetValue<double>() + 50));
                Try("posts twice as far apart", [tile], c => Json(Path.Combine(c, tile), j => j["localFrame"]!["eastPerColumn"] = j["localFrame"]!["eastPerColumn"]!.GetValue<double>() * 2));
            }

            Try("another brightness in the settings", [site], c => Json(Path.Combine(c, site), j => j["constants"]!["SITE_GAIN"] = j["constants"]!["SITE_GAIN"]!.GetValue<double>() * 1.5));
            Try("stones changed, and their new fingerprint written beside them", [site, Path.Combine(bricks, "stones.f32")], c =>
            {
                var file = Path.Combine(c, bricks, "stones.f32");
                var bytes = File.ReadAllBytes(file);
                var east = BitConverter.ToSingle(bytes, 4) + 3; // the first stone, 3 m farther east
                BitConverter.TryWriteBytes(bytes.AsSpan(4), east);
                File.WriteAllBytes(file, bytes);
                Json(Path.Combine(c, site), j => j["files"]!["stones.f32"]!["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)));
            });
            if (links) Try("a map that is a link to the right file", [Path.Combine(bricks, "far.rgba16f")], c =>
            {
                File.Delete(Path.Combine(c, bricks, "far.rgba16f"));
                File.CreateSymbolicLink(Path.Combine(c, bricks, "far.rgba16f"), Path.Combine(from, bricks, "far.rgba16f"));
            });
            if (links && bricks != "") Try("bricks behind a link to the right folder", [bricks], c =>
            {
                Directory.Delete(Path.Combine(c, bricks), true);
                Directory.CreateSymbolicLink(Path.Combine(c, bricks), Path.Combine(from, bricks));
            });
            Whole();
            var whole = !Refused(() => _ = entry.Load(copy).Near.Length);
            Directory.Delete(copy, true); // the new folder only
            check($"{id}: forged files that agree with each other{(links ? ", and links," : "")} are refused; whole again, it opens", taken.Count == 0 && whole, $"{tried} forgeries{(taken.Count == 0 ? "" : ", taken: " + string.Join("; ", taken))}");
        }
    }

    // Tried once, on files of its own. An account without that right cannot run the two forgeries that need links.
    private static bool MayLink()
    {
        var folder = Directory.CreateTempSubdirectory("planetary-link-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "file"), "");
            File.CreateSymbolicLink(Path.Combine(folder, "link"), Path.Combine(folder, "file"));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { Directory.Delete(folder, true); } // the new folder only
    }

    /// <summary>The block to put in SitePins.cs, from a folder of places that was just made and looked at.</summary>
    public static void Print(string places)
    {
        foreach (var (folder, files) in SitePins.All)
        {
            Console.WriteLine(folder);
            var at = Path.Combine(places, folder);
            var names = files.Select(f => f.Name).ToList();
            if (names.Remove(SitePins.SiteFile))
            {
                var listed = JsonNode.Parse(File.ReadAllText(Path.Combine(at, SitePins.SiteFile)))!["files"]!.AsObject().Select(f => f.Key).Order(StringComparer.Ordinal).ToArray();
                names = [.. names.Where(n => n.EndsWith(".json", StringComparison.Ordinal) || files.Any(f => f.Name == Path.ChangeExtension(n, ".json"))), SitePins.SiteFile, .. listed];
                if (folder.EndsWith("/" + MeasuredGround.DetailFolder, StringComparison.Ordinal)) names.RemoveAll(n => !File.Exists(Path.Combine(at, n))); // the rest is the place's own, one folder up
            }

            foreach (var name in names)
            {
                var bytes = File.ReadAllBytes(Path.Combine(at, name));
                Console.WriteLine($"  {name} {bytes.Length} {Convert.ToHexStringLower(SHA256.HashData(bytes))}");
            }
        }
    }

    private static void Json(string file, Action<JsonNode> change)
    {
        var json = JsonNode.Parse(File.ReadAllText(file))!;
        change(json);
        File.WriteAllText(file, json.ToJsonString());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Refused(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or IOException) { return true; }
        return false;
    }
}

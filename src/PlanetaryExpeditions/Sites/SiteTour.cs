using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>
/// A check that needs no hand: from every place to every other, Jezero included, each way once. A place must look the same
/// wherever one comes from, byte for byte, and Jezero must be the picture it was before the first departure.
/// </summary>
internal static class SiteTour
{
    public static void Run(SiteGuide guide, VulkanRenderer renderer, string folder, Func<string, bool> jezero)
    {
        const string home = "jezero";
        var places = SiteCatalog.All.Where((_, i) => guide.Rows()[i + 1].Enabled).ToDictionary(e => e.Id);
        var first = new Dictionary<string, string>();
        var (bad, visits) = (new List<string>(), 0);
        using var log = new StreamWriter(Path.Combine(folder, "tour.jsonl")) { AutoFlush = true };
        if (!jezero(Path.Combine(folder, $"{home}.png"))) throw new InvalidOperationException("Jezero could not be drawn");
        first[home] = Hash($"{home}.png");
        guide.OpenMenu();
        if (!jezero(Path.Combine(folder, "menu-jezero.png")) || Hash("menu-jezero.png") == first[home]) bad.Add("the list does not show over Jezero");
        guide.CloseMenu();

        var at = home;
        foreach (var to in Circuit([home, .. places.Keys]))
        {
            var clock = Stopwatch.StartNew();
            SiteScene? scene = null;
            if (to == home) guide.Leave();
            else scene = guide.Go(places[to]);
            var ready = clock.Elapsed.TotalMilliseconds;
            var file = Path.Combine(folder, $"visit-{++visits:00}-{to}.png");
            if (!(scene is null ? jezero(file) : guide.Draw(scene, file))) throw new InvalidOperationException($"{to} could not be drawn");
            var hash = Hash(Path.GetFileName(file));
            var known = first.TryAdd(to, hash);
            var same = known || first[to] == hash;
            if (!same) bad.Add($"{to} looks different when one comes from {at}");
            if (known) File.Move(file, Path.Combine(folder, $"{to}.png"), overwrite: true);
            else if (same) File.Delete(file);
            if (known && scene is not null) Inspect(scene, places[to].Access);
            GC.Collect();
            log.WriteLine(JsonSerializer.Serialize(new { visit = visits, from = at, to, same, readyMs = Math.Round(ready), placeMb = Math.Round(renderer.PlaceBytes / 1e6, 1), managedMb = Math.Round(GC.GetTotalMemory(true) / 1e6, 1), processMb = Math.Round(Environment.WorkingSet / 1e6), sha256 = hash }));
            at = to;
        }

        Console.WriteLine($"SITES TOUR {places.Count + 1} places, {visits} ways: {(bad.Count == 0 ? "every place always the same, Jezero as it was left" : string.Join("; ", bad))}.");
        if (bad.Count > 0) throw new InvalidOperationException("the tour of the places failed");

        string Hash(string name) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, name))));

        // Once a place: its words, the list over it, a look around, and what the keys may do there.
        void Inspect(SiteScene scene, SiteAccess access)
        {
            var (eye, direction) = (scene.View.Eye, scene.View.Direction);
            guide.ShowWords(scene);
            guide.Draw(scene, Path.Combine(folder, $"{scene.Id}-texte.png"));
            guide.OpenMenu();
            guide.Draw(scene, Path.Combine(folder, $"{scene.Id}-menu.png"));
            guide.CloseMenu();
            renderer.SetPlaceWords([]);
            for (var i = 1; i < 4; i++)
            {
                scene.View.Turn(MathF.PI / 2, 0);
                guide.Draw(scene, Path.Combine(folder, $"{scene.Id}-tour-{i}.png"));
            }

            var (moved, lowest) = (0f, float.MaxValue);
            foreach (var (forward, right, up) in new[] { (1, 0, 0), (0, 1, 0), (-1, 0, -1), (0, -1, 1) })
            {
                var from = scene.View.Eye;
                for (var i = 0; i < 24 * 20; i++)
                {
                    scene.View.Move(forward, right, up, 1 / 24f, fast: true);
                    lowest = Math.Min(lowest, scene.View.AboveRelief);
                }

                moved += Vector3.Distance(from, scene.View.Eye);
            }

            guide.Draw(scene, Path.Combine(folder, $"{scene.Id}-apres-vol.png"));
            scene.View.Reset();
            if ((scene.View.Eye, scene.View.Direction) != (eye, direction)) bad.Add($"{scene.Id} does not start again where it began");
            if (access == SiteAccess.LookOnly ? moved != 0 : moved < 5) bad.Add($"{scene.Id} moves {moved:F1} m where it is {access}");
            Console.WriteLine(FormattableString.Invariant($"SITES TOUR {scene.Id} {access}: {moved:F0} m flown, never nearer than {lowest:F2} m to the relief"));
        }
    }

    /// <summary>
    /// The card refuses one thing at a time: the first a place asks for, then the second, until the place opens whole. Each time
    /// Jezero must be the very picture it was. What is left on the card is counted by nobody here: run it with the Vulkan
    /// validation layer, which names every object still alive when the window closes.
    /// </summary>
    public static void Refusals(SiteGuide guide, VulkanRenderer renderer, string folder, Func<string, bool> jezero, IReadOnlyList<string> wanted)
    {
        var picture = Path.Combine(folder, "refusal.png");
        var home = Picture();
        var bad = new List<string>();
        var total = 0;
        foreach (var entry in SiteCatalog.All.Where((e, i) => guide.Rows()[i + 1].Enabled && (wanted.Count == 0 || wanted.Contains(e.Id))))
        {
            var scene = entry.Load(guide.FolderOf(entry));
            SiteGuide.Whole(scene, french: false);
            var steps = new List<string>();
            while (true)
            {
                var (left, at) = (steps.Count, "");
                renderer.CardStep = step =>
                {
                    at = step;
                    if (left-- == 0) throw new InvalidOperationException($"refused for the check: {step}");
                };
                try { guide.Enter(scene); }
                catch (InvalidOperationException e) when (e.Message.StartsWith("refused for the check", StringComparison.Ordinal)) { steps.Add(at); }
                finally { renderer.CardStep = null; }

                if (guide.Away) break;
                if (renderer.AtPlace || renderer.PlaceBytes != 0) bad.Add($"{entry.Id}, {at}: the place is still held");
                if (Picture() != home) bad.Add($"{entry.Id}, {at}: Jezero looks different");
            }

            if (!guide.Draw(scene, picture)) throw new InvalidOperationException($"{entry.Id} could not be drawn");
            guide.Leave(silent: true);
            if (Picture() != home) bad.Add($"{entry.Id}: Jezero looks different after the visit");
            total += steps.Count;
            GC.Collect();
            Console.WriteLine($"SITES REFUSALS {entry.Id}: {steps.Count} steps refused one by one, then opened whole; process {Environment.WorkingSet / 1_000_000} MB");
            Console.WriteLine($"  {string.Join("; ", steps)}");
        }

        File.Delete(picture);
        Console.WriteLine($"SITES REFUSALS {total} refusals: {(bad.Count == 0 && total > 0 ? "Jezero as it was after each" : string.Join("; ", bad))}.");
        if (bad.Count > 0 || total == 0) throw new InvalidOperationException("a place that failed to open left something behind");

        string Picture() => jezero(picture) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(picture))) : throw new InvalidOperationException("Jezero could not be drawn");
    }

    /// <summary>Every ordered pair once, in one closed walk from the first place.</summary>
    internal static List<string> Circuit(IReadOnlyList<string> places)
    {
        var left = places.ToDictionary(p => p, p => new Stack<string>(places.Where(o => o != p)));
        var (path, walk) = (new Stack<string>([places[0]]), new List<string>());
        while (path.TryPeek(out var here))
        {
            if (left[here].TryPop(out var next)) path.Push(next);
            else walk.Add(path.Pop());
        }

        walk.Reverse();
        return walk[1..];
    }
}

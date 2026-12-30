using System.Diagnostics;
using System.Security.Cryptography;
using PlanetaryExpeditions;

/// <summary>
/// A visit given up in the middle: of a file, of the work on what was read, or just as the place was ready. The reader must end, let go
/// of its files, hand nothing over, never run beside another one, and have ended before the scene's owner lets go of anything.
/// </summary>
internal static class ReaderCheck
{
    private static readonly SiteEntry One = Entry("one"), Two = Entry("two");

    private static SiteEntry Entry(string id) => new(id, id, (id, id), SiteAccess.CameraOnly, ("", ""), (_, _) => throw new InvalidOperationException("read by the check itself"));

    /// <summary>Without any measured file.</summary>
    public static void Rules(Action<string, bool, string> check)
    {
        InAFile(check);
        NeverBesideAnother(check);
        ReadyTooLate(check);
        Joined(check);
    }

    private static void InAFile(Action<string, bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("planetary-stopped-").FullName;
        try
        {
            var bytes = new byte[24 << 20];
            new Random(5).NextBytes(bytes);
            var file = Path.Combine(folder, "made-up.f32");
            File.WriteAllBytes(file, bytes);
            PinnedFile[] known = [new("made-up.f32", new PinnedForm(bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))))];
            using var stop = new CancellationTokenSource();
            var read = 0;
            PinnedFolder.BlockRead = (_, at) => { read = at; if (at > bytes.Length / 2) stop.Cancel(); };
            var stopped = Stops(() => new PinnedFolder(folder, known, stop.Token).Dispose());
            PinnedFolder.BlockRead = null;
            check("a reader told to stop in the middle of a file reads no other block of it", stopped && read > bytes.Length / 2 && read <= (bytes.Length / 2) + (4 << 20), $"{read >> 20} of {bytes.Length >> 20} MB");
            check("and lets go of the file", Free(file), "");
        }
        finally { Directory.Delete(folder, true); } // the new folder only
    }

    // The worst reader: it does not listen, and brings a whole place after all.
    private static void NeverBesideAnother(Action<string, bool, string> check)
    {
        var (running, most, brought) = (0, 0, 0);
        using var gate = new ManualResetEventSlim();
        var came = new List<string>();
        using var reader = new PlaceReader((entry, _) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            if (entry == One) gate.Wait();
            Interlocked.Increment(ref brought);
            Interlocked.Decrement(ref running);
            return null!;
        }, (entry, _) => came.Add(entry.Id));
        reader.Begin(One);
        reader.GiveUp();
        reader.Begin(Two);
        for (var i = 0; i < 50; i++)
        {
            reader.Frame();
            Thread.Sleep(2);
        }

        var waited = came.Count == 0 && Volatile.Read(ref brought) == 0;
        gate.Set();
        reader.Finish();
        check("the next place waits until the reader that was given up has ended", waited && most == 1, $"{most} at a time");
        check("a place that comes although it was given up is not handed over", came is ["two"] && brought == 2 && !reader.Running, $"{brought} were read, handed over: {string.Join(", ", came)}");
    }

    private static void ReadyTooLate(Action<string, bool, string> check)
    {
        var came = 0;
        using var ready = new ManualResetEventSlim();
        using var reader = new PlaceReader((_, _) => { ready.Set(); return null!; }, (_, _) => came++);
        reader.Begin(One);
        ready.Wait();
        Thread.Sleep(20);
        reader.GiveUp();
        for (var i = 0; i < 100 && reader.Running; i++)
        {
            reader.Frame();
            Thread.Sleep(2);
        }

        check("nor is one that was ready just before it was given up", came == 0 && !reader.Running && !reader.Busy, $"{came} handed over");
    }

    private static void Joined(Action<string, bool, string> check)
    {
        using var gate = new ManualResetEventSlim();
        using var began = new ManualResetEventSlim();
        var (order, came) = (new List<string>(), 0);
        void Say(string what)
        {
            lock (order) order.Add(what);
        }

        var reader = new PlaceReader((_, _) => { began.Set(); gate.Wait(); Thread.Sleep(50); Say("the reader ends"); return null!; }, (_, _) => came++);
        reader.Begin(One);
        began.Wait();
        var clock = Stopwatch.StartNew();
        var owner = new Thread(() => { reader.Dispose(); Say("the owner lets go"); });
        owner.Start();
        var early = owner.Join(TimeSpan.FromSeconds(11)); // more than the ten seconds it once waited at most
        gate.Set();
        owner.Join();
        reader.Frame();
        check("the owner lets go of nothing before the reader has ended, however long that takes", !early && order is ["the reader ends", "the owner lets go"] && came == 0, $"held for {clock.Elapsed.TotalSeconds:F1} s: {string.Join(", then ", order)}");
        var refused = false;
        try { reader.Begin(Two); }
        catch (ObjectDisposedException) { refused = true; }
        check("and nothing is read after that", refused && !reader.Running, "");
    }

    /// <summary>With the measured places: each given up in its files and in the work after them, as the list does it.</summary>
    public static void Places(string places, Action<string, bool, string> check)
    {
        foreach (var entry in SiteCatalog.All)
        {
            var folder = Path.GetFullPath(Path.Combine(places, entry.Folder));
            var (blocks, seen) = (0, new HashSet<string>());
            var clock = Stopwatch.StartNew();
            double lastFile = 0;
            PinnedFolder.BlockRead = (_, _) => { blocks++; lastFile = clock.Elapsed.TotalMilliseconds; };
            _ = entry.Load(folder).Near.Length;
            var whole = clock.Elapsed.TotalMilliseconds;
            PinnedFolder.BlockRead = null;

            var (wrong, tries, longest) = (new List<string>(), 0, 0.0);
            foreach (var at in new[] { 1, blocks / 3, 2 * blocks / 3, blocks }.Where(n => n > 0).Distinct())
            {
                using var stop = new CancellationTokenSource();
                var count = 0;
                PinnedFolder.BlockRead = (_, _) => { if (++count == at) stop.Cancel(); };
                tries++;
                if (!Stops(() => entry.Load(folder, stop.Token)) && at != blocks) wrong.Add($"block {at} of {blocks}: went on to the end");
                if (count != at) wrong.Add($"block {at}: {count - at} more were read");
                PinnedFolder.BlockRead = null;
            }

            foreach (var part in new[] { .2, .5, .8, .97 })
            {
                var came = 0;
                using var began = new ManualResetEventSlim();
                var reader = new PlaceReader((e, stop) =>
                {
                    began.Set();
                    var scene = e.Load(folder, stop);
                    stop.ThrowIfCancellationRequested();
                    return scene;
                }, (_, _) => came++);
                reader.Begin(entry);
                began.Wait();
                Thread.Sleep((int)(whole * part));
                clock.Restart();
                reader.Dispose();
                longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds);
                tries++;
                if (came > 0 || reader.Running) wrong.Add($"at {part:P0}: handed over, or still running");
            }

            var held = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !Free(f)).Select(Path.GetFileName).ToArray();
            if (held.Length > 0) wrong.Add("still open: " + string.Join(", ", held));
            check($"{entry.Id}: given up anywhere, its reader ends, holds no file and brings nothing", wrong.Count == 0, wrong.Count == 0 ? $"{tries} times, {blocks} blocks; ended {longest:F0} ms after at most, a whole reading takes {whole:F0} ms" : string.Join("; ", wrong));
        }
    }

    private static bool Stops(Action read)
    {
        try { read(); }
        catch (OperationCanceledException) { return true; }
        return false;
    }

    // Nobody else holds it: Windows refuses to share, elsewhere the system lists what this program holds.
    private static bool Free(string file)
    {
        if (OperatingSystem.IsLinux()) return !Directory.EnumerateFiles("/proc/self/fd").Any(f => { try { return File.ResolveLinkTarget(f, false)?.FullName == file; } catch (IOException) { return false; } });
        try { using var alone = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None); }
        catch (IOException) { return false; }
        return true;
    }
}

using System.Diagnostics;

namespace PlanetaryExpeditions;

/// <summary>
/// Reads one place at a time beside the frames. Everything but the reading itself happens on the thread that draws.
/// A visit that is given up is told to stop, and its reader stays here until it has really ended: only then may the next begin,
/// and only then does <see cref="Dispose"/> come back. What such a reader brings, whole or not, is never handed over.
/// A reader holds files and memory, nothing of the window or of the card.
/// </summary>
/// <param name="read">Reads a place, on another thread. It throws when it is told to stop, or when anything is not as known.</param>
/// <param name="arrive">Is handed the place that was asked for, or why there is none.</param>
internal sealed class PlaceReader(Func<SiteEntry, CancellationToken, SiteScene> read, Action<SiteEntry, Task<SiteScene>> arrive) : IDisposable
{
    private sealed record Reading(SiteEntry Entry, Task<SiteScene> Read, CancellationTokenSource Stop)
    {
        public bool GivenUp { get; set; }
    }

    private Reading? _reading;
    private SiteEntry? _next;
    private bool _closed;

    /// <summary>A place was asked for and has not come yet.</summary>
    public bool Busy => _reading is { GivenUp: false } || _next is not null;

    /// <summary>A reader has not ended yet, wanted or not.</summary>
    public bool Running => _reading is not null;

    /// <summary>Begins, or says what comes after the one that is still stopping.</summary>
    public void Begin(SiteEntry entry)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (_reading is not null)
        {
            GiveUp();
            _next = entry;
            return;
        }

        var stop = new CancellationTokenSource();
        _reading = new(entry, Task.Run(() => read(entry, stop.Token)), stop);
    }

    /// <summary>Once a frame: hands over what has come.</summary>
    public void Frame()
    {
        if (_reading is not { Read.IsCompleted: true } done) return;
        _reading = null;
        done.Stop.Dispose();
        if (!done.GivenUp)
        {
            arrive(done.Entry, done.Read);
            return;
        }

        _ = done.Read.Exception; // seen: it was told to stop
        if (_next is not { } entry) return;
        _next = null;
        Begin(entry);
    }

    public void GiveUp()
    {
        _next = null;
        if (_reading is not { GivenUp: false } reading) return;
        reading.GivenUp = true;
        reading.Stop.Cancel();
        Console.WriteLine($"SITES {reading.Entry.Id}: given up while it was being read.");
    }

    /// <summary>Waits for what was asked for. For the tour, which has no frames to keep going.</summary>
    public void Finish()
    {
        while (_reading is { } reading)
        {
            Ended(reading);
            Frame();
        }
    }

    /// <summary>
    /// Tells the reader to stop and waits until it has, however long: whoever calls may then let go of everything. It ends by itself,
    /// a few megabytes further on, or at the end of the step it is at.
    /// </summary>
    public void Dispose()
    {
        GiveUp();
        _closed = true;
        if (_reading is not { } last) return;
        var clock = Stopwatch.StartNew();
        Ended(last);
        _ = last.Read.Exception;
        _reading = null;
        last.Stop.Dispose();
        Console.WriteLine($"SITES {last.Entry.Id}: its reader ended {clock.ElapsedMilliseconds} ms after it was told to.");
    }

    // The task itself, not a time limit: a false answer after some seconds would leave a reader running behind what is let go.
    private static void Ended(Reading reading) => ((IAsyncResult)reading.Read).AsyncWaitHandle.WaitOne();
}

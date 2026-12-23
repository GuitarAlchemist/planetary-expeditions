namespace PlanetaryExpeditions;

/// <summary>Owns background results until the frame thread takes them or leaves the frame loop.</summary>
internal sealed class PendingLoad<T> where T : class
{
    private Task<T>? pending;

    public bool IsPending => pending is not null;

    public void Start(Func<T> load)
    {
        if (pending is not null)
            throw new InvalidOperationException("A load is already pending.");

        pending = Task.Run(load);
    }

    public T? TakeIfCompleted() => pending is { IsCompleted: true } ? Take() : null;

    /// <summary>Joins any worker before its resources' owner can be disposed, even on frame failure.</summary>
    public void RunWithDrain(Action run, Action<T> release, Action<Exception> reportSecondaryError)
    {
        Exception? frameFailure = null;
        try
        {
            run();
        }
        catch (Exception error)
        {
            frameFailure = error;
            throw;
        }
        finally
        {
            try
            {
                if (pending is not null)
                    release(Take());
            }
            catch (Exception error) when (frameFailure is not null)
            {
                // A diagnostic (for example, a disconnected stderr pipe) must not mask the frame fault either.
                try { reportSecondaryError(error); }
                catch (Exception) { }
            }
        }
    }

    private T Take()
    {
        var task = pending!;
        pending = null;
        return task.GetAwaiter().GetResult();
    }
}

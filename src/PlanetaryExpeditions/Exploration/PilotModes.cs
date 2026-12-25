namespace PlanetaryExpeditions;

/// <summary>The one thing an Escape press does.</summary>
internal enum EscapeAction { CloseWheel, StopCinema, LeaveMoon, CloseScope, LandDrone, LeaveRover, AskQuit }

/// <summary>What is going on when a key is pressed. One place decides which mode the key belongs to.</summary>
internal readonly record struct PilotModes(bool Wheel, bool Cinema, bool Moon, bool Scope, bool Flight, bool Rover, bool Hopping)
{
    /// <summary>Escape ends the innermost mode. Only plain walking is left to ask about quitting, and it only asks.</summary>
    public EscapeAction Escape =>
        Wheel ? EscapeAction.CloseWheel
        : Cinema ? EscapeAction.StopCinema
        : Moon ? EscapeAction.LeaveMoon
        : Scope ? EscapeAction.CloseScope
        : Flight ? EscapeAction.LandDrone
        : Rover ? EscapeAction.LeaveRover
        : EscapeAction.AskQuit;

    /// <summary>Driving starts from plain walking only.</summary>
    public bool CanDrive => this == default;
}

/// <summary>
/// Escape asks, Enter confirms. A second Escape takes the question back, so pressing Escape again and again never quits.
/// </summary>
internal sealed class QuitPrompt
{
    public const double Seconds = 5;
    private double? _until;

    public bool Open => _until is not null;

    public void Escape(double now) => _until = Open && now <= _until ? null : now + Seconds;

    public bool Confirm(double now)
    {
        var quit = now <= _until; // false without a question
        _until = null;
        return quit;
    }

    public void Cancel() => _until = null;

    /// <summary>True once, when the question has just run out.</summary>
    public bool Expire(double now)
    {
        if (!(now > _until)) return false;
        _until = null;
        return true;
    }
}

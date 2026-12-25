using Brutal.GlfwApi;

namespace PlanetaryExpeditions;

/// <summary>Held keys and the chase camera's mouse drag, only while the rover is driven. Keys go by their place, as for walking.</summary>
internal sealed class RoverControls
{
    private readonly HashSet<GlfwKey> _held = [];
    private (double X, double Y)? _drag;

    public RoverControls(GlfwWindow window, RoverDrive drive)
    {
        window.OnKey += (_, key, _, action, _) =>
        {
            if (action == GlfwKeyAction.Release) _held.Remove(key);
            else if (action == GlfwKeyAction.Press && drive.Active) _held.Add(key);
        };
        window.OnMouseButton += (w, button, action, _) =>
        {
            if (button == GlfwMouseButton.Right)
                _drag = action == GlfwButtonAction.Press && drive.Active ? (w.CursorPos.X, w.CursorPos.Y) : null;
        };
        window.OnCursorPos += (_, position) =>
        {
            if (_drag is not { } from) return;
            drive.Orbit((float)(position.X - from.X) * .006f, (float)(position.Y - from.Y) * .005f);
            _drag = (position.X, position.Y);
        };
    }

    public bool IsInteracting => _held.Count>0 || _drag is not null;
    public void Clear() { _held.Clear(); _drag = null; }

    public RoverDrive.Stick Read() => new(
        Axis(Held(GlfwKey.W, GlfwKey.Up), Held(GlfwKey.S, GlfwKey.Down)),
        Axis(Held(GlfwKey.D, GlfwKey.Right), Held(GlfwKey.A, GlfwKey.Left)));

    private bool Held(GlfwKey key, GlfwKey alternative) => _held.Contains(key) || _held.Contains(alternative);

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
}

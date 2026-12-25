using Brutal.GlfwApi;

namespace PlanetaryExpeditions;

/// <summary>
/// Keyboard and mouse for the walking camera. Keys go by their place on the keyboard, so WASD is ZQSD on AZERTY.
/// Looking needs the right button held, and the pointer is never captured. Space hops where canHop allows it.
/// </summary>
internal sealed class WalkControls
{
    private const float RadiansPerPixel = 0.003f;

    private readonly Func<WalkCamera> _camera;
    private readonly HashSet<GlfwKey> _held = [];
    private (double X, double Y)? _dragFrom;

    /// <param name="camera">The camera to move now: Jezero's, or the one on the moon being visited.</param>
    public WalkControls(GlfwWindow window, Func<WalkCamera> camera, Func<bool> enabled, Func<bool> canHop)
    {
        _camera = camera;

        // GLFW reports held keys and buttons as released when the window loses the focus, so none can stick.
        window.OnKey += (_, key, _, action, _) =>
        {
            if (action == GlfwKeyAction.Release)
            {
                _held.Remove(key);
            }
            else if (action == GlfwKeyAction.Press && enabled())
            {
                _held.Add(key);
                if (key == GlfwKey.R)
                {
                    _camera().Reset();
                }
                else if (key == GlfwKey.Space && canHop())
                {
                    _camera().Hop();
                }
            }
        };
        window.OnMouseButton += (w, button, action, _) =>
        {
            if (button == GlfwMouseButton.Right)
            {
                _dragFrom = action == GlfwButtonAction.Press && enabled() ? (w.CursorPos.X, w.CursorPos.Y) : null;
            }
        };
        window.OnCursorPos += (_, position) =>
        {
            if (enabled() && _dragFrom is { } from)
            {
                _camera().Look((float)(position.X - from.X) * RadiansPerPixel, (float)(from.Y - position.Y) * RadiansPerPixel);
                _dragFrom = (position.X, position.Y);
            }
        };
    }

    public bool IsInteracting => _held.Count>0 || _dragFrom is not null;
    public void Clear() { _held.Clear(); _dragFrom = null; }

    /// <summary>Walks, or goes on with a hop, for the time since the last frame, as the held keys say.</summary>
    public void Update(float seconds)
    {
        var camera = _camera();
        camera.Fall(seconds);
        camera.Walk(
            Axis(Held(GlfwKey.W, GlfwKey.Up), Held(GlfwKey.S, GlfwKey.Down)),
            Axis(Held(GlfwKey.D, GlfwKey.Right), Held(GlfwKey.A, GlfwKey.Left)),
            seconds,
            Held(GlfwKey.LeftShift, GlfwKey.RightShift));
        camera.Settle(seconds);
    }

    private bool Held(GlfwKey key, GlfwKey alternative) => _held.Contains(key) || _held.Contains(alternative);

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
}

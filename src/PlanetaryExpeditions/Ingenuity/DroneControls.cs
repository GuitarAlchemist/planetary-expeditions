using Brutal.GlfwApi;
using System.Numerics;

namespace PlanetaryExpeditions;

internal sealed class DroneControls
{
    private readonly HashSet<GlfwKey> _held = [];
    private (double X,double Y)? _drag;
    public DroneFlight Flight { get; }
    public DroneControls(GlfwWindow window, DroneFlight flight, Func<bool> canLaunch)
    {
        Flight=flight;
        window.OnKey += (_, key, _, action, _) =>
        {
            if (action==GlfwKeyAction.Release) _held.Remove(key);
            else if (action==GlfwKeyAction.Press && (Flight.Active || canLaunch()))
            {
                _held.Add(key);
                if (key==GlfwKey.F && !Flight.Active && canLaunch()) Flight.Launch();
                if (key==GlfwKey.V)
                {
                    Flight.ToggleView();
                    _drag=null;
                }
                if (key==GlfwKey.Home && Flight.Active && Flight.Onboard)
                {
                    Flight.ResetOnboardLook();
                    _drag=null;
                }
            }
        };
        window.OnMouseButton += (w,button,action,_) =>
        {
            if (button == GlfwMouseButton.Right)
                _drag = action==GlfwButtonAction.Press && Flight.Active ? (w.CursorPos.X,w.CursorPos.Y) : null;
        };
        window.OnCursorPos += (_,p) =>
        {
            if (_drag is not { } before) return;
            Flight.Orbit((float)(p.X-before.X)*.006f,(float)(before.Y-p.Y)*.005f);
            _drag=(p.X,p.Y);
        };
    }

    public bool IsInteracting => _held.Count>0 || _drag is not null;
    public void Clear() { _held.Clear(); _drag = null; }

    // GLFW's named keys correspond to US-layout physical positions (WASD is ZQSD on AZERTY).
    public DroneFlight.Stick Read() => new(Axis(GlfwKey.W,GlfwKey.S),Axis(GlfwKey.D,GlfwKey.A),Axis(GlfwKey.Space,GlfwKey.C),
        (Held(GlfwKey.E)||Held(GlfwKey.Right)?1:0)-(Held(GlfwKey.Q)||Held(GlfwKey.Left)?1:0),
        Held(GlfwKey.LeftShift)||Held(GlfwKey.RightShift));

    private bool Held(GlfwKey key) => _held.Contains(key);
    private int Axis(GlfwKey plus,GlfwKey minus) => (Held(plus)?1:0)-(Held(minus)?1:0);
}

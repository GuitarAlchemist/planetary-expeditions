using Brutal.GlfwApi;

namespace PlanetaryExpeditions;

/// <summary>Optical aim and zoom only; this controller never translates the player.</summary>
internal sealed class TelescopeControls
{
    private (double X,double Y)? _from;
    public TelescopeControls(GlfwWindow window,TelescopePilot scope)
    {
        window.OnMouseButton += (w,button,action,_) =>
        {
            if(button==GlfwMouseButton.Right)
                _from=action==GlfwButtonAction.Press && scope.Active?(w.CursorPos.X,w.CursorPos.Y):null;
        };
        window.OnCursorPos += (_,p) =>
        {
            if (_from is not { } before) return;
            if (!scope.Active) { _from=null;return; }
            scope.Aim((float)(p.X-before.X),(float)(before.Y-p.Y));
            _from=(p.X,p.Y);
        };
        window.OnScroll += (_,offset) => scope.AdjustPower((float)offset.Y);
        window.OnKey += (_,key,_,action,_) =>
        {
            if (action==GlfwKeyAction.Release || !scope.Active) return;
            // Standard GLFW key IDs for '=' / '-' and the keypad add / subtract.
            if (key is GlfwKey.Equal or GlfwKey.KpAdd) scope.AdjustPower(1);
            if (key is GlfwKey.Minus or GlfwKey.KpSubtract) scope.AdjustPower(-1);
        };
    }
}

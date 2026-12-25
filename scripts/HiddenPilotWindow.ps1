# Finds a hidden Planetary window by the exact process ID; never posts to other windows.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class HiddenWindow
{
    delegate bool Each(IntPtr w, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder text, int most);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);

    // The app's window has the expedition's name; GLFW's helper window does not.
    public static IntPtr Of(int process)
    {
        var found = IntPtr.Zero;
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var owner);
            var text = new StringBuilder(200);
            if (owner == process && GetWindowText(w, text, 200) > 0 && text.ToString().StartsWith("Planetary Expeditions")) found = w;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }
}
'@

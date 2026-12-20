# Posts keys and mouse moves to one window, for the walking tests. Nothing goes to any other window.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WalkWindow
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, IntPtr process);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr w, string title);

    public static void SetTitle(IntPtr w, string title) => SetWindowText(w, title);

    public static IntPtr Focused() => GetForegroundWindow();

    // Gives the focus back to the window that had it. GLFW drops a posted Shift in a focused window, because it checks
    // the real key there.
    public static bool GiveFocusBack(IntPtr w)
    {
        uint from = GetCurrentThreadId(), to = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        AttachThreadInput(from, to, true);
        SetForegroundWindow(w);
        AttachThreadInput(from, to, false);
        return GetForegroundWindow() == w;
    }

    public static void SetClientSize(IntPtr w, int width, int height)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        GetWindowRect(w, out var outer); GetClientRect(w, out var inner);
        SetWindowPos(w, IntPtr.Zero, 40, 40, width + outer.R - outer.L - inner.R, height + outer.B - outer.T - inner.B, 0x14); // no z-order, no focus
    }

    public static void Key(IntPtr w, int virtualKey, int scanCode, bool down) =>
        PostMessage(w, down ? 0x100u : 0x101u, new IntPtr(virtualKey), new IntPtr(down ? 1 | scanCode << 16 : 1 | scanCode << 16 | 3L << 30));

    // Drags from one point to another with the right button, then moves on without it.
    public static void RightDrag(IntPtr w, int x1, int y1, int x2, int y2, int x3, int y3)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4)); // or Windows scales the positions
        IntPtr At(int x, int y) => new IntPtr(y << 16 | x);
        PostMessage(w, 0x200, IntPtr.Zero, At(x1, y1));
        PostMessage(w, 0x204, new IntPtr(2), At(x1, y1));
        PostMessage(w, 0x200, new IntPtr(2), At(x2, y2));
        PostMessage(w, 0x205, IntPtr.Zero, At(x2, y2));
        PostMessage(w, 0x200, IntPtr.Zero, At(x3, y3));
    }
}
'@

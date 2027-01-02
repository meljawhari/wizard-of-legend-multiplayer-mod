# The window of the owner's own game: "<width>x<height> 0", or "<width>x<height> 1" if it fills its screen without a frame, or "".
# Only looks. Dot-source it. In real pixels, whatever the size of the letters in Windows is set to.
if (-not ('WolOwnerWindow' -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WolOwnerWindow {
    delegate bool Each(IntPtr window, IntPtr more);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Monitor { public int Size; public Rect All, Work; public int Flags; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr more);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref Monitor info);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static string Shape(int process) {
        try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
        string found = "";
        EnumWindows((w, m) => {
            uint pid; GetWindowThreadProcessId(w, out pid);
            if (pid != process) return true;
            var name = new System.Text.StringBuilder(32); GetClassName(w, name, 32);
            Rect r; if (name.ToString() != "UnityWndClass" || IsIconic(w) || !GetClientRect(w, out r)) return true;
            var screen = new Monitor(); screen.Size = Marshal.SizeOf(typeof(Monitor)); GetMonitorInfo(MonitorFromWindow(w, 2), ref screen);
            found = Say(r.Right, r.Bottom, (GetWindowLong(w, -16) & 0x00C00000) == 0x00C00000, screen.All.Right - screen.All.Left, screen.All.Bottom - screen.All.Top);
            return false;
        }, IntPtr.Zero);
        return found;
    }
    // A full screen of fewer points than the screen has (the engine stretches it) is not told from this: then the choice before stays.
    public static string Say(int width, int height, bool frame, int screenWidth, int screenHeight) {
        if (width <= 0 || height <= 0) return "";
        return width + "x" + height + (!frame && width == screenWidth && height == screenHeight ? " 1" : " 0");
    }
}
"@
}

# The test games run on a Windows desktop of their own, which nobody sees. A window there can never take the
# keyboard, the mouse or the front from whoever uses the computer. Windows removes the desktop with its last game.
# Dot-source this file. A program sees only the windows of its own desktop, so the harness asks for them here.
if (-not ('WolDesktop' -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class WolDesktop {
    public const string Name = "WolTests";
    const uint All = 0x000F01FF;
    delegate bool Each(IntPtr window, IntPtr more);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenDesktop(string name, uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, Each each, IntPtr more);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);
    // Opens it, or makes it. The caller keeps the handle until its game runs.
    public static IntPtr Open() {
        IntPtr d = CreateDesktop(Name, IntPtr.Zero, IntPtr.Zero, 0, All, IntPtr.Zero);
        if (d == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        return d;
    }
    public static void Close(IntPtr desktop) { CloseDesktop(desktop); }
    // The game's window there, or zero.
    public static IntPtr WindowOf(int process) {
        IntPtr found = IntPtr.Zero, d = OpenDesktop(Name, 0, false, All);
        if (d == IntPtr.Zero) return found;
        EnumDesktopWindows(d, (w, m) => {
            uint pid; GetWindowThreadProcessId(w, out pid);
            var name = new System.Text.StringBuilder(32); GetClassName(w, name, 32);
            if (pid == process && name.ToString() == "UnityWndClass") found = w;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        CloseDesktop(d);
        return found;
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    public static int[] Place(IntPtr window) { var r = new RECT(); Do(() => GetWindowRect(window, out r)); return new[] { r.Left, r.Top, r.Right, r.Bottom }; }
    public static bool Hangs(IntPtr window) { bool hangs = false; Do(() => hangs = IsHungAppWindow(window)); return hangs; }
    public static bool Print(IntPtr window, IntPtr hdc) { bool ok = false; Do(() => ok = PrintWindow(window, hdc, 2)); return ok; }   // 2 = PW_RENDERFULLCONTENT
    // Does something as a program of that desktop. A thread that has windows cannot change over, so a new one.
    public static void Do(Action what) {
        Exception wrong = null;
        var t = new Thread(() => {
            IntPtr d = OpenDesktop(Name, 0, false, All);
            try {
                if (d == IntPtr.Zero || !SetThreadDesktop(d)) throw new System.ComponentModel.Win32Exception();
                what();
            }
            catch (Exception e) { wrong = e; }
        });
        t.Start(); t.Join();
        if (wrong != null) throw wrong;
    }
}
"@
}

# Starts a program without giving its window keyboard focus, so automated tests do not
# interrupt whoever is using the PC. Prints the process id. Unity activates its own window
# while loading, so a background thread hands focus back for the first 30 seconds.
#
# Usage: .\scripts\start-in-background.ps1 -Exe C:\WoL-P2\WizardOfLegend.exe

param([Parameter(Mandatory = $true)][string]$Exe)

$ErrorActionPreference = "Stop"
if (-not ('BackgroundStart' -as [type])) {
    Add-Type @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class BackgroundStart {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STARTUPINFO {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION {
        public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    public static int Start(string exe, string dir) {
        var si = new STARTUPINFO();
        si.cb = Marshal.SizeOf(si);
        si.dwFlags = 1;       // STARTF_USESHOWWINDOW
        si.wShowWindow = 7;   // SW_SHOWMINNOACTIVE: minimized, focus stays where it is
        PROCESS_INFORMATION pi;
        if (!CreateProcess(exe, null, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
            throw new Win32Exception();
        CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
        uint pid = (uint)pi.dwProcessId;
        lock (Games) Games.Add(pid);
        var t = new Thread(() => KeepFocusAway(pid));
        t.IsBackground = true;
        t.Start();
        return pi.dwProcessId;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    static readonly System.Collections.Generic.List<uint> Games = new System.Collections.Generic.List<uint>();
    static void KeepFocusAway(uint game) {
        IntPtr previous = IntPtr.Zero;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 30000) {
            Thread.Sleep(2);
            IntPtr now = GetForegroundWindow();
            uint pid; GetWindowThreadProcessId(now, out pid);
            if (now == IntPtr.Zero) continue;
            bool isGame; lock (Games) isGame = Games.Contains(pid);
            if (!isGame) { previous = now; continue; }
            if (pid != game || previous == IntPtr.Zero) continue;
            // A loading game does not answer messages, so nothing here may wait for it.
            if (SetForegroundWindow(previous) && GetForegroundWindow() == previous) continue;
            ShowWindowAsync(now, 11);   // SW_FORCEMINIMIZE: works on a busy window
            Thread.Sleep(5);
            SetForegroundWindow(previous);
        }
    }
}
"@
}
[BackgroundStart]::Start($Exe, (Split-Path -Parent $Exe))

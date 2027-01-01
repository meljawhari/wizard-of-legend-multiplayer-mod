# Starts a program without giving its window keyboard focus, so automated tests do not
# interrupt whoever is using the PC. Prints the process id. Unity activates its own window
# while loading, so a background thread hands focus back for the first -KeepSeconds.
# The thread lives in this PowerShell process: keep the process open that long.
#
# Usage: .\scripts\start-in-background.ps1 -Exe C:\WoL-P2\WizardOfLegend.exe

param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Arguments = "",
    [int]$KeepSeconds = 30,
    [string]$Desktop = "",           # a desktop that exists; empty = the one of whoever uses the computer
    [long]$Mask = 0,                 # processors it may use from its first moment on, bit n = processor n; 0 = all
    [ValidateSet("BelowNormal", "Normal", "AboveNormal")][string]$Priority = "Normal"
)

$ErrorActionPreference = "Stop"
if (-not ('WolBackgroundStart' -as [type])) {
    Add-Type @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class WolBackgroundStart {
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
    static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessAffinityMask(IntPtr process, IntPtr mask);
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    public static int Start(string exe, string arguments, string dir, int keepMs, long mask, uint priority, string desktop) {
        var si = new STARTUPINFO();
        si.cb = Marshal.SizeOf(si);
        if (desktop.Length > 0) si.lpDesktop = desktop;
        si.dwFlags = 1;       // STARTF_USESHOWWINDOW
        si.wShowWindow = 7;   // SW_SHOWMINNOACTIVE: minimized, focus stays where it is
        PROCESS_INFORMATION pi;
        // Windows may write into it, so not a string.
        var cmd = arguments.Length == 0 ? null : new System.Text.StringBuilder("\"" + exe + "\" " + arguments);
        if (!CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 4 | priority, IntPtr.Zero, dir, ref si, out pi))   // 4: it does not run yet
            throw new Win32Exception();
        if (mask != 0 && !SetProcessAffinityMask(pi.hProcess, new IntPtr(mask))) {
            var e = new Win32Exception();
            TerminateProcess(pi.hProcess, 1);
            throw e;
        }
        ResumeThread(pi.hThread);
        CloseHandle(pi.hThread);
        uint pid = (uint)pi.dwProcessId;
        if (desktop.Length > 0) { CloseHandle(pi.hProcess); return pi.dwProcessId; }   // it cannot take the focus there
        lock (Games) Games.Add(pid);
        var t = new Thread(() => KeepFocusAway(pid, pi.hProcess, keepMs));
        t.IsBackground = true;
        t.Start();
        return pi.dwProcessId;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    static readonly System.Collections.Generic.List<uint> Games = new System.Collections.Generic.List<uint>();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, uint flags, System.Text.StringBuilder path, ref uint size);
    // Other test lanes run in other PowerShell processes. Their games (<LaneRoot>\L<k>\i<n>\) must
    // not be mistaken for the user's window, or focus would be handed to them.
    static bool IsLaneGame(uint pid) {
        IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return false;
        var path = new System.Text.StringBuilder(1024);
        uint size = 1024;
        bool ok = QueryFullProcessImageName(h, 0, path, ref size);
        CloseHandle(h);
        return ok && System.Text.RegularExpressions.Regex.IsMatch(path.ToString(),
            @"\\L\d+\\i[1-4]\\WizardOfLegend\.exe$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);
    static bool IsDesktop(IntPtr h) {
        var name = new System.Text.StringBuilder(32);
        GetClassName(h, name, 32);
        return name.ToString() == "Progman" || name.ToString() == "WorkerW";
    }
    // While somebody types, Windows refuses SetForegroundWindow to a program in the background. It allows it
    // to one that shares its input with the window in front. Only done with the desktop, which always answers.
    static void GiveBack(IntPtr user, IntPtr now) {
        if (SetForegroundWindow(user) && GetForegroundWindow() == user) return;
        uint pid, front = GetWindowThreadProcessId(now, out pid), own = GetCurrentThreadId();
        if (!AttachThreadInput(own, front, true)) return;
        SetForegroundWindow(user);
        AttachThreadInput(own, front, false);
    }
    static void KeepFocusAway(uint game, IntPtr process, int keepMs) {
        IntPtr previous = IntPtr.Zero;
        uint lastPid = 0; bool lastIsLane = false;
        long clicked = -10000;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Waits 2 ms per round, and ends when the game does.
        while (clock.ElapsedMilliseconds < keepMs && WaitForSingleObject(process, 2) != 0) {
            if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) clicked = clock.ElapsedMilliseconds;
            IntPtr now = GetForegroundWindow();
            uint pid; GetWindowThreadProcessId(now, out pid);
            if (now == IntPtr.Zero) continue;
            if (pid != lastPid) { lastPid = pid; lastIsLane = IsLaneGame(pid); }
            bool isGame; lock (Games) isGame = lastIsLane || Games.Contains(pid);
            if (!isGame) {
                // When a game takes the focus or is minimized, it falls to the desktop. That is nobody's choice:
                // what is typed then opens things there. It is one after a click, or if the window before is gone or minimized (Win+D).
                if (now != previous && IsDesktop(now) && clock.ElapsedMilliseconds - clicked > 1000) {
                    if (previous != IntPtr.Zero && IsWindowVisible(previous) && !IsIconic(previous)) GiveBack(previous, now);
                    continue;
                }
                previous = now;
                continue;
            }
            if (pid != game || previous == IntPtr.Zero) continue;
            // A loading game does not answer messages, so nothing here may wait for it.
            if (SetForegroundWindow(previous) && GetForegroundWindow() == previous) continue;
            ShowWindowAsync(now, 11);   // SW_FORCEMINIMIZE: works on a busy window
            Thread.Sleep(5);
            SetForegroundWindow(previous);
        }
        CloseHandle(process);
    }
}
"@
}
[WolBackgroundStart]::Start($Exe, $Arguments, (Split-Path -Parent $Exe), $KeepSeconds * 1000, $Mask,
    @{ BelowNormal = 0x4000; Normal = 0x20; AboveNormal = 0x8000 }[$Priority], $Desktop)

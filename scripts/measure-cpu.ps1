# What the running games and the computer do with the processor, read from outside: nothing is started, stopped or
# changed. See docs/BUILDING.md, "How many games fit".
#
#     .\scripts\measure-cpu.ps1 [-Seconds 20] [-Times 1] [-Lanes 0,1]
#
# Per game: threads of the processor it takes and how much of that in the kernel, thread switches a second, how many
# of the engine's threads are "awake" (woken more than 1000 times a second: its workers) and what its main thread takes.
# Then the computer: what the processes take and what goes to interrupts. "rest" belongs to processes that ended
# meanwhile, such as compilers.
param(
    [ValidateRange(1, 600)][int]$Seconds = 20,
    [ValidateRange(1, 1000)][int]$Times = 1,
    [int[]]$Lanes = @()      # only these; none = all games
)

$ErrorActionPreference = "Stop"

if (-not ('WolCpu' -as [type])) {
    Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class WolCpu {
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr buffer, int size, out int needed);
    public class Thread { public int Id; public double Seconds; public uint Switches; }
    public class Process { public int Id; public string Name; public double Kernel, User; public List<Thread> Threads = new List<Thread>(); }

    static IntPtr Ask(int what, int size, out int length) {
        while (true) {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            if (NtQuerySystemInformation(what, buffer, size, out length) == 0) return buffer;
            Marshal.FreeHGlobal(buffer);
            size *= 2;
            if (size > 1 << 28) throw new InvalidOperationException("Windows does not answer.");
        }
    }
    static double Sec(IntPtr at, int offset) { return Marshal.ReadInt64(at, offset) / 1e7; }

    // 64 bit: a process takes 0x100 bytes, then come its threads with 0x50 bytes each.
    public static Dictionary<int, Process> Processes() {
        int length;
        IntPtr buffer = Ask(5, 1 << 22, out length), at = buffer;
        var all = new Dictionary<int, Process>();
        while (true) {
            var p = new Process { Id = (int)Marshal.ReadInt64(at, 0x50), User = Sec(at, 0x28), Kernel = Sec(at, 0x30) };
            IntPtr name = Marshal.ReadIntPtr(at, 0x40);
            p.Name = name == IntPtr.Zero ? "" : Marshal.PtrToStringUni(name, Marshal.ReadInt16(at, 0x38) / 2);
            for (int i = 0, count = Marshal.ReadInt32(at, 4); i < count; i++) {
                int t = 0x100 + i * 0x50;
                p.Threads.Add(new Thread { Id = (int)Marshal.ReadInt64(at, t + 0x30), Seconds = Sec(at, t) + Sec(at, t + 8), Switches = (uint)Marshal.ReadInt32(at, t + 0x40) });
            }
            all[p.Id] = p;
            int next = Marshal.ReadInt32(at, 0);
            if (next == 0) break;
            at = new IntPtr(at.ToInt64() + next);
        }
        Marshal.FreeHGlobal(buffer);
        return all;
    }

    // Seconds of all processors together: busy, interrupts.
    public static double[] Computer() {
        int length;
        IntPtr buffer = Ask(8, 48 * Environment.ProcessorCount, out length);
        double busy = 0, interrupts = 0;
        for (int at = 0; at + 48 <= length; at += 48) {
            IntPtr row = new IntPtr(buffer.ToInt64() + at);
            busy += Sec(row, 8) + Sec(row, 16) - Sec(row, 0);   // the kernel's time contains the idle time
            interrupts += Sec(row, 24) + Sec(row, 32);
        }
        Marshal.FreeHGlobal(buffer);
        return new[] { busy, interrupts };
    }
}
"@
}

for ($n = 0; $n -lt $Times; $n++) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $before = [WolCpu]::Processes(); $computerBefore = [WolCpu]::Computer()
    Start-Sleep -Seconds $Seconds
    $after = [WolCpu]::Processes(); $computer = [WolCpu]::Computer()
    $sec = $clock.Elapsed.TotalSeconds

    $rows = @(foreach ($game in @(Get-Process -Name WizardOfLegend -ErrorAction SilentlyContinue)) {
        $old = $before[$game.Id]; $new = $after[$game.Id]
        if (-not $old -or -not $new) { continue }
        $name = "$($game.Path)"
        if ($name -match '\\L(\d+)\\(i\d+)\\') { $lane = [int]$Matches[1]; $name = "L$lane $($Matches[2])" } else { $lane = -1 }
        if ($Lanes.Count -gt 0 -and $Lanes -notcontains $lane) { continue }
        $known = @{}
        foreach ($t in $old.Threads) { $known[$t.Id] = $t }
        $switches = 0; $awake = 0; $most = 0.0
        foreach ($t in $new.Threads) {
            $o = $known[$t.Id]
            if (-not $o) { continue }
            $rate = ([double]$t.Switches - $o.Switches) / $sec
            $switches += $rate
            if ($rate -gt 1000) { $awake++ }
            $most = [Math]::Max($most, ($t.Seconds - $o.Seconds) / $sec)
        }
        try { $mask = "{0:x}" -f $game.ProcessorAffinity.ToInt64() } catch { $mask = "?" }
        [pscustomobject]@{
            Game = $name; Threads = $new.Threads.Count; Awake = $awake; Switches = [int]$switches
            Takes = [Math]::Round(($new.Kernel + $new.User - $old.Kernel - $old.User) / $sec, 2)
            Kernel = [Math]::Round(($new.Kernel - $old.Kernel) / $sec, 2)
            Main = [Math]::Round($most, 2); Processors = $mask
        }
    })

    $all = 0.0
    foreach ($p in $after.Values) {
        if ($p.Id -eq 0) { continue }
        $all += $p.Kernel + $p.User
        if ($before.ContainsKey($p.Id)) { $all -= $before[$p.Id].Kernel + $before[$p.Id].User }
    }
    $busy = ($computer[0] - $computerBefore[0]) / $sec
    $interrupts = ($computer[1] - $computerBefore[1]) / $sec
    $rows | Sort-Object Game | Format-Table -AutoSize | Out-String -Width 160 | Write-Host -NoNewline
    Write-Host ("{0:HH:mm:ss} {1} games take {2:0.0}, switch {3:0} times a second | computer: {4:0.0} of {5} busy, processes {6:0.0}, interrupts {7:0.0}, rest {8:0.0}" -f (Get-Date),
        $rows.Count, ($rows | Measure-Object Takes -Sum).Sum, ($rows | Measure-Object Switches -Sum).Sum,
        $busy, [Environment]::ProcessorCount, ($all / $sec), $interrupts, ($busy - $all / $sec - $interrupts))
}

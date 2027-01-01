# Mutes the test games (<lane root>\L<k>\i<n>\WizardOfLegend.exe) in the volume mixer of Windows, and nothing else. The game does
# not know: it plays every sound as before, so the comparison of sounds and the checks of what plays see the same.
# Windows keeps the setting for each copy of the game. Prints how many it muted.
#
# Usage: .\scripts\mute-games.ps1 [-ProcessId 1234]     (without: all that run)

param([int]$ProcessId = 0)

$ErrorActionPreference = "Stop"
if (-not ('WolMixer' -as [type])) {
    Add-Type @"
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
public static class WolMixer {
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out ICollection all); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int i, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr more, [MarshalAs(UnmanagedType.IUnknown)] out object made); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { int Unused1(); int Unused2(); [PreserveSig] int GetSessionEnumerator(out ISessions all); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int i, out ISession session); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession {
        int State(); int GetName(); int SetName(); int GetIcon(); int SetIcon(); int GetGroup(); int SetGroup(); int Register(); int Unregister();
        int GetId(); int GetInstanceId(); [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume {
        int SetVolume(); int GetVolume(); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid by);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    static bool IsTestGame(int pid) {
        try { return Regex.IsMatch(Process.GetProcessById(pid).MainModule.FileName, @"\\L\d+\\i[1-4]\\WizardOfLegend\.exe$", RegexOptions.IgnoreCase); }
        catch { return false; }   // gone, or not ours to look at
    }
    // On every sound device that is on: a game can be on another one than the usual. only 0 = every test game.
    public static int Mute(int only) {
        int muted = 0, devices, count; ICollection all; Guid manager = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), nobody = Guid.Empty;
        if (((IDevices)new Devices()).EnumAudioEndpoints(0, 1, out all) != 0 || all.GetCount(out devices) != 0) return 0;
        for (int d = 0; d < devices; d++) {
            IDevice device; object made; ISessions sessions;
            if (all.Item(d, out device) != 0 || device.Activate(ref manager, 23, IntPtr.Zero, out made) != 0) continue;
            if (((IManager)made).GetSessionEnumerator(out sessions) != 0 || sessions.GetCount(out count) != 0) continue;
            for (int i = 0; i < count; i++) {
                ISession session; uint pid;
                if (sessions.GetSession(i, out session) != 0 || session.GetProcessId(out pid) != 0) continue;
                if ((only != 0 && pid != only) || !IsTestGame((int)pid)) continue;
                bool now; var volume = (IVolume)session;
                volume.SetMute(true, ref nobody);
                if (volume.GetMute(out now) == 0 && now) muted++;
            }
        }
        return muted;
    }
}
"@
}
[WolMixer]::Mute($ProcessId)

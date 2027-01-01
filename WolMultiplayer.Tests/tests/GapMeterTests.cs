using System;
using System.Runtime.InteropServices;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GapMeterTests
    {
        [Test]
        private static void TheLongestSinceItWasLastAsked()
        {
            var gaps = new GapMeter();
            T.Equal(0, gaps.Take(), "nothing seen");
            gaps.Seen(5000);
            T.Equal(0, gaps.Take(), "one is no gap");
            gaps.Seen(5015);
            gaps.Seen(5215);
            gaps.Seen(5230);
            T.Equal(200, gaps.Take(), "the longest");
            T.Equal(0, gaps.Take(), "told once");
            gaps.Seen(5380);
            T.Equal(150, gaps.Take(), "one that was open when it was asked is told whole");
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern int GetThreadPriority(IntPtr thread);

        // Windows is asked, for the game's Mono ignores Thread.Priority.
        [Test]
        private static void AThreadOfTheLineRunsAboveNormal()
        {
            if (!OperatingSystem.IsWindows()) return;
            int priority = 0;
            NetThread.Start("test", () => priority = GetThreadPriority(GetCurrentThread())).Join();
            T.Equal(1, priority, "THREAD_PRIORITY_ABOVE_NORMAL");
        }
    }
}

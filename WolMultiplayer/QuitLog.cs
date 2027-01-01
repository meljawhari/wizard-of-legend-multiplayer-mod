using BepInEx.Logging;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Names each step of closing the game. BepInEx writes the log file only every 2 s and loses the
    // rest when the process ends or hangs, so every step is written at once. A log that ends
    // before "The mod is done" names the step that hung; after it, only the game is left.
    // The time since the first step is in each line: a player waits that long for the window to go (Get-SlowQuit in lane-common.ps1).
    internal static class QuitLog
    {
        private static System.Diagnostics.Stopwatch? _since;

        internal static void Step(string done)
        {
            _since ??= System.Diagnostics.Stopwatch.StartNew();
            Plugin.Log.LogInfo($"[Quit] {done}. After {_since.ElapsedMilliseconds} ms. Network threads: {NetThread.Alive}.");
            foreach (var listener in Logger.Listeners)
                if (listener is DiskLogListener disk) disk.LogWriter?.Flush();
        }

#if DEBUG
        /// <summary>A scenario had the goodbye said as on Quit, and the game goes on: the time counts from the real Quit (host-leaves 2026-12-29_07-46-20, "slow to close: 42768 ms").</summary>
        internal static void GoesOn() => _since = null;
#endif
    }
}

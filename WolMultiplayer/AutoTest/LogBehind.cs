#if DEBUG
using BepInEx.Logging;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The log of a test is written on a thread of its own, each line at once. BepInEx writes on the thread that says something whenever 1000 characters have come together,
    /// and what is left every 2 s: the game waited for the disk, and a killed one lost its last lines.
    /// </summary>
    internal static class LogBehind
    {
        internal static void Take()
        {
            foreach (ILogListener listener in Logger.Listeners)
            {
                if (!(listener is DiskLogListener disk) || disk.LogWriter == null || disk.LogWriter is WrittenBehind) continue;
                var own = disk.LogWriter;
                // Its setter is not public.
                typeof(DiskLogListener).GetProperty("LogWriter").GetSetMethod(true).Invoke(disk, new object[] { new WrittenBehind("log", () => own, log: true) });
            }
        }
    }
}
#endif

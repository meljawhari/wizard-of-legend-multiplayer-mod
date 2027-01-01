using System.Diagnostics;

namespace SyncCompare.Tests
{
    /// <summary>How long this process has run on the processor since then. By the clock a comparison of 7 s took over 45 beside a full computer (2026-12-29 23:38), and the test failed
    /// though no rule had become slower.</summary>
    internal sealed class Work
    {
        private readonly double _from = Now;

        private static double Now => Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;

        internal long Ms => (long)(Now - _from);
    }
}

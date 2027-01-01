using System.Diagnostics;
using System.Text;

namespace WolMultiplayer
{
    /// <summary>What the stage "lost time" spent its time on: in the log if it took LeastMs or more.</summary>
    internal static class StageParts
    {
        private const double LeastMs = 5;
        private static readonly Stopwatch _watch = new Stopwatch();
        private static readonly StringBuilder _said = new StringBuilder();
        private static double _before;
        private static int _kinds;

        internal static void Begin()
        {
            _said.Length = 0;
            _before = 0;
            _kinds = 0;
            _watch.Reset();
            _watch.Start();
        }

        internal static void NewKind() => _kinds++;

        internal static void Done(string part)
        {
            if (!_watch.IsRunning) return;
            double now = _watch.Elapsed.TotalMilliseconds;
            _said.Append(part).Append(' ').Append((now - _before).ToString("F1")).Append(", ");
            _before = now;
        }

        internal static void Say()
        {
            double all = _watch.Elapsed.TotalMilliseconds;
            _watch.Stop();
            if (all >= LeastMs) Plugin.Log.LogInfo($"[Clocks] That took {all:F1} ms: {_said}new kinds {_kinds}");
        }
    }
}

#if DEBUG
using System.Collections.Generic;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// What the script of a test costs the game that it tests, part by part. A step that searched the scene in every frame took 250 to
    /// 380 ms of every second in boss fights and the ending (playthrough-air 2026-12-28_12-45-02): the game under test ran slower and
    /// showed differences that no player would have. Uses no Unity type.
    /// </summary>
    internal sealed class HarnessCost
    {
        /// <summary>ms a second. In that run the 10 s of fights, chests and shops without such a search took 4 to 95, on a full computer;
        /// those with one 250 to 380.</summary>
        internal const float Limit = 150f;
        private const double WindowSec = 10;

        private readonly GarbageMeter _parts;
        private readonly HashSet<string> _told = new HashSet<string>();
        private float _worst;
        private string _worstParts = "";

        internal HarnessCost(double ticksPerMs) => _parts = new GarbageMeter(ticksPerMs);

        internal void Took(string part, long ticks) => _parts.Add(part, ticks);

        /// <summary>A note for the run if the last 10 s were over the limit and their largest part has not been named yet, else null.</summary>
        internal string? Look(double now)
        {
            if (!_parts.Due(now, WindowSec, out var window)) return null;
            if (window.Mod > _worst)
            {
                _worst = window.Mod;
                _worstParts = window.Most;
            }
            if (window.Mod <= Limit) return null;
            int end = window.Most.IndexOf(',');
            string largest = end < 0 ? window.Most : window.Most.Substring(0, end);
            int figure = largest.LastIndexOf(' ');
            if (!_told.Add(figure < 0 ? largest : largest.Substring(0, figure))) return null;
            return $"the test's own script took {window.Mod:F0} ms a second (limit {Limit:F0}): {window.Most}";
        }

        /// <summary>For the end of a run; "" = the run was too short to say.</summary>
        internal string Worst => _worstParts == "" ? "" : $"worst 10 s: {_worst:F0} ms a second ({_worstParts})";
    }
}
#endif

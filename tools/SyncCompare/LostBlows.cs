using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A hit on a wizard is told four times within 0.3 s, by a line that may lose each of them. If the first copies are lost, the guest shows the number and the spark,
    // but no stun: by then a later blow was shown, or the host's wizard is free again (WizardHitSync.GuestReceive). The recorder says so on the guest (kind `blow`).
    internal sealed partial class Comparer
    {
        private Dictionary<(string Slot, string Number), Rec>? _blowsOfTheHost;
        private long _blowTrip;
        private bool _blowsAreLate; // too many of them: that is no line, but a fault

        /// <summary>
        /// The host's stun of such a blow, and the standing or walking up to where the wizard was before it, are not looked for on the guest (fault-lossy-5
        /// 2026-12-29_17-17-30: 80.98 s, both copies lost on the way to one guest; 78.34, 78.78 and 79.24 s, the first of two blows in one frame). Only if
        /// the word came later than others do, by a repeat at least, and seldom.
        /// </summary>
        private void DropBlowsWhoseWordWasLost(List<Rec> host)
        {
            const int RepeatMs = 20;    // the first repeat goes out after 30 ms, less a frame's wait of the others
            const int SameBlowMs = 10;  // from the stun to the word of it on the host
            const int OneIn = 4;
            if (host.Count == 0) return;
            if (_blowsOfTheHost == null)
            {
                _blowsOfTheHost = new Dictionary<(string, string), Rec>();
                foreach (var blow in _host.Of("blow")) _blowsOfTheHost[(blow.Key, blow.F[0])] = blow;
                var told = _guest.Of("blow").Where(b => _blowsOfTheHost.ContainsKey((b.Key, b.F[0]))).ToList();
                var trips = told.Select(b => b.T - _blowsOfTheHost[(b.Key, b.F[0])].T).OrderBy(t => t).ToList();
                _blowTrip = trips.Count == 0 ? 0 : trips[trips.Count / 2];
                _blowsAreLate = told.Count(b => b.F[1] != "stuns") * OneIn > Math.Max(told.Count, 2 * OneIn);
            }
            if (_blowsAreLate) return;
            foreach (var word in _guest.InOrder("blow", host[0].Key))
            {
                if (word.F[1] == "stuns" || !_blowsOfTheHost.TryGetValue((word.Key, word.F[0]), out var blow) || word.T - blow.T < _blowTrip + RepeatMs) continue;
                int at = host.FindLastIndex(r => r.F[0] == "Hurt" && r.T <= blow.T && blow.T - r.T <= SameBlowMs);
                if (at < 1 || at + 1 == host.Count) continue;
                // Over: the host's was free by then. Passed: another blow had come.
                if (word.F[1] == "over" ? host[at + 1].F[0] == "Hurt" || host[at + 1].T > word.T : !host.Exists(r => r != host[at] && r.F[0] == "Hurt" && r.T >= host[at].T && r.T <= word.T)) continue;
                string before = host[at - 1].F[0];
                int last = at;
                if (before is "Idle" or "Run")
                {
                    int same = host.FindIndex(at + 1, r => r.F[0] is not ("Idle" or "Run") || r.F[0] == before);
                    if (same > at && host[same].F[0] == before) last = same;
                    else if (same > at) last = same - 1;
                }
                foreach (var one in host.GetRange(at, last - at + 1)) By(one, true, "WordOfTheBlowLost");
                host.RemoveRange(at, last - at + 1);
            }
        }
    }
}

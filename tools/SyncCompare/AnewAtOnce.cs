using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What an enemy does twice within one picture or two of the host's. The host tells its states sixty times a second, so at 120 pictures a second a guest never hears of the first of two.
    internal sealed partial class Comparer
    {
        // The orbs that a summoner calls have no picture for their first second. Just as it comes, the host's go from standing to roaming and back within 8 ms, or stand anew. So the picture seemed to
        // begin with a state on the host, and 995 ms after it on the guest, whose orb still stood as it had been made (last-moments 2026-12-31_07-49-16, 53.2 s, seven orbs; attack-meets-4
        // 2026-12-31_12-28-00, 184.7 s). It came 989 to 997 ms after the orb on both. Only the first picture of a body, counted from when it was made, and only if
        // it was in that one state all the while.
        private bool AsLongAfterItWasMade(string key, Shown host, Shown guest, long limitMs)
        {
            if (key[0] != 'e' || !host.IsFirst || !guest.IsFirst) return false;
            return After(_host, host) is long there && After(_guest, guest) is long here && Math.Abs(there - here) <= limitMs;

            // null too if it was in another state for longer than a glimpse: then the state itself came at another time, and that is told (a knight that began to peck 0.26 s late).
            long? After(Recording game, Shown first)
            {
                if (game.InOrder("esp", key[1..]).FindLast(r => r.T <= first.Began) is not { } made) return null;
                var states = Between(game.InOrder("est", key[1..]), made.T, first.Began + ClipJoinMs).ToList();
                bool stood = states.Count > 0 && states.Select((r, i) => r.F[0] == first.State || i + 1 < states.Count && states[i + 1].T - r.T < _rules["est"].GlimpseMs).All(same => same);
                return stood ? first.Began - made.T : null;
            }
        }
    }
}

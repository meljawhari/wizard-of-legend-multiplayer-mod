using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // Two wizards dash through each other, and each dash strikes the other wizard. The guest's own began a trip sooner on its screen, so it had come further as the host's blow
        // reached it, and had met the other one nearer to where that began: 2.3 and 1.9 units (relics-duel-11 2026-12-30_12-44-25, 185.3 s). By chance one blow of each screen lay at
        // one place, and what was left were the blows on two wizards, 4.3 units apart. Only if both were struck out of a dash on both screens, each noise is at one of the two,
        // and neither stood further off than one dashes in the time that the own dash was ahead.
        private bool BlowsOfTwoDashesThatCrossed(string name, Rec h, Rec g)
        {
            const int FrameMs = 17, LongestDashMs = 250;
            const double AtIt = 1;
            if (!name.StartsWith("Impact", StringComparison.Ordinal) && name != "HitSparkEmitter") return false;
            string own = _guest.Slot;
            foreach (string other in _host.Of("wst").Select(r => r.Key).Distinct().Where(slot => slot != own))
            {
                if (OutOfADash(_host, own, h.T) is not { } ownThere || OutOfADash(_host, other, h.T) is not { } otherThere
                    || OutOfADash(_guest, own, g.T) is not { } ownHere || OutOfADash(_guest, other, g.T) is not { } otherHere) continue;
                long ahead = ownThere.T - ownHere.T;
                if (ahead <= 0 || ahead > LongestTripMs) continue;
                double most = DashUnitsPerMs * (ahead + FrameMs);
                // The own dash struck the other wizard here before the host's word of its blow.
                Rec? Flash(Recording game, string slot, long t) => game.OfItsFrame(game.InOrder("cos"), t).FirstOrDefault(c => c.F[0] == "Flash.w" + slot);
                if (Flash(_host, own, h.T) is not { } a || Flash(_guest, own, g.T) is not { } b
                    || Flash(_host, other, h.T) is not { } c
                    || (Between(_guest.InOrder("cos"), ownHere.T, g.T).FirstOrDefault(x => x.F[0] == "Flash.w" + other) ?? Flash(_guest, other, g.T)) is not { } d) continue;
                if (Far(a, 1, b, 1) <= most && Far(c, 1, d, 1) <= most && (Far(h, 1, a, 1) <= AtIt || Far(h, 1, c, 1) <= AtIt) && (Far(g, 1, b, 1) <= AtIt || Far(g, 1, d, 1) <= AtIt)) return true;
            }
            return false;

            // The dash that a blow at this moment ended.
            Rec? OutOfADash(Recording game, string slot, long t)
            {
                var states = game.InOrder("wst", slot);
                int i = states.FindIndex(s => s.F[0] == "Hurt" && game.SameFrame(s.T, t));
                return i > 0 && IsDash(states[i - 1]) && t - states[i - 1].T <= LongestDashMs ? states[i - 1] : null;
            }
        }
    }
}

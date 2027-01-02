using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The guest's own wizard, on the host. Its player's game stood still over the end of a stun, in one long picture or several on end. The host's copy was free meanwhile and ran on with the last stick it
        // had; the player's own wizard never ran, because with its first picture after that it cast, or the stick was let go (versus-match-chaos 2027-01-01_22-02-21, 56.5 s, client3: 127 ms over the end of the
        // stun, 105 ms of running, then the same cast on both; spells-versus-water-host 2027-01-01_21-29-39, 29.6 s: the picture began as the stun ended, and the release came with the next one).
        // RanUntilTheReleaseCame is the same without a long picture. Nobody can know on the host that a guest's game stands. The run may last as long as those pictures and one trip, no longer, it has to
        // come right out of the stun or the ice that the guest's had too, and what ended it has to be what the player did next: that very release, by its number, or that very cast.
        private bool RanWhileItsPlayerStood(Rec run)
        {
            const int OneFrameMs = 25, TwoFramesMs = 34;
            static bool AtRest(Rec stick) => stick.Num(0) == 0 && stick.Num(1) == 0;
            static bool IsCast(Rec state) => state.F[0] is not ("Idle" or "Run" or "Hurt" or "Frozen" or "Dead" or "Fall" or "TeleToLoc" or "Paused");
            if (run.Key != _guest.Slot || run.F[0] != "Run") return false;
            var here = _host.InOrder("wst", run.Key);
            int i = IndexIn(here, run);
            if (i < 2 || i + 1 >= here.Count || here[i - 2].F[0] is not ("Hurt" or "Frozen") || here[i - 1].F[0] != "Idle") return false;
            Rec hurt = here[i - 2], stand = here[i - 1], end = here[i + 1];
            // It ran with its first look at the stick. The row of a long picture among others can stand a picture late; then the host's silence says that it was one.
            if (!_host.AtMostAFrame(stand.T, run.T) && _host.WroteBetween(_host.WroteOnUntil(stand.T), run.T - OneFrameMs)) return false;

            var there = _guest.InOrder("wst", run.Key);
            int j = Enumerable.Range(1, Math.Max(0, there.Count - 1))
                .Where(n => there[n].F[0] == "Idle" && there[n - 1].F[0] == hurt.F[0] && Math.Abs(there[n - 1].T - hurt.T) <= LongestTripMs)
                .OrderBy(n => Math.Abs(there[n].T - stand.T)).FirstOrDefault();
            if (j < 1 || j + 1 >= there.Count) return false;
            Rec freed = there[j], next = there[j + 1];

            // What the player did next, and that it was this that ended the host's run.
            Rec? did = null;
            if (IsCast(end)) did = next.F[0] == end.F[0] ? next : null;
            else if (end.F[0] == "Idle" && (next.F[0] != "Run" || next.T > end.T))
            {
                did = Between(_guest.InOrder("stick", run.Key), freed.T, next.T).FirstOrDefault(AtRest);
                if (did != null && !_host.WithinAFrameOf(_host.InOrder("stick", run.Key), end.T).Any(r => r.F[2] == did.F[2] && AtRest(r))) return false;
            }
            if (did == null || !_host.NotBefore(end.T, did.T)) return false;

            // The long picture that the stun ended in (the wizard is seen free as it is over), or that began as it ended. From then until the player's deed no more than one usual picture was drawn.
            var over = _guest.Hitches(freed.T - LongestTripMs, freed.T).FirstOrDefault(h => _guest.SameFrame(h.T, freed.T));
            var (ms, ended) = over != null ? (over.Num(1), over.T) : _guest.LongestFrameAround(freed.T);
            if (ms == 0) return false;
            long from = Math.Min(freed.T, (long)(ended - ms));
            double stood = _guest.HeldUpInAll(from, did.T);
            if (did.T - freed.T - _guest.HeldUpInAll(freed.T, did.T) > OneFrameMs) return false;

            // A trip takes longer if the host's game stood as the news came.
            double trip = RoundTrip(did.T) + TwoFramesMs + _host.HeldUpInAll(did.T, end.T);
            return stand.T >= from - trip && _guest.NotAfter(stand.T, freed.T) && end.T - did.T <= trip && end.T - run.T <= stood + trip;
        }
    }
}

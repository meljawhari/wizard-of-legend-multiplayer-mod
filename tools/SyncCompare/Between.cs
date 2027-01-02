using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A body that comes out of a stun or out of ice for a moment and is caught again (kinds "wst" and "est"). The order of states lets a short step off, as
    // one that comes late may lack it. But a body that is free on one screen while the other holds it all along was let go too early there, or held too long.
    internal sealed partial class Comparer
    {
        private static bool Held(Rec r) => r.F[0] is "Hurt" or "Frozen";

        // From one stun or ice to the next one, and what the body did between them.
        private readonly record struct FreeTime(Rec Before, Rec First, Rec Again);

        private static IEnumerable<FreeTime> FreeTimes(List<Rec> states)
        {
            for (int i = 1; i < states.Count; i++)
            {
                if (!Held(states[i - 1]) || Held(states[i])) continue;
                int again = i;
                while (again < states.Count && !Held(states[again]) && states[again].F[0] is not ("Dead" or "Fall" or "Paused" or "TeleToLoc")) again++;
                if (again < states.Count && Held(states[again])) yield return new FreeTime(states[i - 1], states[i], states[again]);
            }
        }

        // The guest's own wizard acts at once and is bound by the rules for that.
        private void FreeBetweenStuns()
        {
            if (_rules["wst"].Compare)
                foreach (var (slot, host, guest) in Groups("wst"))
                    if (slot != _guest.Slot) FreeOnOneScreen("wst", Wizard(slot), host, guest);
            if (_rules["est"].Compare)
                foreach (var (h, g) in _lives)
                    if (h != null && g != null) FreeOnOneScreen("est", Enemy(h.Id, h.From), h.States, g.States);
        }

        // On an uneven line the word that a friend's wizard is free can take longer than the word of the next blow (fault-jitter-50-versus 2026-12-29_15-18-56, 77.2 s: free for
        // 34 ms, the blow before came after 49 ms and the next one after 66; answers took 144 to 215 ms there). So how long the slowest answer around then took says what no
        // screen can have known. Only if both blows came late too, by more than the clocks can be off.
        private bool WordStillOnItsWay(long said, long firstLate, long nextLate, long blow)
        {
            const int AroundMs = 5000, ClockMs = 30;
            if (Math.Min(firstLate, nextLate) <= ClockMs) return false;
            var trips = Between(_guest.InOrder("clk"), said - AroundMs, said + AroundMs).Select(r => r.Num(1)).ToList();
            return trips.Count > 0 && blow <= said + Math.Min(LongestTripMs, trips.Max()) / 2;
        }

        private const int SendingMs = 17; // the host tells of its wizards 60 times a second (PlayerStateSync)

        private void FreeOnOneScreen(string kind, string who, List<Rec> host, List<Rec> guest)
        {
            var none = new HashSet<Rec>();
            var pairOf = new Lazy<Dictionary<Rec, Rec>>(() => Counterparts(host, none, guest, none, true));
            foreach (var free in FreeTimes(guest)) Judge(free, _guest, host, _host, "guest", "host");
            foreach (var free in FreeTimes(host)) Judge(free, _host, guest, _guest, "host", "guest");

            void Judge(FreeTime free, Recording game, List<Rec> other, Recording otherGame, string here, string there)
            {
                long from = free.First.T, to = free.Again.T;
                // A longer one is a step of its own, and the order of states judges it.
                if (to - from > SameStepMs || !Time.Steady(from, _rules[kind].WithinMs) || !HeldAllAlong(other, from, to)) return;
                if (By(free.First, !game.DrewBetween(from, to), "FreeInNoPicture")) return;
                if (By(free.First, otherGame.InOneFrame(from, to), "Unshowable")) return;
                // The host sends an enemy's state every 50 ms, in the first frame after that. What was over by then no guest can know, and all that it misses is
                // that the enemy stands or runs for one to three pictures before the next blow, which it does show (108 in the runs of 2026-12-28, 49 ms at most).
                if (kind == "est" && here == "host" && By(free.First, to - from < _rules[kind].GlimpseMs + _host.LongestFrame(from, to), "FreeBetweenTwoSendings")) return;
                if (kind == "est" && here == "guest" && By(free.First, LetGoLate(free, other, _rules[kind].WithinMs, _rules[kind].GlimpseMs), "LetGoLate")) return;
                if (kind == "est" && here == "guest" && By(free.First, LetGoInALongFrame(free, other, _rules[kind].GlimpseMs), "LetGoInALongFrame")) return;
                // Let go in the last moment before a long frame of the host, and caught at its end: the word of it left the host together with the word of the blow
                // (versus-match 2026-12-28_08-05-29, 68.7 s: 98 ms, a frame of 97.9 ms that began 1 ms after it).
                if (here == "host" && By(free.First, StoodStillUntilTheBlow(from, to), "FreeWhileTheHostStoodStill")) return;
                // Let go and caught again while nothing came from the host (versus-match-lightning 2026-12-28_14-23-00, 103.2 s: 66 ms in 250 ms without news).
                if (kind == "wst" && here == "host" && By(free.First, NothingCameFrom(from, to), "FreeWhileNothingCame")) return;
                // The word that it is free leaves with the host's next sending. The guest's game had begun a long frame by then, and the next blow was there as well before that was
                // over (spells-versus-water-guest 2026-12-29_23-29-41, 56.3 s: free for 61 ms, a frame of 73 ms that began 7 ms after it).
                if (kind == "wst" && here == "host" && pairOf.Value.TryGetValue(free.Again, out var blow) && blow.T > from + SendingMs
                    && By(free.First, _guest.InOneFrame(from + SendingMs, blow.T), "FreeWhileTheGuestStoodStill")) return;
                // A friend's copy is held until the host says that the wizard is free, or as long as its own stun, begun as much later as its blow came, still lasts.
                // Then the next blow is there before it could be let go. The two rules for a step that a late copy went past say when that is so.
                if (kind == "wst" && here == "host" && (By(free.First, CutOffByABlow(host, free.First, guest, _guest, false, pairOf.Value)) || By(free.First, PassedOver(kind, host, free.First, guest, pairOf.Value)))) return;
                if (kind == "wst" && here == "host" && pairOf.Value.TryGetValue(free.Before, out var first) && pairOf.Value.TryGetValue(free.Again, out var next)
                    && By(free.First, WordStillOnItsWay(from, first.T - free.Before.T, next.T - to, next.T), "FreeWhileTheWordWasOnItsWay")) return;
                if (kind == "wst" && here == "host" && pairOf.Value.TryGetValue(free.Before, out var hit) && pairOf.Value.TryGetValue(free.Again, out var caught)
                    && (By(free.First, FreeWhileItsWordWaitedInAStand(free, host, hit, caught)) || By(free.First, FreeBetweenTwoSendingsOfAWizard(free, hit, caught)) || By(free.First, FreeForOnePictureAfterTheSending(free, host, hit, caught)) || By(free.First, FreeBetweenLongFrames(free, hit, caught)))) return;
                Report(kind, from, $"{who}: {here} let it go for {to - from} ms between {free.Before.F[0]} and {free.Again.F[0]} ({free.First.F[0]}), the {there}'s was held all along");
            }
        }

        // The blow can also be the first thing in the frame after it: a wizard was let go as a frame of 85 ms began, that frame ended, and 4 ms later the next blow came, before another picture
        // (last-shots-2 2026-12-30_21-20-17, 264.1 s). In its frame the host sends before it stands still or not at all, and a copy leaves its stun at the host's word only.
        private bool StoodStillUntilTheBlow(long from, long blow) => _host.InOneFrame(from + SameFrameMs, blow)
            || _host.Hitches(from, blow).Any(f => f.T - f.Num(1) <= from + SameFrameMs && f.T <= blow && !_host.DrewBetween(f.T, blow));

        // The same for the order of states: that stand is longer than a glimpse there, and no guest had it.
        private bool LetGoAsTheHostStoodStill(List<Rec> host, Rec stand, List<Rec> guest) => stand.Key != _guest.Slot && (stand.F[0] is "Idle" or "Run")
            && FreeTimes(host).FirstOrDefault(f => f.First == stand) is { First: not null } free && free.Again.T - stand.T <= SameStepMs
            && HeldAllAlong(guest, stand.T, free.Again.T) && (StoodStillUntilTheBlow(stand.T, free.Again.T) || WordWaitedInAStand(stand.T, free.Again.T));

        // The host's was let go all through the guest's hold, and caught again a moment before the guest's was let go: that is the same time of freedom, late by a long frame
        // of the guest (moments-random-refused 2026-12-28_15-34-31, 77.1 s: 186 ms there, 39 ms here).
        private static bool LetGoLate(FreeTime free, List<Rec> host, int withinMs, int glimpseMs)
        {
            int caught = host.FindLastIndex(r => r.T <= free.First.T && Held(r));
            while (caught > 0 && Held(host[caught - 1])) caught--;
            return caught > 0 && host[caught - 1] is var its && its.F[0] == free.First.F[0] && its.T > free.Before.T
                && free.First.T - its.T <= withinMs && free.First.T - host[caught].T <= glimpseMs;
        }

        // The host's was free, and caught again while the guest's game stood in one long frame: after it the guest had both words close together and showed the
        // freedom for a picture, late (clear-view-4p 2027-01-02_02-34-50, 75.1 s: free on the host for 149 ms, a frame of 157 ms on the guest, and after one
        // more picture 29 ms left of it). Only for a glimpse, only for the same state, and only right after that frame.
        private bool LetGoInALongFrame(FreeTime free, List<Rec> host, int glimpseMs)
        {
            long shown = free.First.T;
            if (free.Again.T - shown > glimpseMs) return false;
            int caught = host.FindLastIndex(r => r.T < shown && Held(r));
            while (caught > 0 && Held(host[caught - 1])) caught--;
            return caught > 0 && host[caught - 1] is var its && its.F[0] == free.First.F[0] && its.T > free.Before.T
                && _guest.Hitches(host[caught].T, shown).Any(f => f.T - f.Num(1) <= host[caught].T && f.T <= shown && shown - f.T <= glimpseMs);
        }

        // Held when it began, and not let go within the time that one copy may be later than the other.
        private static bool HeldAllAlong(List<Rec> states, long from, long to)
        {
            int at = LastAt(states, from - SameStepMs);
            if (at < 0) return false;
            // It may have been caught within that time, but not after the other screen's was let go.
            int caught = states.FindIndex(at, Held);
            return caught >= 0 && states[caught].T <= from && states.Skip(caught).TakeWhile(r => r.T <= to + SameStepMs).All(Held);
        }
    }
}

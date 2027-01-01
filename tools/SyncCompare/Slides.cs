using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // At the end of a dash a wizard slides on for a quarter of a second. What of that only one screen comes to.
    internal sealed partial class Comparer
    {
        // The other screen's went from the same dash right into what came after the slide.
        private bool SlideThatOneScreenSkipped(List<Rec> states, Rec slide, List<Rec> others, bool onGuest)
        {
            const int SameEndMs = 100;
            int i = IndexIn(states, slide);
            if (slide.F[0] != "PlayerSlide" || i < 1 || i + 1 >= states.Count || !states[i - 1].F[0].EndsWith("Dash", StringComparison.Ordinal)) return false;
            Rec dash = states[i - 1], next = states[i + 1];
            var there = onGuest ? _host : _guest;
            for (int k = 0; k + 1 < others.Count; k++)
                if (others[k].F[0] == dash.F[0] && Math.Abs(others[k].T - dash.T) <= SameStepMs + there.HeldUp(dash.T, others[k].T) && others[k + 1].F[0] == next.F[0] && Math.Abs(others[k + 1].T - next.T) <= SameEndMs)
                    return SlidForAFrameIntoAPit(slide, next, others[k + 1], onGuest) || StillDashedAsTimeSlowed(dash, slide, others[k], others[k + 1], onGuest);
            return false;
        }

        // A dash that ends over a pit: the wizard slides until the game looks for the pit, in the next frame. A copy that catches up with its dash is over the pit already as that
        // ends, and falls (relics-duel-10 2026-12-30_00-00-35, 143.0 s: the frame took 51 ms on the host, two of the guest's 120). Both must lie at one place; the own wizard goes by no other.
        // The dust of such a slide: DustOfASkippedSlide.
        private bool SlidForAFrameIntoAPit(Rec slide, Rec fall, Rec fallThere, bool onGuest)
        {
            const double SameSpot = 0.1;
            var (game, other) = onGuest ? (_guest, _host) : (_host, _guest);
            return fall.F[0] == "Fall" && slide.Key != _guest.Slot && game.AtMostAFrame(slide.T, fall.T)
                && Lies(game, fall) is { } a && Lies(other, fallThere) is { } b && Math.Abs(a.Num(0) - b.Num(0)) <= SameSpot && Math.Abs(a.Num(1) - b.Num(1)) <= SameSpot;

            // The last place written down in the beginning of the fall: the first can still be on the way.
            static Rec? Lies(Recording recording, Rec fell) =>
                recording.InOrder("wiz", fell.Key).FindLast(r => r.T >= fell.T && r.T <= fell.T + LongestSampleGapMs && r.F.Length > 3 && r.F[3] == "Fall");
        }

        // The own wizard is a step ahead: its dash or lunge was over and it slid, with dust, until the host's blow arrived. The host's was struck before its own had run as long, so it never slid
        // (moments-2 2027-01-01_01-30-41, 213.0 s: a Freezing Lunge of 366 ms and a slide of 32 ms on its own screen, the host's struck after 350 ms). The slide itself: CutOffByABlow.
        private bool DustOfASlideBeforeTheBlow(Rec dust)
        {
            const double Beside = 0.5;
            if (dust.F[0] != "DustEmitter") return false;
            var here = _guest.InOrder("wst", _guest.Slot);
            int i = here.FindLastIndex(r => r.T <= dust.T);
            if (i < 1 || i + 1 >= here.Count || here[i].F[0] != "PlayerSlide" || here[i + 1].F[0] is not ("Hurt" or "Frozen" or "Dead")) return false;
            Rec cast = here[i - 1], slide = here[i], blow = here[i + 1];
            if (blow.T - slide.T > LongestTripMs || !(_guest.InOrder("wiz", _guest.Slot).FindLast(w => w.T <= dust.T) is { } stands) || Off(dust, 1, stands, 0) > Beside) return false;
            var there = _host.InOrder("wst", _guest.Slot);
            int k = there.FindLastIndex(r => r.F[0] == cast.F[0] && Math.Abs(r.T - cast.T) <= SameStepMs);
            return k >= 0 && k + 1 < there.Count && there[k + 1].F[0] == blow.F[0] && Math.Abs(there[k + 1].T - blow.T) <= LongestTripMs && there[k + 1].T - there[k].T <= slide.T - cast.T;
        }

        // Slow motion began as the dash ended: one screen's slid already, the other's had a frame or two to go, and those last until the blow comes (moments-random
        // 2026-12-29_08-45-55, 64.6 s: 30 ms behind, 400 ms of slow motion; 08-39-40, 135.7 s). At its full pace the dash must not have lasted longer than on the screen that slid.
        private bool StillDashedAsTimeSlowed(Rec dash, Rec slide, Rec dashThere, Rec nextThere, bool onGuest)
        {
            const int TwoFramesMs = 35;
            var (slow, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            long lasted = nextThere.T - dashThere.T, slowed = Slowed(slowThere, dashThere.T, nextThere.T);
            return slowed > 0 && lasted - slowed <= slide.T - dash.T - Slowed(slow, dash.T, slide.T) + TwoFramesMs;

            static long Slowed(List<(long From, long Ms)> all, long from, long to) => all.Sum(s => Math.Max(0, Math.Min(to, s.From + s.Ms) - Math.Max(from, s.From)));
        }

        // Thunder Drop and Chaos Drop fly 5.5 units in an eighth of a second by a clock of their own. The signature of another wizard slows the time down, and that begins on its own player's screen a moment
        // before it does on the others. A friend who leaps in just that moment is some way through the air already on one screen as the time slows, and has not set off on the other: so it stays until both
        // come down, half a second later, in the same place (spells-lightning 2026-12-30_13-36-15, 276.5 s: slow 35 ms after the leap on the host, 30 ms before it on the guest, 1.6 units; the
        // same order in four runs before it, under the limit). Never further apart than the leap goes in the time that one screen had of it at full pace, and a step.
        private bool LeaptAsTimeSlowedDown(List<Rec> hs, List<Rec> gs, Rec g, double off)
        {
            const double LeapUnitsPerMs = 0.044, StepUnits = 0.45, SameSpot = 0.2;
            const int WithTheCastMs = 40, OverMs = 100;
            if (g.F.Length < 4 || g.F[3] != "UseThunderDrop" && g.F[3] != "UseChaosDrop") return false;
            if (!(Cast(_guest, g.T) is Rec leap) || !(_host.InOrder("wst", g.Key).Find(s => s.F[0] == leap.F[0] && Math.Abs(s.T - leap.T) <= SameStepMs) is Rec hosts)) return false;
            if (!(SlowedBy(_host, _slowHost.Value, hosts) is { } there) || !(SlowedBy(_guest, _slowGuest.Value, leap) is { } here) || there.Whose != here.Whose) return false;
            long before = there.From - hosts.T, beforeHere = here.From - leap.T;
            if (before > 0 == beforeHere > 0 || g.T < here.From || g.T > here.From + here.Ms + OverMs) return false;
            return off <= LeapUnitsPerMs * Math.Max(before, beforeHere) + StepUnits
                && Lands(hs, hosts, there.From + there.Ms) is { } a && Lands(gs, leap, here.From + here.Ms) is { } b && Math.Abs(a.Num(0) - b.Num(0)) <= SameSpot && Math.Abs(a.Num(1) - b.Num(1)) <= SameSpot;

            Rec? Cast(Recording game, long t) => game.InOrder("wst", g.Key).FindLast(s => s.T <= t) is Rec last && last.F[0] == g.F[3] ? last : null;

            // The slow motion around the beginning of this leap, if another wizard's signature began with it.
            (long From, long Ms, string Whose)? SlowedBy(Recording game, List<(long From, long Ms)> all, Rec cast)
            {
                foreach (var (from, ms) in all)
                    if (Math.Abs(from - cast.T) <= SameStepMs && game.InOrder("wst").Find(s => s.Key != g.Key && s.F.Length > 2 && s.F[2] == "signature" && Math.Abs(s.T - from) <= WithTheCastMs) is Rec by)
                        return (from, ms, by.Key + by.F[0]);
                return null;
            }

            // Where it stands in that cast as the time goes on: down by then. Later a body in its way pushes it aside, a little sooner on one screen (half a unit there).
            static Rec? Lands(List<Rec> places, Rec cast, long over) =>
                places.Find(place => place.T >= Math.Max(cast.T, over) && place.F.Length > 3) is Rec first && first.F[3] == cast.F[0] ? first : null;
        }
    }
}

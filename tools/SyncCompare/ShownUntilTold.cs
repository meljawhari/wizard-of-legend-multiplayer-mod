using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The own wizard began a cast in the frame in which the word of a blow came, 4 ms before it was read; the host had struck it 9 ms before and refused the cast. Thunder Drop lays its field, its
        // mark and its bolt as it begins, before there is any attack by which OfAStoppedCast could know it, and its end takes the field away (moments-random-fight 2026-12-31_16-34-20, 43.3 s).
        // Only for Thunder Drop, and only what it shows so: its field, no further off than it leaps, and up to two frames later what lies at the wizard.
        private bool OfACastThatTheBlowMetAsItBegan(Rec shown)
        {
            const int BlowMs = 35;
            const double OnIt = 0.5, Leaps = 6; // it leaps 5.5 units (jumpRange)
            string own = _guest.Slot;
            var mine = _guest.InOrder("wst", own);
            int c = mine.FindLastIndex(s => _guest.NotAfter(s.T, shown.T) && IsCast(s));
            if (own == "0" || c < 0 || c + 1 >= mine.Count || shown.T - mine[c].T > BlowMs) return false;
            Rec cast = mine[c], blow = mine[c + 1];
            if (cast.F[0] != Drop || !IsBlow(blow) || !_guest.AtMostAFrame(cast.T, blow.T) || !CastIntoAStun(cast.T)) return false;
            if (_host.InOrder("wst", own).Exists(s => s.F[0] == cast.F[0] && Math.Abs(s.T - cast.T) <= SameStepMs)) return false;
            return PlaceAt(_guest.InOrder("wiz", own), shown.T) is var (x, y) && Math.Sqrt(Math.Pow(x - shown.Num(1), 2) + Math.Pow(y - shown.Num(2), 2)) <= (shown.F[0] == Field ? Leaps : OnIt);
        }

        // The same on a friend's screen. The host passes a press on as it comes, and only its own next frame shows whether its wizard can cast: a blow came first in that frame. Two guests began the
        // friend's Thunder Drop 4 ms after that blow and read the word of it 1 ms later, in the same frame (clear-view-versus-4p 2027-01-01_23-44-52, 69.7 s). The field was begun and ended in that
        // frame; the bolt, its clap and its mark go with the host's word, and the mod says so itself.
        // So only the field of a Thunder Drop, in the frame of its cast; the very blow (by its number) that the host had struck before ended it within a frame; the host's wizard never cast it; and the
        // bolt of that cast was taken back here.
        private bool FieldOfAFriendsCastThatTheBlowMet(Rec shown)
        {
            return shown.F[0] == Field && new[] { "1", "2", "3" }.Any(slot => slot != _guest.Slot && FieldThatTheBlowMet(shown, slot, began => _guest.AtMostAFrame(began.Cast, began.Blow)));
        }

        // And of an own cast that the blow met on its way: the host's wizard was struck 24 ms after the press here and before that press was there, and the word of the blow came 30 ms after the cast
        // (clear-view-versus-4p 2027-01-02_03-43-12, 48.8 s). OfACastThatTheBlowMetAsItBegan is for a word of the same frame. So no longer than a round trip and a frame, and all else as for a friend's:
        // the same blow on both screens, no such cast on the host, and the bolt taken back at its word.
        private bool FieldOfAnOwnCastThatTheBlowMet(Rec shown)
        {
            const int FrameMs = 35;
            return shown.F[0] == Field && _guest.Slot != "0" && FieldThatTheBlowMet(shown, _guest.Slot, began => began.Blow - began.Cast <= RoundTrip(began.Cast) + FrameMs);
        }

        // The own wizard of such a cast had leapt for 50 ms as the word of the blow ended it, and was led back from there: 2.08 units from the host's in one look, 23 ms after the blow, and 0.6 in the next,
        // 70 ms later (clear-view-versus-4p 2027-01-02_05-06-31, 47.9 s). One that is not led back stays a difference.
        private bool OnTheWayOfALeapThatTheBlowMet(Rec at, double limit)
        {
            const int SoonMs = 150, BackMs = 250;
            var states = _guest.InOrder("wst", at.Key);
            int blow = states.FindLastIndex(s => s.T <= at.T && IsBlow(s));
            while (blow > 0 && IsBlow(states[blow - 1])) blow--; // one blow after another
            if (at.Key == "0" || blow < 1 || states[blow - 1].F[0] != Drop || at.T - states[blow].T > SoonMs) return false;
            Rec cast = states[blow - 1];
            if (states[blow].T - cast.T > RoundTrip(cast.T) + 35 || !NeverWasAtTheHost(at.Key, cast.T, states[blow].T)) return false;
            List<Rec> mine = _guest.InOrder("wiz", at.Key), its = _host.InOrder("wiz", at.Key);
            bool Near(Rec r, double units) => PlaceAt(its, r.T) is var (x, y) && Math.Sqrt(Math.Pow(x - r.Num(0), 2) + Math.Pow(y - r.Num(1), 2)) <= units;
            return Near(at, LeapUnits) && mine.Exists(r => r.T > at.T && r.T - at.T <= BackMs && Near(r, limit / 2));
        }

        private const double LeapUnits = 6; // it leaps 5.5 (jumpRange)

        private const string Drop = "UseThunderDrop", Field = "LightningField", Bolt = "LightningStrike";

        private bool FieldThatTheBlowMet(Rec shown, string slot, Func<(long Cast, long Blow), bool> soon)
        {
            var states = _guest.InOrder("wst", slot);
            int c = states.FindLastIndex(s => _guest.NotAfter(s.T, shown.T) && IsCast(s)); // the blow is of the same frame
            if (c < 0 || c + 1 >= states.Count || states[c].F[0] != Drop || !_guest.AtMostAFrame(states[c].T, shown.T)) return false;
            long began = states[c].T;
            if (!IsBlow(states[c + 1]) || !soon((began, states[c + 1].T))) return false;
            if (!NeverWasAtTheHost(slot, began, states[c + 1].T)) return false;
            return PlaceAt(_guest.InOrder("wiz", slot), shown.T) is var (x, y) && Math.Sqrt(Math.Pow(x - shown.Num(1), 2) + Math.Pow(y - shown.Num(2), 2)) <= LeapUnits;
        }

        // The very blow that ended this Thunder Drop here had struck the host's wizard before, which never cast it; and its bolt was told as taken back.
        private bool NeverWasAtTheHost(string slot, long began, long ended)
        {
            const int BlowMs = 35;
            var here = Between(_guest.InOrder("blow", slot), began, ended + BlowMs).FirstOrDefault();
            var there = here == null ? null : Between(_host.InOrder("blow", slot), here.T - LongestTripMs, here.T).LastOrDefault(b => b.F[0] == here.F[0]);
            if (there == null || _host.InOrder("wst", slot).Exists(s => s.F[0] == Drop && Math.Abs(s.T - began) <= SameStepMs)) return false;
            return Between(_guest.InOrder("gone", "w" + slot), began, here!.T + LongestTripMs).Any(g => g.F.Length > 3 && g.F[0] == Bolt && g.F[1] == Drop && g.F[3] == "1");
        }
    }
}

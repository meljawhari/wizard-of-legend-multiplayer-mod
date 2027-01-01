using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A death slowed the time down 21 ms apart, just as a wizard struck again and again with its Flame Returner. The host's second stroke came 0.43 s after the guest's, and the guest's third lay as
        // near to it, so there were two that it could be (soak-versus-4p 2026-12-29_22-02-09, 418.5 s). Within one cast the strokes go by their order, if both screens have as many: the second is
        // the second, and it must have been put off by the slow motion. If one screen has a stroke more, none is excused: whichever it is, the other never had it.
        private bool StrokePutOffBySlowMotion(string key, Shown one, List<Shown> mine, List<Shown> others, bool onGuest)
        {
            bool PutOff(Shown o) => PutOffBySlowMotion(onGuest ? o.Began : one.Began, onGuest ? one.Began : o.Began) || LateByTheGamesTime(key, onGuest ? o : one, onGuest ? one : o, onGuest ? others : mine, onGuest ? mine : others)
                || DueInTheFrameInWhichTheTimeSlowed(key, one, o, mine, others, onGuest) || DueInTheFrameInWhichTheTimeSlowed(key, o, one, others, mine, !onGuest);
            bool Like(Shown o) => o.Again && o.Clip == one.Clip && Math.Abs(o.R.Num(1) - one.R.Num(1)) < 0.05;
            var could = others.FindAll(o => Like(o) && PutOff(o));
            if (could.Count == 0) return false;
            if (key[0] is not ('w' or 'e')) return could.Count == 1; // no states of helpers are recorded
            var (its, theirs) = onGuest ? (_guest, _host) : (_host, _guest);
            if (StateIn(its, key, one) is not { } cast) return could.Count == 1;
            var same = could.Select(o => StateIn(theirs, key, o)).Where(s => s != null && s.F[0] == cast.F[0]).OrderBy(s => Math.Abs(s!.T - cast.T)).FirstOrDefault();
            if (same == null) return could.Count == 1;
            var here = mine.FindAll(o => Like(o) && StateIn(its, key, o) == cast);
            var there = others.FindAll(o => Like(o) && StateIn(theirs, key, o) == same);
            if (here.Count != there.Count) return false;
            // Each blow is a state of its own: one of one says nothing about which it is (soak-coop-3p 2026-12-30_16-33-58, 307.9 s: three that it could be).
            return here.Count == 1 ? could.Count == 1 : PutOff(there[here.IndexOf(one)]);
        }

        // A frost archer let its third arrow fly 276 ms into a slow motion, and its copies, which had begun the attack 60 ms later, theirs 371 and 402 ms after the host's. The two slow motions had begun
        // 16 and 3 ms apart (moments-random-fight 2026-12-31_13-49-57, 203.4 s), and PutOffBySlowMotion goes by that alone. The pictures say how much of the
        // game's time each screen's attack had lasted by then: 1246, 1221 and 1222 ms. (GameMs would reckon with a slow motion that is as slow all through; this one was not.)
        // The host can be the one behind, and so can a wizard: slot 2's Piercing Shock had begun 39 ms later there than on its player's screen, and its fifth stroke came before the slow motion
        // on that screen and 0.53 s into it on the host (2026-12-31_16-34-20, 168.6 s).
        private bool LateByTheGamesTime(string key, Shown h, Shown g, List<Shown> host, List<Shown> guest)
        {
            if (key[0] is not ('e' or 'w') || StateIn(_host, key, h) is not { } there || StateIn(_guest, key, g) is not { } here || there.F[0] != here.F[0]) return false;
            bool guestIsLate = g.Began > h.Began;
            var (late, soon, lateSlow, soonSlow) = guestIsLate ? (g, h, _slowGuest.Value, _slowHost.Value) : (h, g, _slowHost.Value, _slowGuest.Value);
            long behind = guestIsLate ? here.T - there.T : there.T - here.T, later = late.Began - soon.Began;
            return behind > 0 && behind <= MostBehindMs && later > 0 && later <= behind * LeastTimes
                && lateSlow.Any(s => late.Began > s.From && late.Began <= s.From + s.Ms + _rules["wst"].GlimpseMs && soonSlow.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && soon.Began > f.From - behind))
                && Math.Abs(Lasted(host, there, h) - Lasted(guest, here, g)) <= TwoFramesMs;
        }

        private static double Lasted(List<Shown> its, Rec attack, Shown until) => its.Where(o => o.Began >= attack.T - StillMs && o.R.T <= until.Began + StillMs).Sum(o => o.GameMs);

        // The time slowed down in a frame of 105 ms of the host, and the game counts all of such a frame as slow. The third arrow of a frost archer was due in it, 1.29 s into the attack as on the
        // guest, where it had left 8 ms before the slow motion: it left 0.43 s later (moments-random-fight 2026-12-31_15-42-47, 202.9 s). late: the screen with that frame.
        private bool DueInTheFrameInWhichTheTimeSlowed(string key, Shown late, Shown soon, List<Shown> its, List<Shown> others, bool lateIsGuest)
        {
            var (game, other) = lateIsGuest ? (_guest, _host) : (_host, _guest);
            var (slow, otherSlow) = lateIsGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            if (key[0] != 'e' || late.Began <= soon.Began || StateIn(game, key, late) is not { } attack || StateIn(other, key, soon) is not { } same || attack.F[0] != same.F[0]) return false;
            long due = attack.T + soon.Began - same.T;
            return Math.Abs(attack.T - same.T) <= MostBehindMs && Math.Abs(Lasted(its, attack, late) - Lasted(others, same, soon)) <= TwoFramesMs
                && slow.Any(s => late.Began > s.From && late.Began <= s.From + s.Ms + _rules["wst"].GlimpseMs && otherSlow.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && soon.Began <= f.From + UsualFrameMs)
                    && game.LongestFrameAround(s.From) is var (ms, ended) && ms >= LongMs && due <= ended && due >= ended - ms - UsualFrameMs);
        }

        // A frost archer lays its first arrow on the bow in the frame after its attack begins. The time had slowed down 34 ms before that on the host, and the copies, a few ms behind, began the same
        // attack 159 ms later. It died in the slow motion, and theirs a frame after they had begun: no arrow was there yet (moments-random-fight 2026-12-31_16-34-20, 124.8 s). Only one that never
        // left the hand and went with its archer, only in that attack, and if the copy had no more time for it than the host's had needed and a frame.
        private bool LaidOnByOneThatDiedAsItsCopyBegan(Rec shot)
        {
            if (!shot.F[0].StartsWith('e') || TurnOf(_host, shot) is not { } turn || !HadNoWayYet(turn)) return false;
            string id = shot.F[0][1..];
            if (Attack(_host, shot.T) is not var (began, died) || !_host.InOrder("went", "p" + shot.Key).Exists(w => _host.SameFrame(w.T, died.T))) return false;
            var copy = _guest.InOrder("est", id).Find(s => s.F[0] == began.F[0] && s.T >= began.T - UsualFrameMs && s.T - began.T <= SameStepMs);
            return copy != null && Attack(_guest, copy.T) is var (its, over) && over.T - its.T <= shot.T - began.T + UsualFrameMs
                && _slowHost.Value.Exists(s => began.T > s.From && died.T <= s.From + s.Ms) && _slowGuest.Value.Exists(s => its.T > s.From && over.T <= s.From + s.Ms);

            (Rec Began, Rec Died)? Attack(Recording game, long at)
            {
                var states = game.InOrder("est", id);
                int i = states.FindLastIndex(s => s.T <= at);
                return i >= 0 && i + 1 < states.Count && states[i + 1].F[0] == "Dead" ? (states[i], states[i + 1]) : null;
            }
        }
    }
}

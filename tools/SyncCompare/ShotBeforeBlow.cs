using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What a guest's enemy let fly before the blow that kept the host's from it: nobody could tell the guest then.
    internal sealed partial class Comparer
    {
        // A frost archer hangs five ice arrows in the air and lets one fly every 0.2 s. The host's was struck in the very frame in which its fifth was due, and slot 2's game had
        // let the fifth fly 7 ms before that blow (playthrough 2026-12-30_17-44-28, 230.3 s); it broke on a wizard in the moment in which the news came, so nothing was left to take
        // back. Slot 1's game took its own back. No health was lost: hits on wizards are the host's.
        // Only the last arrow of a volley of which both screens show the ones before it, only if the host's was due within a frame of the blow, 0.2 s after its last one. In slow motion that
        // is longer by the clock: then another archer of the host must show it, whose arrow flew in the frame of that last one and whose next came within a frame of the blow
        // (moments-random-fight 2026-12-29_18-33-54, 130.4 s: the second arrow, 0.85 s after the first;
        // both archers' flew 25 and 27 ms sooner on that guest, so there two frames are allowed),
        // only if the guest's enemy was struck out of that attack next, and only if nobody has a number of it. After the host's blow: AfterItsEnd.
        private bool ShotBeforeTheBlow(Rec arrow)
        {
            const string Volley = "FrostArcherAttack";
            const int EveryMs = 200; // the game's own number: FrostArcherAttackState.projectileReleaseDelay
            if (arrow.F[1] != Volley || !arrow.F[0].StartsWith('e')) return false;
            string id = arrow.F[0].Substring(1);
            List<Rec> here = _guest.InOrder("est", id), there = _host.InOrder("est", id);
            int g = here.FindIndex(s => s.T >= arrow.T), h = there.FindIndex(s => s.T > arrow.T);
            if (g < 1 || h < 1 || !IsBlow(here[g]) || !IsBlow(there[h]) || IsBlow(here[g - 1]) || here[g - 1].F[0] != there[h - 1].F[0]) return false;
            var blow = there[h];
            if (blow.T < arrow.T || blow.T - arrow.T > UsualFrameMs * 2 || here[g].T - blow.T is < 0 or > LongestTripMs) return false;
            List<Rec> Flown(Recording game, long from, long to) => Between(game.InOrder("atk"), from, to).Where(a => a.F[0] == arrow.F[0] && a.F[1] == Volley).ToList();
            List<Rec> mine = Flown(_guest, here[g - 1].T, here[g].T), its = Flown(_host, there[h - 1].T, blow.T);
            if (its.Count < 1 || mine.Count != its.Count + 1 || mine[^1] != arrow) return false;
            long due = its[^1].T + EveryMs;
            bool AFrame(long a, long b) => _host.AtMostAFrame(Math.Min(a, b), Math.Max(a, b));
            bool OthersToo() => _host.InOrder("atk").Where(a => a.F[1] == Volley && a.F[0] != arrow.F[0]).GroupBy(a => a.F[0]).Any(one =>
                one.Where(a => a.T >= its[^1].T - UsualFrameMs).Take(2).ToList() is [var last, var next] && AFrame(last.T, its[^1].T) && AFrame(next.T, blow.T));
            return (_host.AtMostAFrame(arrow.T, blow.T) && AFrame(due, blow.T) || OthersToo())
                && !Between(_guest.InOrder("dmg"), arrow.T, here[g].T).Any(n => n.Key.StartsWith('w'));
        }
    }
}

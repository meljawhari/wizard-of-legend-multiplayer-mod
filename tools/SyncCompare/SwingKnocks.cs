using System;
using System.Linq;

namespace SyncCompare
{
    // What a knight's swing touched on one screen after a hit had stopped it on the other (O1013).
    internal sealed partial class Comparer
    {
        // A boulder of a shield struck a knight 8 ms after its swing had sounded, and that was the end of the swing. On the guest the word of it came 1 ms after the swing had reached the three
        // boulders beside it: three knocks with their sparks, on things that go at the same time on both screens (spells-earth+fps120 2027-01-01_02-57-30, 53.4 s; either screen can be the one
        // that knocks, spells-earth 2026-12-29_00-43-43, 209.3 s). No guest can know of such a hit sooner, and to keep every knock back for that word would make all of them late.
        // By the sound of the swing, and not by its state: slow motion puts that off by 0.1 s. Only if the same hit ends the swing here too, soon after; not if the swing struck anybody.
        private bool KnockOfASwingThatAHitStopped(string name, Rec knock, bool onGuest)
        {
            const string Knock = "ImpactPhysicalLight", Swing = "KnightAttack";
            const int TouchesWithinMs = 60, CutSoonerMs = 80, CutHereMs = 100, BesideEachOtherMs = 200;
            const double Reach = 3.5, OnABody = 0.5;
            if (name != Knock) return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            return here.Of("ene").Select(r => r.Key).Distinct().Any(id =>
            {
                if (PlaceAt(here.InOrder("ene", id), knock.T) is not var (x, y) || Away(x, y) > Reach) return false;
                if (SwingOf(here, id, knock.T - TouchesWithinMs, knock.T) is not { } swing) return false;
                var states = here.InOrder("est", id);
                int now = states.FindLastIndex(s => s.T <= knock.T);
                if (now < 0 || states[now].F[0] != "Attack" || now + 1 >= states.Count || states[now + 1] is var cut && (cut.F[0] != "Hurt" || cut.T - knock.T > CutHereMs)) return false;
                // When the swing would have touched them there. If it did not even sound, the clocks say it.
                long due = SwingOf(there, id, swing.T - BesideEachOtherMs, swing.T + BesideEachOtherMs) is { } other ? other.T + knock.T - swing.T : knock.T;
                var its = there.InOrder("est", id);
                return Enumerable.Range(1, Math.Max(0, its.Count - 1)).Any(i => its[i].F[0] == "Hurt" && its[i - 1].F[0] == "Attack" && its[i].T <= due && its[i].T >= due - CutSoonerMs)
                    && !Between(here.InOrder("hit"), swing.T, states[now + 1].T).Any(h => h.F.Length > 2 && h.F[2] == "e" + id)
                    && !new[] { "wiz", "ene" }.Any(kind => here.Of(kind).Select(r => r.Key).Distinct().Any(key => !(kind == "ene" && key == id)
                        && PlaceAt(here.InOrder(kind, key), knock.T) is var (bx, by) && Away(bx, by) <= OnABody));
            });

            double Away(double x, double y) => Math.Sqrt(Math.Pow(x - knock.Num(1), 2) + Math.Pow(y - knock.Num(2), 2));
            Rec? SwingOf(Recording game, string id, long from, long to) => Between(game.InOrder("snd"), from, to).LastOrDefault(s => s.F[0] == Swing
                && PlaceAt(game.InOrder("ene", id), s.T) is var (x, y) && Math.Abs(x - s.Num(1)) <= SamePlace && Math.Abs(y - s.Num(2)) <= SamePlace);
        }
    }
}

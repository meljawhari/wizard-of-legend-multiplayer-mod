using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // SecondOfABlowOfTheGuestsOnly where other pillars of the same cast struck the same one in the same tenth of a second: then the host's hits do not say whose they were (spells-versus-chaos-guest
        // 2027-01-01_22-38-28, 150.7 s: eight lancers around a wizard that each of them threw on). The pillar itself says it. One of a lancer that has met somebody strikes once more at once and is over
        // (ChaosPillar.OnTargetHit, PhantomLancer.CreatePillar: one more interval, from now). One that has met nobody strikes on every eighth of a second, and each of its blows is heard at its place.
        // So: the host's stood at the very same place, struck with the guest's, and once more an interval later. Only the guest's own, which acts at its own touch, and only if that touch is
        // written down for it: each last blow takes one hit of that moment for itself.
        private bool TheHostsPillarStruckOn(Rec first, Rec last)
        {
            const int EveryMs = 125, TwoFramesMs = 35, StrikesMs = 200, BeforeMs = 400, WrittenMs = 2;
            const double Still = 0.02;
            if (_guest.Slot == "0" || last.F[0] != "w" + _guest.Slot) return false;
            var twin = Between(_host.InOrder("atk"), first.T - _rules["est"].GlimpseMs, first.T + _rules["est"].GlimpseMs).Where(Here).OrderBy(a => Math.Abs(a.T - first.T)).FirstOrDefault();
            if (twin == null || Blows(_guest, last.T - TwoFramesMs, last.T).LastOrDefault() is not { } met) return false;
            long same = twin.T + met.T - first.T;
            if (Blows(_host, same - TwoFramesMs, same + TwoFramesMs).LastOrDefault() is not { } its) return false;
            if (Blows(_host, its.T + EveryMs - TwoFramesMs, its.T + EveryMs + TwoFramesMs).LastOrDefault() is not { } next) return false;
            return !Between(_host.InOrder("atk"), twin.T + 1, next.T + TwoFramesMs).Any(Here) && HasAHitOfItsOwn();

            bool Lancers(Rec a) => a.F[0] == last.F[0] && a.F[1] == last.F[1];
            bool Here(Rec a) => Lancers(a) && Apart(a, last) <= Still;
            IEnumerable<Rec> Blows(Recording game, long from, long to) => Between(game.InOrder("snd"), from, to)
                .Where(s => s.F[0] == "ChaosStormEnd" && Math.Abs(s.Num(1) - last.Num(2)) <= Still && Math.Abs(s.Num(2) - last.Num(3)) <= Still);

            bool HasAHitOfItsOwn()
            {
                var blows = Between(_guest.InOrder("atk"), last.T - BeforeMs - StrikesMs, last.T).Where(Lancers).ToList();
                var hits = Between(_guest.InOrder("hit"), last.T - BeforeMs - TwoFramesMs, last.T + WrittenMs).Where(h => h.F[2] == last.F[0]).ToList();
                foreach (var blow in blows.Where(b => b.T >= last.T - BeforeMs && blows.Exists(a => a.T < b.T && b.T - a.T <= StrikesMs && Apart(a, b) <= Still)))
                {
                    int hit = hits.FindIndex(h => h.T >= blow.T - TwoFramesMs && h.T <= blow.T + WrittenMs);
                    if (blow == last) return hit >= 0;
                    if (hit >= 0) hits.RemoveAt(hit);
                }
                return false;
            }
        }
    }
}

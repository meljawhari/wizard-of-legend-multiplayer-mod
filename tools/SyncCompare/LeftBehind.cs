using System;
using System.Linq;

namespace SyncCompare
{
    // What playthrough-earth 2026-12-30_08-59-33 (version 886) showed and is no fault of the mod: each bound to its cause on record.
    internal sealed partial class Comparer
    {
        // The axes of Whirling Axe are drawn to their wizard and stop at walls. One whose wizard was put far away catches on the corner of a tile on its way and crumbles there when its time
        // is over: seven of eight on the same corner on all three screens, and one 46 units on its way on two screens and 94 on the third (315.2 s), with the wizard 171 units
        // from where he had been. Only for the end of an axe of the same wizard on both screens, if he stands at one place on both and it is out of his sight on both.
        private bool OfAnAxeLeftBehind(string name, Rec h, Rec g)
        {
            const string Axe = "UseWhirlingAxe";
            const int GoneMs = 400, LivesMs = 10000; // it is taken away 0.25 s after it crumbled
            const double AtIt = 1.5, OutOfSight = 30, OnePlace = 1.5;
            if (name is not ("RockDebrisEmitter" or "EarthPebble")) return false;
            var there = Axes(_host, h);
            return there != null && Axes(_guest, g) is { } here && there.Value.Slot == here.Slot
                && Math.Sqrt(Math.Pow(there.Value.At.Num(0) - here.At.Num(0), 2) + Math.Pow(there.Value.At.Num(1) - here.At.Num(1), 2)) <= OnePlace;

            (string Slot, Rec At)? Axes(Recording game, Rec crumbs)
            {
                foreach (var went in Between(game.InOrder("went"), crumbs.T, crumbs.T + GoneMs).Where(w => w.Key.StartsWith('a') && Off(w, 0, crumbs, 1) <= AtIt))
                {
                    var axe = Between(game.InOrder("atk"), crumbs.T - LivesMs, crumbs.T).LastOrDefault(a => a.Key == went.Key[1..]);
                    if (axe == null || axe.F[1] != Axe || !axe.F[0].StartsWith('w')) continue;
                    string slot = axe.F[0][1..];
                    if (game.InOrder("wiz", slot).LastOrDefault(w => w.T <= crumbs.T) is { } at && Off(at, 0, crumbs, 1) >= OutOfSight) return (slot, at);
                }
                return null;
            }
        }

        // A blow poisoned an enemy on the host, and the next blow of the same frame killed it before the poison bit for the first time, which is what sounds. The guests hear of the poison
        // and of the death, and their copy, which lived 60 ms longer, was bitten once (132.8 s, both guests). Only if the poisoning blow and the death are in one frame of the host,
        // and between the news of the blow and that of the death on the guest.
        private bool BittenBeforeTheNewsOfItsDeath(string name, Rec sound)
        {
            const int NewsMs = 100;
            const double SamePlace = 0.1;
            if (name != "PoisonEffect") return false;
            return Between(_host.InOrder("snd"), sound.T - NewsMs, sound.T + OneFrameMs).Where(s => s.F[0] == "ImpactPoison" && Off(s, 1, sound, 1) <= SamePlace)
                .Any(blow => Between(_host.InOrder("est"), blow.T, blow.T + OneFrameMs).Where(s => s.F[0] == "Dead")
                    .Any(dead => Between(_host.InOrder("hit"), blow.T, dead.T).Count(x => x.Key == "e" + dead.Key) > 1
                        && Between(_guest.InOrder("est", dead.Key), sound.T, sound.T + NewsMs).Any(s => s.F[0] == "Dead")));
        }
    }
}

using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A Chaos Weapon hovers after its wizard by speed (ChaosWeapon.MoveToTarget), and sounds from where it is as it is let go. If the wizard has just run on, each screen's is somewhere else on its
        // way (spells-chaos 2026-12-31_09-36-37, 140.8 s: 1.6 units). From there on it flies to the place that the host names (WeaponsGo), and that strike is judged with itself.
        // Only if both are beside the same wizard, and both screens have a strike of his weapons at one and the same place soon after.
        private bool WeaponLetGoAsItCaughtUp(Rec h, Rec g)
        {
            const string Sound = "StandardSpinSingle", Skill = "UseChaosWeapons";
            const int FliesMs = 600, TogetherMs = 100;
            const double Hovers = 4, MostApart = 2.5, SamePlace = 0.1;
            if (h.Kind != "snd" || h.F[0] != Sound || g.F[0] != Sound || Units(h, 1, g, 1) > MostApart) return false;
            return Strikes(_host, h).Any(there => Strikes(_guest, g).Any(here => here.F[0] == there.F[0] && Math.Abs(here.T - there.T) <= TogetherMs && Units(there, 2, here, 2) <= SamePlace));

            System.Collections.Generic.IEnumerable<Rec> Strikes(Recording game, Rec sound) => Between(game.InOrder("atk"), sound.T, sound.T + FliesMs)
                .Where(a => a.F[1].StartsWith(Skill, StringComparison.Ordinal) && a.F[0].StartsWith('w') && PlaceAt(game.InOrder("wiz", a.F[0][1..]), sound.T) is var (x, y)
                    && Math.Pow(sound.Num(1) - x, 2) + Math.Pow(sound.Num(2) - y, 2) <= Hovers * Hovers);
        }

        // As OfOneOnItsWayToWhereTheTestPutIt, for a wizard (kind "apart", "wizard", with both places): the test put it 3 units aside, and 10 ms later it burned on the host, in the new place. On the guest
        // it burned at the same time, 14 ms after that word was written, and the word was not there yet: the old place (spells-versus-fire-guest 2026-12-31_10-10-29, 17.1 s).
        // Only a sound at the wizard's very place, in the two frames beside it on the host, and on the guest on the straight way between the two places.
        private bool OfAWizardOnItsWayToWhereTheTestPutIt(Rec h, Rec g)
        {
            const int TwoFramesMs = 35, GlidesMs = 300;
            const double AtIt = 0.1, OnIt = 0.5;
            return h.Kind == "snd" && h.F[0] == g.F[0] && _host.InOrder("apart", "wizard").Exists(put => put.F.Length > 5 && Math.Abs(put.T - h.T) <= TwoFramesMs && Math.Abs(g.T - put.T) <= GlidesMs
                && Units(h, 1, put, h.T >= put.T ? 4 : 2) <= AtIt && OffTheWay(g.Num(1), g.Num(2), put.Num(2), put.Num(3), put.Num(4), put.Num(5)) <= OnIt);
        }
    }
}

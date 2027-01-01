// Network/ShownHits.cs (W2-B).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShownHitsTests
    {
        [Test]
        private static void EachShownHitSilencesOneNews()
        {
            var hits = new ShownHits();
            hits.Add(0, "Fireball", 10f);
            hits.Add(0, "Fireball", 10.1f);
            T.Check(!hits.Take(2, "Fireball", 10.2f), "another wizard");
            T.Check(!hits.Take(0, "Dash", 10.2f), "another skill");
            T.Check(hits.Take(0, "Fireball", 10.2f), "first");
            T.Check(hits.Take(0, "Fireball", 10.3f), "second");
            T.Check(!hits.Take(0, "Fireball", 10.3f), "a third hit was seen by the host only");
        }

        // relics-duel-9 2026-12-28_03-55-41, 122.1 s: the own fire ball met the host's first and touched the wizard without its damage, unseen.
        [Test]
        private static void ABlowOnAWizardThatShowsNothingDoesNotHideTheHosts()
        {
            var hits = new ShownHits();
            hits.Add(0, "ShootFireball", 10f, seen: false);
            T.Check(!hits.Take(0, "ShootFireball", 10.05f), "the host's blow has still to be shown");
            hits.Add(0, "ShootFireball", 11f, seen: true);
            T.Check(hits.Take(0, "ShootFireball", 11.05f), "one that was seen is not shown again");
        }

        // The other way round (LateBlows): the host's blow was shown by its word, and the own copy lands it later. In the slow motion of a signature the game counts 0.17 s in 0.88 s.
        [Test]
        private static void ABlowOfTheOwnCopyInSlowMotionIsTheHostsThatWasShown()
        {
            const int Fire = 2, Water = 6;
            const float Heard = 10f, Slow = 0.17f / 0.88f, Wait = 0.15f;
            foreach (float speed in new[] { Slow, 1f })
                foreach (float later in new[] { 0.2f, 0.5f, 0.7f }) // s of the real time after the word
                {
                    var told = new ShownHits(Wait);
                    told.AddOnEnemy(7, seen: true, fromStatus: false, Heard, element: Fire);
                    float now = Heard + later * speed;
                    bool late = later * speed <= Wait;
                    T.Check(told.HasOnEnemy(7, false, now, Fire) == late && told.HasOnEnemy(7, false, now, Fire) == late, $"{later} s later at {speed}: asking takes nothing");
                    T.Check(!told.HasOnEnemy(8, false, now, Fire) && !told.HasOnEnemy(7, true, now, Fire) && !told.HasOnEnemy(7, false, now, Water), "another one, a tick, another element: not that blow");
                    T.Check(told.TakeOnEnemy(7, false, now, out _, Fire) == late, "it stands for one blow");
                    T.Check(!told.HasOnEnemy(7, false, now, Fire), "and only for one");
                }
        }

        // helpers 2026-12-27_22-02-22_L3, 395.0 s: the flash and the spark of a familiar's blow were missing on the guest.
        [Test]
        private static void ATickThatShowsNothingDoesNotHideTheBlow()
        {
            var hits = new ShownHits();
            hits.AddOnEnemy(7, seen: false, fromStatus: true, 10f);
            T.Check(!hits.TakeOnEnemy(7, fromStatus: false, 10.01f), "the blow is still to be shown");
            T.Check(!hits.TakeOnEnemy(7, fromStatus: true, 10.01f), "and so is a tick that the host showed");
            hits.AddOnEnemy(7, seen: false, fromStatus: false, 10f);
            T.Check(!hits.TakeOnEnemy(7, fromStatus: false, 10.01f), "a blow without effects");
        }

        [Test]
        private static void TicksStandForTicksAndBlowsForBlows()
        {
            var hits = new ShownHits();
            hits.AddOnEnemy(7, seen: true, fromStatus: true, 10f);
            T.Check(!hits.TakeOnEnemy(7, fromStatus: false, 10.05f), "a blow in the middle of the shock");
            T.Check(!hits.TakeOnEnemy(8, fromStatus: true, 10.05f), "another enemy");
            T.Check(hits.TakeOnEnemy(7, fromStatus: true, 10.05f) && !hits.TakeOnEnemy(7, fromStatus: true, 10.05f), "the tick, once");
            hits.AddOnEnemy(7, seen: true, fromStatus: false, 11f);
            T.Check(!hits.TakeOnEnemy(7, fromStatus: true, 11f) && hits.TakeOnEnemy(7, fromStatus: false, 11f), "the blow");
        }

        // playthrough-hard 2026-12-28_06-41-42, 862.9 s: the guest's fire had touched an enemy that the host's missed, and the host's water struck it later.
        [Test]
        private static void ABlowOfOneElementDoesNotHideTheSplashOfAnother()
        {
            const int Fire = 2, Water = 6;
            var hits = new ShownHits();
            void Shown(int element) => hits.AddOnEnemy(7, seen: true, fromStatus: false, 10f, element: element);
            bool Hides(int element) => hits.TakeOnEnemy(7, false, 10.3f, out _, element);
            Shown(Fire);
            T.Check(!Hides(Water), "water is still to be shown");
            T.Check(Hides(Fire) && !Hides(Fire), "the fire, once");
            Shown(Fire);
            Shown(Water);
            T.Check(Hides(Water) && Hides(Fire), "each stands for its own, in any order");
            Shown(ShownHits.AnyElement);
            T.Check(Hides(Water), "it met a shield here, which hides what struck it");
            Shown(Fire);
            T.Check(!hits.TakeOnEnemy(7, true, 10.3f, out _, Fire), "no tick");
            T.Check(Hides(ShownHits.AnyElement), "it met a shield on the host");
        }

        [Test]
        private static void ItIsKnownWhetherABlowColouredTheBody()
        {
            var hits = new ShownHits();
            hits.AddOnEnemy(7, seen: true, fromStatus: false, 10f, flashed: false);
            hits.AddOnEnemy(7, seen: true, fromStatus: false, 10.1f, flashed: true);
            T.Check(hits.TakeOnEnemy(7, false, 10.2f, out bool first) && !first, "its armor was on here");
            T.Check(hits.TakeOnEnemy(7, false, 10.2f, out bool second) && second, "and off by the second");
            T.Check(!hits.TakeOnEnemy(7, false, 10.2f, out bool none) && !none, "no third");
        }

        // playthrough-rush, LANE4Q 2026-12-29_02-10-51, 426.1 s: the guests' last boss still had its shield, the host's had lost it.
        [Test]
        private static void ItIsKnownWhetherAShieldTookItOnOneScreenOnly()
        {
            bool Otherwise(int here, int there, bool status = false)
            {
                var hits = new ShownHits();
                hits.AddOnEnemy(7, seen: true, fromStatus: status, 10f, element: here);
                T.Check(hits.TakeOnEnemy(7, status, 10.7f, out _, out bool otherwise, there), "shown");
                return otherwise;
            }
            const int Fire = 0, Shield = ShownHits.AnyElement;
            T.Equal(true, Otherwise(Shield, Fire), "a shield here");
            T.Equal(true, Otherwise(Fire, Shield), "a shield on the host");
            T.Equal(false, Otherwise(Fire, Fire), "none");
            T.Equal(false, Otherwise(Shield, Shield), "on both");
            T.Equal(false, Otherwise(Shield, Fire, true), "a tick");
            T.Check(!new ShownHits().TakeOnEnemy(7, false, 10f, out _, out bool none, Fire) && !none, "nothing shown");
        }

        [Test]
        private static void HitsTheHostDidNotCountAreForgotten()
        {
            var hits = new ShownHits();
            hits.Add(1, "Fireball", 10f);
            T.Check(!hits.Take(1, "Fireball", 11.5f), "too late");
            hits.Add(1, "Fireball", 12f);
            hits.Clear();
            T.Check(!hits.Take(1, "Fireball", 12f), "cleared");
        }
    }
}

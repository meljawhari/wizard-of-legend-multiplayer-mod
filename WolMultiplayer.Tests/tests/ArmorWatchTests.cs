// A boss's armor on a guest (Network/ArmorWatch.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ArmorWatchTests
    {
        private static ArmorWatch Alike()
        {
            var watch = new ArmorWatch();
            T.Equal(ArmorFix.None, watch.Step(copyOff: false, hostOff: false, sameState: true, 0f, 10f), "both on");
            return watch;
        }

        // enemies-super-2: the super mage's last quick shot. The copy never dropped it.
        [Test]
        private static void ArmorThatOnlyTheHostsDropsComesOff()
        {
            var watch = Alike();
            T.Equal(ArmorFix.None, watch.Step(false, true, true, 0f, 10.1f), "the copy may do it itself in a moment");
            T.Equal(ArmorFix.None, watch.Step(false, true, true, 0f, 10f + ArmorWatch.Grace * 0.9f), "not yet");
            T.Equal(ArmorFix.Shown, watch.Step(false, true, true, 0f, 10f + ArmorWatch.Grace * 1.1f), "it does not");
            T.Equal(ArmorFix.None, watch.Step(true, true, true, 0f, 10.3f), "alike again");
        }

        [Test]
        private static void ACopyThatIsLaterGetsThatMuchLonger()
        {
            var watch = Alike();
            T.Equal(ArmorFix.None, watch.Step(false, true, true, 0.25f, 10.4f), "its state began a quarter of a second later");
            T.Equal(ArmorFix.Shown, watch.Step(false, true, true, 0.25f, 10.5f), "over");
        }

        [Test]
        private static void OnlyWhatStaysDifferentCounts()
        {
            var watch = Alike();
            for (int i = 1; i <= 10; i++)
            {
                T.Equal(ArmorFix.None, watch.Step(false, true, true, 0f, 10f + i * 0.3f - 0.15f), "a moment ahead of the copy");
                T.Equal(ArmorFix.None, watch.Step(true, true, true, 0f, 10f + i * 0.3f), "the copy did it");
            }
        }

        [Test]
        private static void AnotherStateIsNotCompared()
        {
            var watch = Alike();
            T.Equal(ArmorFix.None, watch.Step(true, false, false, 0f, 15f), "the news is about a state that has not begun here");
            T.Equal(ArmorFix.None, watch.Step(true, false, true, 0f, 15.1f), "the time counts from its beginning");
            T.Equal(ArmorFix.Shown, watch.Step(true, false, true, 0f, 15.3f), "and it stayed off");
        }

        [Test]
        private static void WhoeverJoinsSeesNoArmorBreak()
        {
            var watch = new ArmorWatch();
            T.Equal(ArmorFix.None, watch.Step(false, true, false, 0f, 5f), "no state yet");
            T.Equal(ArmorFix.Quietly, watch.Step(false, true, true, 0f, 5.1f), "it was off before");
        }

        // The game puts it on again at the very end of a state, which the host's next state cuts off here.
        [Test]
        private static void TheNextStatePutsItOnAgain()
        {
            T.Check(ArmorWatch.EndsWith(copyOff: true, hostOff: false, "Chase"), "a super lancer after its attack");
            T.Check(ArmorWatch.EndsWith(copyOff: true, hostOff: false, "Ready"), "a boss's Idle was over on the host a moment before the copy's");
            T.Check(ArmorWatch.EndsWith(copyOff: true, hostOff: false, "IceBossWaterBarrage"), "joined during an attack: the copy starts in its Idle");
            T.Check(!ArmorWatch.EndsWith(copyOff: true, hostOff: false, "Hurt"), "the stun ends it itself");
            T.Check(!ArmorWatch.EndsWith(copyOff: true, hostOff: false, "Dead"), "the host's fell in it as well");
            T.Check(!ArmorWatch.EndsWith(copyOff: true, hostOff: true, "SuperMageReposition"), "still off on the host");
            T.Check(!ArmorWatch.EndsWith(copyOff: false, hostOff: false, "Ready"), "nothing to end");
        }

        [Test]
        private static void ABlowColoursOnlyWithoutArmorOnBothScreens()
        {
            T.Check(ArmorWatch.ColoursABlow(copyOff: true, hostOff: true), "none left");
            T.Check(!ArmorWatch.ColoursABlow(copyOff: false, hostOff: true), "still to be seen here (last-boss-3 2026-12-28_04-09-56, 67.4 s)");
            T.Check(!ArmorWatch.ColoursABlow(copyOff: true, hostOff: false), "closed again on the host (last-boss-3, 73.9 s)");
        }

        // attack-meets 2026-12-28_07-43-09, 261.0 s: a super lancer died in its last swing, and only the guest saw its armor break.
        [Test]
        private static void ACopyOfADeadOneKeepsTheArmorThatTheHostsHad()
        {
            T.Check(ArmorWatch.StaysOn(hostOff: false, fellUntold: false), "it died in its armor");
            T.Check(!ArmorWatch.StaysOn(hostOff: true, fellUntold: false), "it was off, and falls here a moment later");
            T.Check(!ArmorWatch.StaysOn(hostOff: false, fellUntold: true), "it fell right before the death");
        }

        // enemies-super-1 2026-12-28_03-42-34, 93.3 s: a super rogue had healed itself and had no outline on both guests.
        [Test]
        private static void AnAttackThatEndsItsOutlineGetsTheArmorAfterwards()
        {
            // A blow stuns it only without armor (ground-aims 2026-12-29_01-48-12, 178.9 s: broke 0.2 s into the stun).
            T.Check(ArmorWatch.BreaksBefore(copyOff: false, hostOff: true, "Hurt"), "the copy had not come to where its own breaks");
            T.Check(ArmorWatch.BreaksBefore(copyOff: false, hostOff: true, "Frozen"), "frozen just as well");
            T.Check(!ArmorWatch.BreaksBefore(copyOff: true, hostOff: true, "Hurt"), "it is seen to break once");
            T.Check(!ArmorWatch.BreaksBefore(copyOff: false, hostOff: false, "Hurt"), "a super rogue puts it on again as it is stunned");
            T.Check(!ArmorWatch.BreaksBefore(copyOff: false, hostOff: true, "Attack"), "in an attack it breaks when the copy comes to it");
            T.Check(!ArmorWatch.BreaksBefore(copyOff: false, hostOff: true, "Dead"), "its death says so itself");

            // The last minion of a super summoner falls while his armor is off.
            T.Check(ArmorWatch.BreaksAgain(copyOff: true, told: true, "Hurt"), "it breaks once more, and the host says so");
            T.Check(!ArmorWatch.BreaksAgain(copyOff: true, told: false, "Hurt"), "a blow alone breaks nothing");
            T.Check(!ArmorWatch.BreaksAgain(copyOff: false, told: true, "Hurt"), "one that has it on still breaks it once: BreaksBefore");
            T.Check(!ArmorWatch.BreaksAgain(copyOff: true, told: true, "Dead"), "its death says so itself");
            T.Check(ArmorWatch.GoesOnAfter(endsOutline: true, hostOff: false, "Chase"), "a super rogue has healed itself");
            T.Check(!ArmorWatch.GoesOnAfter(endsOutline: false, hostOff: false, "Chase"), "any other attack: the armor goes on before the change");
            T.Check(!ArmorWatch.GoesOnAfter(endsOutline: true, hostOff: true, "Attack"), "the next attack has dropped it already");
            T.Check(!ArmorWatch.GoesOnAfter(endsOutline: true, hostOff: false, "Hurt"), "a stun");
            T.Check(!ArmorWatch.GoesOnAfter(endsOutline: true, hostOff: false, "Dead"), "a death");
        }
    }
}

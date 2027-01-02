// Which forms of an arcana may hit nothing in spells-*.
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class SpellSweepTests
    {
        [Test]
        private static void OnlyANamedFormMayHitNothing()
        {
            T.Equal("", SpellSweepPlan.WhyNoDamage("UseThunderDrop", "normal", false), "a jump that lands beside its target");
            T.Equal("", SpellSweepPlan.WhyNoDamage("Berserk", "empowered", false), "only its normal form is harmless");
            T.Check(SpellSweepPlan.WhyNoDamage("Berserk", "normal", true) != "", "the normal one");
            T.Check(SpellSweepPlan.ByChance("SummonMeteorStrike", "normal") && !SpellSweepPlan.ByChance("SummonMeteorStrike", "empowered"), "one of its forms has to hit");
            T.Equal("", SpellSweepPlan.WhyNoDamage("SummonMeteorStrike", "empowered", false), "this one");
            T.Check(SpellSweepPlan.WhyNoDamage("UseMagSphere", "empowered", false) != "", "every form");
            T.Equal("", SpellSweepPlan.WhyNoDamage("VinePullDash", "normal", false), "an enemy is there");
            T.Check(SpellSweepPlan.WhyNoDamage("VinePullDash", "normal", true) != "", "no enemy in versus");
        }

        [Test]
        private static void AJumpHasItsTargetWhereItLands()
        {
            foreach (string jump in new[] { "UseThunderDrop", "UseChaosDrop", "UseEarthJump", "SummonShark" })
                T.Check(SpellSweepPlan.LandsAt(jump) > 4f && SpellSweepPlan.WhyNoDamage(jump, "normal", false) == "", jump);
            T.Check(SpellSweepPlan.LandsAt("Fireball") == null, "a shot flies there");
        }

        [Test]
        private static void WhoeverADashLeftBehindStrikesStandsWhereItBegan()
        {
            T.Check(SpellSweepPlan.StrikesWhereItBegan("IceDash", "normal"), "its likeness bursts there after 1.5 s");
            T.Check(!SpellSweepPlan.StrikesWhereItBegan("IceDash", "empowered"), "the second one stands where it ends");
            T.Check(!SpellSweepPlan.StrikesWhereItBegan("ChainedDash", "normal"), "this one needs its target beside the wizard");
            T.Equal("", SpellSweepPlan.WhyNoDamage("IceDash", "normal", true), "it has to hit");
        }

        // The step put the wizards back in the 26 ms between the two ends of a Magnetic Sphere.
        [Test]
        private static void AStepRestsUntilNothingGoesWithItsWizardAnyMore()
        {
            foreach (string id in new[] { "UseMagSphere", "UseVoltSplinter", "UseElectricAura", "UseAeroRing", "FlameShieldDash", "UseFrostSurf" })
                T.Check(SpellSweepPlan.FollowsItsWizard(id).Length == 1 && SpellSweepPlan.RestSec("", id) > 10f, id + ": its thing outlasts the cast, a splinter by ten seconds");
            T.Equal(0, SpellSweepPlan.FollowsItsWizard("ShootFireball").Length, "a shot flies on by itself");
            T.Check(SpellSweepPlan.RestSec("ShootFireball", "") < 5f, "others do not wait so long");
        }

        // Put back in its last second, the shield of an upgraded Aqua Blitz went along with its wizard.
        [Test]
        private static void AStepRestsUntilTheShieldOfAnAquaBlitzIsGone()
        {
            T.Equal("WaterBlast", string.Join(" ", SpellSweepPlan.FollowsItsWizard("UseAquaBlitz")), "it dissolves for a second after the cast");
            T.Equal(0, SpellSweepPlan.FollowsItsWizard("UseWaterBlast").Length, "the blasts of this one stand where they came up");
        }

        // spells-versus-fire-host+fps120 2027-01-02_08-07-50: put back while its fuse burned, the bomb on the other wizard went along.
        [Test]
        private static void AStepRestsUntilWhatGoesWithWhomItHitIsGone()
        {
            T.Equal("FireBomb", string.Join(" ", SpellSweepPlan.FollowsItsWizard("UseExplosiveCharge")), "a bomb on whom a dash hit");
            T.Equal("IonSpike", string.Join(" ", SpellSweepPlan.FollowsItsWizard("UseIonSpike")), "a spike that a hit calls");
            string[] noted = SpellSweepPlan.LookedForBy("spells-versus-fire-host");
            T.Check(System.Array.IndexOf(noted, "FireBomb") >= 0 && System.Array.IndexOf(noted, "IonSpike") >= 0, "noted before the test begins");
        }

        // spells-chaos 2027-01-02_07-09-17, 148.2 s: a Chaos Ward at (-3.25, 38) threw at (1.43, 37.9), and wizard 1 was put three units to the right meanwhile.
        [Test]
        private static void AThrownThingOnItsOwnLineDidNotGoAlong()
        {
            T.Check(OwnFlight.IsTheSameThrow(-3.25f, 38f, 1.43f, 37.9f, -3.25f, 38f, 1.43f, 37.9f), "nobody threw it anew");
            T.Check(OwnFlight.IsThere(1.43f, 37.9f, 1.43f, 37.9f), "it came down where it was thrown");
            T.Check(OwnFlight.IsThere(0.96f, 37.91f, 1.43f, 37.9f), "one step behind its line");
            // Taken along by the 1.6 units from which on a wizard counts as put back, or more.
            T.Check(!OwnFlight.IsThere(1.43f + 1.6f, 37.9f, 1.43f, 37.9f), "taken along, it is off its line");
            T.Check(!OwnFlight.IsThere(-1.4f + 3.2f, 38.2f, -1.4f, 37.96f), "the same in the middle of its flight");
            T.Check(!OwnFlight.IsTheSameThrow(-3.25f, 38f, 1.43f, 37.9f, -0.05f, 38.2f, 4.63f, 38.1f), "its line was moved with the wizard");
            T.Check(!OwnFlight.IsTheSameThrow(-3.25f, 38f, 1.43f, 37.9f, -3.25f, 38f, 4.63f, 38.1f), "it was given another place to come down");
        }

        // Whatever a step asks for ten times a second, as the wizards have just become free, is noted before the test begins.
        [Test]
        private static void TheSweepsNoteAllThatTheyLookFor()
        {
            string[] noted = SpellSweepPlan.LookedForBy("spells-versus-water-host");
            foreach (string kind in SpellSweepPlan.Hunters) T.Check(System.Array.IndexOf(noted, kind) >= 0, kind);
            foreach (string id in new[] { "UseMagSphere", "UseAquaBlitz", "UseFrostSurf", "UseWhirlingAxe" })
                foreach (string kind in SpellSweepPlan.FollowsItsWizard(id)) T.Check(System.Array.IndexOf(noted, kind) >= 0, kind);
            T.Check(System.Array.IndexOf(noted, SpellSweepPlan.FadingPoison) >= 0, "the cloud of a poison");
            T.Equal(0, SpellSweepPlan.LookedForBy("versus-match").Length, "other tests do not pay for it");
        }

        // The last ring of homing missiles set off as the targets had just been put back, and flew 39 degrees another way on the guest.
        [Test]
        private static void AStepRestsUntilNothingHuntsItsTargetsAnyMore()
        {
            foreach (string kind in new[] { "HomingMissile", "FlameSeeker", "WindFalcon", "PhantomKnight", "MagmaBomb" }) T.Check(System.Array.IndexOf(SpellSweepPlan.Hunters, kind) >= 0, kind);
            foreach (string kind in new[] { "FireMinion", "ChaosWard", "Fireball" }) T.Check(System.Array.IndexOf(SpellSweepPlan.Hunters, kind) < 0, kind + " lives long, or hunts nobody");
        }

        // An older word of the host's took the charges away for 0.18 s, and the press fell into them.
        [Test]
        private static void NobodyPressesBeforeTheChargesAreThere()
        {
            T.Check(!SpellSweepPlan.MayPress(0, 3, 0.1f), "none yet");
            T.Check(!SpellSweepPlan.MayPress(2, 3, 0.1f), "not all yet");
            T.Check(SpellSweepPlan.MayPress(3, 3, 0f), "all there");
            T.Check(SpellSweepPlan.MayPress(0, 3, 1.1f), "charges that never come must show as a fault");
        }

        // The least distance at which a kept run saw them hit for sure.
        [Test]
        private static void OneThatPassesOverWhoStandsNearHasItsTargetFurtherOn()
        {
            T.Check(SpellSweepPlan.LandsAt("UseShockSpear") >= 1.1f, "Shock Spear");
            T.Check(SpellSweepPlan.LandsAt("UseWaterBlast") >= 1.5f, "Water Blast");
            T.Check(SpellSweepPlan.LandsAt("FrostWingDash") > 4f && SpellSweepPlan.LandsAt("FrostWingDash") < 5f, "Frost Wing Dash: between the edge of the fan and the end of the dash");
        }
    }
}

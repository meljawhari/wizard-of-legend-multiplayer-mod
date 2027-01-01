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

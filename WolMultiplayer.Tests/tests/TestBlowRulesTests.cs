// AutoTest/TestBlowRules.cs
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class TestBlowRulesTests
    {
        private const string Scenario = "WolMultiplayer.AutoTest.ParryProof";

        // parry-versus 2026-12-29_09-23-07, 16.1 s: the blow left out whom it struck.
        [Test]
        private static void ABlowOfAScenarioIsATests()
        {
            T.Check(TestBlowRules.DealtByATest(new[] { "WolMultiplayer.AutoTest.TestBlows", null, Scenario, "WolMultiplayer.Plugin" }), "dealt by hand, through the patched method");
            T.Check(TestBlowRules.DealtByATest(new[] { null, "WolMultiplayer.AutoTest.CaughtProof+<>c__DisplayClass3_0" }), "from inside a lambda");
        }

        // leap-strike 2026-12-30_09-31-43: a blow met a lancer that was gone, and the exception did not say which test had dealt it.
        [Test]
        private static void TheTestThatDealtItIsNamedWithItsStep()
        {
            const string Step = "LeapStrikeProof+<TryLancer>c__Iterator5";
            T.Check(TestBlowRules.Dealer(new[] { "WolMultiplayer.AutoTest.TestBlows", null, "Health", "WolMultiplayer.AutoTest." + Step, "WolMultiplayer.AutoTest.AutoTestRunner" }) == Step, "the nearest one that is a test");
            T.Check(TestBlowRules.Dealer(new[] { null, "Attack", Scenario }) == "", "the game's own names no test");
        }

        // There the lack would be a fault of ours, and has to show.
        [Test]
        private static void ABlowOfTheGameOrOfTheModIsNot()
        {
            T.Check(!TestBlowRules.DealtByATest(new[] { null, "WolMultiplayer.WizardHitSync", Scenario }), "the mod's, though a scenario runs around it");
            T.Check(!TestBlowRules.DealtByATest(new[] { null, "Attack", Scenario }), "the game's, set off by a scenario");
            T.Check(!TestBlowRules.DealtByATest(new string?[] { null, null }), "nobody known");
        }
    }
}

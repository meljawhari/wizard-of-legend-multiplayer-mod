using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class SpikeTurnedPlanTests
    {
        // Its first rehearsal (2026-12-30_22-00-58) judged nothing: no strike was turned.
        [Test]
        private static void EveryStrikeIsTurnedHalfOfThemToASide()
        {
            SpikeTurnedPlan.Turned(SpikeTurnedPlan.StrikesEach, out int toSide, out int fromSide);
            T.Equal(8, toSide, "to a side");
            T.Equal(8, fromSide, "away from one");
            SpikeTurnedPlan.Turned(2 * SpikeTurnedPlan.Enough, out toSide, out fromSide);
            T.Check(toSide >= SpikeTurnedPlan.Enough && fromSide >= SpikeTurnedPlan.Enough, "enough even if most strikes are lost");
        }
    }
}

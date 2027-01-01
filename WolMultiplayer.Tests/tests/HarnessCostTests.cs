using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class HarnessCostTests
    {
        [Test]
        private static void APartThatCostsTooMuchNamesItselfOnce()
        {
            var cost = new HarnessCost(1);
            T.Check(cost.Look(1) == null, "nothing yet");
            cost.Took("step hub", 400);
            T.Check(cost.Look(11) == null, "40 ms a second is as it should be");
            for (int window = 2; window <= 3; window++)
            {
                cost.Took("step air-boss", 3000);
                cost.Took("lead or follow", 100);
                string? said = cost.Look(1 + 10 * window);
                if (window == 2) T.Check(said != null && said.Contains("310") && said.Contains("step air-boss"), $"says which: {said}");
                else T.Check(said == null, $"and not again: {said}");
            }
            T.Check(cost.Worst.Contains("310"), cost.Worst);
        }
    }
}

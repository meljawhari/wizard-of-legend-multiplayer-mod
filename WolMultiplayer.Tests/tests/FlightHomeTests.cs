using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // The flight back out of a pit, on a guest, as the host puts that wizard somewhere else (last-shots-3 2026-12-30_10-36-59, 271.4 s).
    internal static class FlightHomeTests
    {
        [Test]
        private static void AFlightThatIsOverOnTheHostEndsBeforeTheMove()
        {
            T.Check(FlightHome.EndsAtOnce(true, true, false, false, false), "its portal opens where it was going to, not where the wizard is put");
        }

        [Test]
        private static void EveryOtherFlightGoesOn()
        {
            T.Check(!FlightHome.EndsAtOnce(true, false, false, false, false), "the host did not move it: this screen is only a little later");
            T.Check(!FlightHome.EndsAtOnce(true, true, true, false, false), "the host's still falls");
            T.Check(!FlightHome.EndsAtOnce(true, true, false, true, false), "the host's still flies");
            T.Check(!FlightHome.EndsAtOnce(true, true, false, false, true), "the host's is dead");
            T.Check(!FlightHome.EndsAtOnce(false, true, false, false, false), "it does not fly");
        }
    }
}

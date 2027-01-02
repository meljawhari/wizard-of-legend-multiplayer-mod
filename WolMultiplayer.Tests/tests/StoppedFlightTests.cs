// A leap that a blow cut, and whose wizard stands still on the host (Network/StoppedFlight.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StoppedFlightTests
    {
        private const float News = 1f / 60f, Far = 5f;

        // moments-4 2027-01-01_04-56-32, 230.8 s: the knight held the host's wizard for 0.2 s of its stun.
        [Test]
        private static void OneThatIsHeldFliesNoFurther()
        {
            var flight = new StoppedFlight();
            bool over = false;
            int news = 0;
            while (!over && news < 12) over = flight.Hear(true, Far, true, 5f + News * news++);
            T.Check(over, "the host's stood for 0.2 s");
            T.Check(news >= 3, "not by one or two places that are the same");
        }

        [Test]
        private static void OneThatFliesOnDoesSoHere()
        {
            var flight = new StoppedFlight();
            for (int i = 0; i < 60; i++) T.Check(!flight.Hear(true, Far, i % 2 == 0, 5f + News * i), "the host's moves");
        }

        [Test]
        private static void SlowMotionAndAPauseHoldNobody()
        {
            var flight = new StoppedFlight();
            for (int i = 0; i < 20; i++) T.Check(!flight.Hear(true, Far, true, 5f + 0.05f * News * i), "a twentieth of the speed");
            for (int i = 0; i < 600; i++) T.Check(!flight.Hear(true, Far, true, 5.02f), "a pause");
        }

        [Test]
        private static void ALeapOfItsOwnIsNotEnded()
        {
            var flight = new StoppedFlight();
            for (int i = 0; i < 60; i++) T.Check(!flight.Hear(false, Far, true, 5f + News * i), "nobody was hit: the host's has yet to leap");
        }

        // moments-versus 2027-01-02_12-46-22, 76.7 s: a Water Slam rises on the spot for 0.875 s, and holds its wizard there after the blow, on the host and here.
        [Test]
        private static void ALeapOnTheSpotHoldsItsOwnWizard()
        {
            var flight = new StoppedFlight();
            for (int i = 0; i < 60; i++) T.Check(!flight.Hear(true, 0f, true, 5f + News * i), "it goes nowhere: nothing holds the host's but its own leap");
        }
    }
}

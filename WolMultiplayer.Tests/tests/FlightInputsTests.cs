// A flight that is not compared with the host's: what the host says a round trip later is still about it.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FlightInputsTests
    {
        [Test]
        private static void NewsAboutTheFlightIsLeftOutAlsoAfterTheLanding()
        {
            foreach (ushort start in new ushort[] { 500, 65530 })
            {
                ushort At(int inputs) => (ushort)(start + inputs);
                var flight = new FlightInputs();
                T.Check(!flight.Covers(false, At(0), At(-12)), "it stands");
                T.Check(flight.Covers(true, At(5), At(-7)), "it flies");
                T.Check(flight.Covers(true, At(20), At(8)), "still");
                T.Check(flight.Covers(false, At(21), At(9)), "landed, and the news is from the flight");
                T.Check(flight.Covers(false, At(32), At(20)), "its last input");
                T.Check(!flight.Covers(false, At(33), At(21)), "from after the landing: compared again");
                T.Check(!flight.Covers(false, At(34), At(20)), "and it stays so");
                flight.Covers(true, At(40), At(28));
                T.Check(!flight.Covers(false, At(41), At(40 - 600)), "another count");
                flight.Covers(true, At(50), At(38));
                flight.Clear();
                T.Check(!flight.Covers(false, At(51), At(39)), "a new wizard");
            }
        }
    }
}

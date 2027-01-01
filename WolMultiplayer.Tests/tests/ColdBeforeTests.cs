// A refused cast gives its own cooldown back, and not that of the cast before it.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ColdBeforeTests
    {
        // moments-random 2026-12-29_00-15-02: cast at 108.48, again as the signature at 108.92, refused; the host's waited 2.4 s more.
        [Test]
        private static void ARefusedSignatureLeavesTheCooldownBeforeIt()
        {
            var cold = new ColdBefore();
            cold.Begins(3672, 0f, 108.48f);
            T.Check(cold.Rest(108.5f) == 0f, "nothing is left");
            cold.Begins(3694, 4.5f, 108.92f);
            T.Check(cold.Rest(110.92f) > 2.49f && cold.Rest(110.92f) < 2.51f, "it must be set or kept");
            T.Check(cold.Rest(114f) == 0f, "nothing is left");
        }

        [Test]
        private static void ACastThatRepeatsCountsFromItsFirst()
        {
            var cold = new ColdBefore();
            cold.Begins(7, 0f, 10f);
            cold.Begins(7, 5f, 10.5f); // its own cooldown by then
            T.Check(cold.Rest(10.6f) == 0f, "nothing is left");
        }

        [Test]
        private static void TheClockIsSetOnlyWhereItIsWrong()
        {
            T.Check(!ColdBefore.Differs(0f, 0f), "it is right");
            T.Check(ColdBefore.Differs(5f, 0f), "it must be set or kept");
            T.Check(ColdBefore.Differs(0f, 2f), "it must be set or kept");
            T.Check(ColdBefore.Differs(5f, 2f), "it must be set or kept");
            T.Check(!ColdBefore.Differs(2.02f, 2f), "it is right");
        }
    }
}

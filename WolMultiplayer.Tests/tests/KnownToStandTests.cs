using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class KnownToStandTests
    {
        [Test]
        private static void TheHostKnowsItOnlyAfterTheNextInput()
        {
            foreach (ushort first in new ushort[] { 100, 65530 }) // the numbers come round
            {
                ushort After(int inputs) => unchecked((ushort)(first + inputs));
                var own = new KnownToStand();
                own.Look(false, first, After(-6));
                T.Check(!own.Is, "it walks");
                own.Look(true, first, After(-6));
                own.Look(true, After(6), first);
                T.Check(!own.Is, "the host has done the last step, and not what came after it");
                own.Look(true, After(7), After(1));
                T.Check(own.Is, "the host has done an input of the stand");
                own.Look(true, After(40000), After(39994));
                T.Check(own.Is, "after eleven minutes too");
                own.Look(false, After(40001), After(39995));
                T.Check(!own.Is, "a step or a cast of its player's ends it at once");
                own.Look(true, After(40010), After(40004));
                T.Check(!own.Is, "and it counts anew");
            }
        }
    }
}

using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FreezeOwnerTests
    {
        [Test]
        private static void OnlyTheSlowMotionOfTheRefusedSignatureEnds()
        {
            var owner = new FreezeOwner();
            T.Check(!owner.Refused(1, 2, 50, 0f), "none runs");
            owner.Began(1, 2, 50, 10f);
            T.Check(!owner.Refused(0, 2, 50, 10.1f), "another wizard's press");
            T.Check(!owner.Refused(1, 1, 50, 10.1f), "another arcana");
            T.Check(!owner.Refused(1, 2, 40, 10.1f), "an earlier press");
            T.Check(owner.Refused(1, 2, 50, 10.2f), "its own");
            T.Check(!owner.Refused(1, 2, 50, 10.2f), "once");
            owner.Began(1, 2, 60, 20f);
            owner.Other();
            T.Check(!owner.Refused(1, 2, 60, 20.1f), "a parry's runs now");
            owner.Began(1, 2, 70, 30f);
            T.Check(!owner.Refused(1, 2, 70, 32f), "long over");
        }
    }
}

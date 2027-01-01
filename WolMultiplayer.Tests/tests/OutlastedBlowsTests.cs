// A blow that a signature outlasted may stun only for that very cast.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OutlastedBlowsTests
    {
        private const int Slot = 1, Signature = 2, Other = 3;
        private const ushort Press = 65535;

        private static OutlastedBlows<string> Kept()
        {
            var all = new OutlastedBlows<string>(4);
            all.Keep(Slot, "blow", Signature, Press);
            return all;
        }

        [Test]
        private static void ItStunsWhenTheHostRefusesThatCast()
        {
            var all = Kept();
            all.Hear(Slot, -1, Signature, Press); // still casting here, not there
            T.Check(all.Refused(2, Signature, Press) == null, "another wizard");
            T.Equal("blow", all.Refused(Slot, Signature, Press), "the refused signature");
            T.Check(all.Refused(Slot, Signature, Press) == null, "only once");
        }

        [Test]
        private static void AStunThatTheSignatureEndedGoesOnWhenItIsRefused()
        {
            var all = new OutlastedBlows<string>(4);
            all.SignatureBegins(Slot, Signature, Press, 10f);
            T.Check(!all.Holds(Slot), "no blow before it");
            all.Stuns(Slot, "blow", 10f, 0.4f);
            all.SignatureBegins(Slot, Signature, Press, 10.1f);
            T.Equal("blow", all.Refused(Slot, Signature, Press), "the refused signature");
            T.Check(System.Math.Abs(all.LeftOf(Slot, "blow", 10.1f) - 0.75f) < 0.001f, "three quarters are left");
            T.Check(all.LeftOf(Slot, "blow", 10.5f) == 0f, "nothing is left");
            T.Check(all.LeftOf(Slot, "one that never stunned here", 10.5f) == 1f, "all of it");
            all.SignatureBegins(Slot, Signature, Press, 10.45f);
            T.Check(!all.Holds(Slot), "the stun was over");
            all.ForgetWizard(Slot);
            all.SignatureBegins(Slot, Signature, Press, 10.1f);
            T.Check(!all.Holds(Slot), "another wizard");
        }

        // The review of 535, M1: the host made the signature, and the next refused cast ended in the old stun.
        [Test]
        private static void NoOtherRefusedCastGetsTheOldStun()
        {
            T.Check(Kept().Refused(Slot, Other, 4) == null, "another arcana, though no news came between");
            T.Check(Kept().Refused(Slot, Signature, 4) == null, "the same arcana with a later press");

            var all = Kept();
            all.Hear(Slot, Signature, Signature, Press);
            T.Check(!all.Holds(Slot), "the host made the cast");
            all = Kept();
            all.Hear(Slot, -1, -1, 0);
            T.Check(!all.Holds(Slot), "the cast is over here");
            all = Kept();
            all.Hear(Slot, -1, Signature, 4);
            T.Check(!all.Holds(Slot), "the same arcana again");
            all = Kept();
            all.Hear(2, Signature, -1, 0);
            T.Check(all.Holds(Slot), "news of another wizard");
            all.Forget(Slot);
            T.Check(!all.Holds(Slot), "another wizard in the slot");
            all = Kept();
            all.Clear();
            T.Check(!all.Holds(Slot), "another floor, or the end of the session");
        }
    }
}

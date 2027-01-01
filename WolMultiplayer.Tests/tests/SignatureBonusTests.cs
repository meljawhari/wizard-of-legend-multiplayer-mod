// Network/SignatureBonus.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SignatureBonusTests
    {
        [Test]
        private static void TheHostCountsOnceNoUseCanBeOnItsWay()
        {
            T.Check(SignatureBonus.HostCounts(0.03f, 0.02f, 1.5f, 0f), "a refused use goes");
            T.Check(SignatureBonus.HostCounts(0.02f, 0.03f, 1.5f, 0f), "a missed use comes");
            T.Check(!SignatureBonus.HostCounts(0.03f, 0.02f, 0.2f, 0f), "the host may not have this use yet");
            T.Check(!SignatureBonus.HostCounts(0.03f, 0.0299999f, 1.5f, 0f), "only rounded otherwise");
            T.Check(!SignatureBonus.HostCounts(0f, 0.15f, 1.5f, 5f), "said in the run before this one");
        }

        [Test]
        private static void RefusesWhatTheRelicCannotCollect()
        {
            byte[] Of(byte slot, float bonus, byte relic = SignatureBonus.Signature) => new SignatureBonus { Slot = slot, Relic = relic, Bonus = bonus }.Write();
            T.Equal(0.5f, SignatureBonus.Read(Of(3, 0.5f)).Bonus, "the most");
            float dashes = 0f;
            for (int i = 0; i < 3; i++) dashes = System.Math.Min(dashes + 0.05f, 0.15f); // as the game adds them up
            T.Equal(dashes, SignatureBonus.Read(Of(3, dashes, SignatureBonus.Dashes)).Bonus, "the most of the dashes");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(1, 0.2f, SignatureBonus.Dashes)), "four dashes");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(1, 0.1f, 2)), "a relic that does not count");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(4, 0.1f)), "slot 4");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(1, 0.6f)), "more than the game allows");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(1, -0.1f)), "below zero");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(Of(1, float.NaN)), "not a number");
            T.Throws<EndOfStreamException>(() => SignatureBonus.Read(new byte[] { 1, 0, 0, 0 }), "cut off");
            T.Throws<InvalidDataException>(() => SignatureBonus.Read(new byte[7]), "too long");
        }
    }
}

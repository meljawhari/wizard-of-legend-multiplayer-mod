// Network/HitCountWire.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HitCountTests
    {
        [Test]
        private static void OnlyWhatTheGameWouldSayIsShown()
        {
            byte[] Of(byte what, ushort blows) => new HitCount { What = what, Blows = blows }.Write();
            T.Equal((ushort)300, HitCount.Read(Of(HitCount.GoesOn, 300)).Blows, "a long row");
            T.Equal((ushort)3, HitCount.Read(Of(HitCount.BrokeFree, 3)).Blows, "the third enemy breaks free: no number of blows");
            T.Throws<InvalidDataException>(() => HitCount.Read(Of(HitCount.Over, 4)), "the game does not speak of four");
            T.Throws<InvalidDataException>(() => HitCount.Read(Of(5, 5)), "a kind that is not there");
            T.Equal((ushort)50, HitCount.Read(Of(HitCount.AllYours, 50)).Blows, "fifty of the row were this player's");
            T.Throws<InvalidDataException>(() => HitCount.Read(Of(HitCount.AllYours, 49)), "49 are no achievement");
            T.Throws<InvalidDataException>(() => HitCount.Read(new byte[] { 0, 5, 0, 0 }), "too long");
            T.Throws<EndOfStreamException>(() => HitCount.Read(new byte[] { 0, 5 }), "cut off");
        }

        [Test]
        private static void TheBlowsOfARowAreCountedForEachWizard()
        {
            var row = new BlowsOfEach(4);
            row.Struck(true, 1, 1);
            for (int i = 2; i <= 60; i++) row.Struck(false, i, i % 6 == 0 ? 0 : 1);
            T.Check(row.Of(0) == 10 && row.Of(1) == 50 && row.Of(2) == 0, "sixty blows, fifty of them one wizard's");
            row.Struck(false, 60, 1);
            T.Equal(50, row.Of(1), "what burns or poisons does not count, as in the game");
            row.Struck(false, 61, -1);
            row.Struck(false, 62, 4);
            T.Equal(60, row.Of(0) + row.Of(1) + row.Of(2) + row.Of(3), "nobody's blow is nobody's");
            row.Struck(true, 1, 2);
            T.Check(row.Of(1) == 0 && row.Of(2) == 1, "the next stun begins anew");
        }

        // Without FlinchRow one message of the host was enough.
        [Test]
        private static void TheHostsWordAloneIsNoAchievement()
        {
            var row = new FlinchRow();
            T.Check(!row.Bears(50, 0f), "nobody was struck here");
            float now = 10f;
            for (int i = 0; i < 12; i++) row.Flinched(now += 0.3f);
            T.Check(!row.Bears(50, now), "12 flinches are no 50 blows");
            row.Flinched(now += 0.3f);
            T.Check(row.Bears(50, now + 2f), "13 can be, and the stun goes on for a while after the last");
            T.Check(!row.Bears(50, now + FlinchRow.BreakSec + 0.1f), "long over");
            row.Flinched(now + FlinchRow.BreakSec + 0.1f);
            T.Check(!row.Bears(50, now + FlinchRow.BreakSec + 0.1f), "a new row begins at one");
        }
    }
}

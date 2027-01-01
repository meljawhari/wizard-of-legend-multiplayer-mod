using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AimReadTests
    {
        [Test]
        private static void TheWordComesThroughAsSent()
        {
            var aim = new AimRead { Slot = 3, Kind = AimReadWire.Jump, Nth = 2, X = -0.6f, Y = 0.8f, Reach = 2.5f };
            T.Equal(aim, AimReadWire.Read(AimReadWire.Write(aim)), "as sent");
            var wrong = aim;
            wrong.Slot = 4;
            T.Throws<InvalidDataException>(() => AimReadWire.Read(AimReadWire.Write(wrong)), "no such slot");
            wrong = aim;
            wrong.Kind = 2;
            T.Throws<InvalidDataException>(() => AimReadWire.Read(AimReadWire.Write(wrong)), "no such kind");
            T.Throws<InvalidDataException>(() => AimReadWire.Read(AimReadWire.Write(aim).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void TheWordAndTheMomentMeetInEitherOrder()
        {
            var word = new AimRead { Nth = 1, X = 1f };
            var meet = new AimMeeting();
            T.Check(!meet.Told(word, 10f, 0.15f), "nothing here yet");
            T.Check(meet.Comes(1, 10.5f, 1f, out var got) && got.X == 1f, "the word was here first");
            T.Check(!meet.Comes(1, 10.6f, 1f, out _), "a word is for one moment");
            T.Check(meet.Told(word, 10.7f, 0.15f), "the moment has just passed");
            T.Check(!meet.Told(word, 10.8f, 0.15f), "and is put right once");

            meet = new AimMeeting();
            T.Check(!meet.Comes(1, 10f, 1f, out _), "no word yet");
            T.Check(!meet.Told(word, 10.5f, 0.15f), "too long after it");

            meet = new AimMeeting();
            meet.Told(word, 10f, 0.15f);
            T.Check(!meet.Comes(1, 12f, 1f, out _), "a word of an earlier cast");

            meet = new AimMeeting();
            meet.Told(word, 10f, 0.15f);
            T.Check(!meet.Comes(2, 10.1f, 1f, out _), "a word of another leap");
        }
    }
}

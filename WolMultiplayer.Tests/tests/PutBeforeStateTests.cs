using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // A clone that the host's super rogue puts elsewhere must leap there on a guest, however the message falls.
    internal static class PutBeforeStateTests
    {
        private const byte Walks = 4, Lunges = 5;

        [Test]
        private static void ThePlaceGoesOutWithTheStateThatPutItThere()
        {
            var put = default(PutBeforeState);
            T.Check(!put.IsAhead(Walks, 1f, out _, out _), "nothing was put");
            put.Put(-2.4f, -3.9f, Walks, 1f);
            T.Check(put.IsAhead(Walks, 1f, out float x, out float y) && x == -2.4f && y == -3.9f, "a message in the same frame tells of the old place");
            T.Check(put.IsAhead(Walks, 1.02f, out _, out _), "and one in the next");
            T.Check(!put.IsAhead(Lunges, 1.02f, out _, out _), "the lunge has begun");
            T.Check(!put.IsAhead(Walks, 1.03f, out _, out _), "over is over");
        }

        [Test]
        private static void AStateThatNeverComesHoldsNothingForLong()
        {
            var put = default(PutBeforeState);
            put.Put(0f, 0f, Walks, 1f);
            T.Check(!put.IsAhead(Walks, 1f + PutBeforeState.LongestSec, out _, out _), "it stands where it stands");
        }

        [Test]
        private static void PutTwiceItComesFromTheFirstPlace()
        {
            var put = default(PutBeforeState);
            put.Put(1f, 2f, Walks, 1f);
            put.Put(8f, 9f, Walks, 1f);
            T.Check(put.IsAhead(Walks, 1f, out float x, out float y) && x == 1f && y == 2f, "guests never heard of the second");
            put.Put(3f, 4f, Lunges, 1.1f);
            T.Check(put.IsAhead(Lunges, 1.1f, out x, out y) && x == 3f && y == 4f, "a later one counts anew");
        }

        // enemies-earth 2026-12-29_18-11-18, 91.4 s: the summoner stood at (267.98, -278.52), its minion's sound came from (270.09, -278.00) on the host.
        [Test]
        private static void AMinionThatGoesHomeIsToldOfWhereItWillStand()
        {
            var home = default(NextStepPlace);
            T.Check(!home.IsToCome(0f, out _, out _), "it never went home");
            home.Roll(270.09f, -278f, 91.38f);
            T.Check(home.IsToCome(91.38f, out float x, out float y) && x == 270.09f && y == -278f, "a message before the next step of the physics");
            T.Check(home.IsToCome(91.38f, out _, out _), "and a second one, to another guest");
            T.Check(!home.IsToCome(91.4f, out _, out _), "then its body stands there");
            T.Check(!home.IsToCome(91.38f, out _, out _), "over is over");
        }
    }
}

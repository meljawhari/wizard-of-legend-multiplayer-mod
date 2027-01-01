// Network/MissileEnd.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MissileEndTests
    {
        private const float Patience = 0.25f;

        // moments-random-versus 2026-12-30_11-42-09, 329.7 s: a friend's, and the wizard stood 7.0 units away on both guests.
        [Test]
        private static void AFriendsSetsOffOnlyAtTheHostsWord()
        {
            T.Check(!MissileEnd.MaySetOff(false, false, 6.98f, 7f), "just in reach here, and not on the host");
            T.Check(!MissileEnd.MaySetOff(false, false, 1f, 7f), "close by: the word is as quick as its own clock");
            T.Check(MissileEnd.MaySetOff(false, true, 6.98f, 7f), "the host's has set off");
        }

        [Test]
        private static void TheOwnOneGoesAtOnceForSomebodyWellInReach()
        {
            T.Check(MissileEnd.MaySetOff(true, false, 5f, 7f), "well in reach");
            T.Check(!MissileEnd.MaySetOff(true, false, 6f, 7f), "at the edge the host decides");
            T.Check(MissileEnd.MaySetOff(true, true, 9f, 7f), "the host has said so");
            T.Check(!MissileEnd.MaySetOff(true, false, float.MaxValue, 7f), "nobody is there");
        }

        [Test]
        private static void ItWaitsForTheHostsEndButNotForever()
        {
            var end = new MissileEnd();
            T.Check(!end.MayEnd(false, 10f, Patience) && end.Waits, "it waits");
            T.Check(!end.MayEnd(false, 10.2f, Patience), "still");
            T.Check(end.MayEnd(false, 10.26f, Patience) && !end.Waits, "without a word it ends by itself");
            T.Check(end.MayEnd(false, 10.3f, Patience), "and does not begin to wait again");
        }

        [Test]
        private static void TheOwnOneWhoseWayIsToldDoesNotWait() =>
            T.Check(new MissileEnd().MayEnd(true, 10f, Patience), "it ends on the host's line");

        [Test]
        private static void OneThatWaitedAndSetsOffWaitsAnewAtItsNextEnd()
        {
            var end = new MissileEnd();
            end.MayEnd(false, 10f, Patience);
            end.FliesAgain();
            T.Check(!end.Waits, "it flies");
            T.Check(!end.MayEnd(false, 10.5f, Patience), "its wait begins anew");
        }

        [Test]
        private static void TheWordEndsOneThatWaitsAtOnce()
        {
            var end = new MissileEnd();
            end.MayEnd(false, 10f, Patience);
            T.Check(!end.IsDue(false, 0f, 0f, 1f, 0f, 10.1f), "no word yet");
            end.Told(3f, 4f, true, 10.1f);
            T.Check(end.IsDue(false, 0f, 0f, 1f, 0f, 10.1f), "now");
            T.Check(end.X == 3f && end.Y == 4f && end.AtWall, "there");
            end.Told(9f, 9f, false, 10.2f);
            T.Check(end.X == 3f && end.AtWall, "the first word holds");
        }

        // spells-fire 2026-12-31_00-56-38, 249.5 s: the own one touched the knight at its old place 0.1 s before the host's touched it at the new one, 3.3 units away.
        [Test]
        private static void ATouchElsewhereSaysNothingOfTheTime()
        {
            T.Check(MissileEnd.FlownOn(true, 0.1f, true, 0.03f) == 0.1f, "one touch on both screens: since then");
            T.Check(MissileEnd.FlownOn(true, 0.1f, false, 0.03f) == 0.1f, "a friend's as well");
            T.Check(MissileEnd.FlownOn(false, 0.1f, true, 0.03f) == 0.03f, "two touches: the own one is a round trip ahead");
            T.Check(MissileEnd.FlownOn(false, 0.02f, true, 0.2f) == 0.02f, "never more than it flew here");
            T.Check(MissileEnd.FlownOn(false, 0.1f, false, 0.03f) == 0f, "a friend's is where the word says");
            T.Check(MissileEnd.FlownOn(false, 0.1f, true, -0.001f) == 0f, "no round trip measured yet");
            T.Check(!MissileEnd.IsSameTouch(3.3f, 0.4f, 0.4f), "as recorded");
            T.Check(!MissileEnd.IsSameTouch(0.5f, 0.46f, 0.33f), "at one place, but the host's 0.13 s later (missile-cloud 2026-12-31_01-23-57)");
            T.Check(MissileEnd.IsSameTouch(0.5f, 0.4f, 0.4f - 2f / 60f) && MissileEnd.IsSameTouch(0.5f, 0.4f, 0.4f + 2f / 60f), "two pictures sooner or later");
            T.Check(MissileEnd.IsSameTouch(0.5f, 0.4f, -1f) && MissileEnd.IsSameTouch(0.5f, -1f, 0.4f), "not said: by the place alone");
        }

        // missile-cloud+fps120 2026-12-31_07-22-53, 58 s: the host's touched 0.118 s later in its flight, 1.23 units away. Its word came 0.222 s after the own touch at a round trip of 0.208 s.
        [Test]
        private static void WhenTheWordComesSaysNothingOfTheTouch() => T.Check(!MissileEnd.IsSameTouch(1.23f, 0.470f, 0.352f), "two touches, however quick the word is");

        [Test]
        private static void TheWordSaysHowLongItStillFlies()
        {
            foreach (float left in new[] { 0f, 0.1f, 0.353f, 0.5f })
                T.Check(System.Math.Abs(MissileEnd.Said(MissileEnd.Say(left)) - left) <= 0.00126f, $"{left} s, within 0.03 units");
            T.Check(MissileEnd.Said(0) < 0f && MissileEnd.Say(0f) > 0, "0 says nothing, and no time left is said");
            T.Check(MissileEnd.Say(99f) == Rebound.MostCounted && MissileEnd.Say(-1f) == 0, "within what the word may hold");
            var word = new Rebound { Flight = 7, Nth = 1, Target = Rebound.Nobody, EnemyId = MissileEnd.Say(0.5f), X = 1f, Y = 2f, Way = 9 };
            T.Check(ReboundWire.Read(ReboundWire.Write(word)).EnemyId == word.EnemyId, "it is read as it was written");
        }

        [Test]
        private static void OneStillOnItsWayFliesOnToThatPlace()
        {
            var end = new MissileEnd();
            end.Told(5f, 0f, false, 10f);
            T.Check(!end.IsDue(true, 3f, 0f, 1f, 0f, 10.05f), "two units before it");
            T.Check(end.IsDue(true, 5.1f, 0f, 1f, 0f, 10.1f), "past it");
            T.Check(!end.IsDue(false, 5.1f, 0f, 1f, 0f, 10.1f), "one that homes has no line to pass it on");
            T.Check(end.IsDue(false, 3f, 0f, 1f, 0f, 10.01f + MissileEnd.FliesOnSec), "no longer than that");
        }
    }
}

// Network/FriendTouch.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FriendTouchTests
    {
        // A shot that flies to the right touches somebody at 0. word: the host's ended at this place, and says so after so many seconds.
        // Where it ends here, or 99.
        private static float Ends(float? word, float wordAfter, float speed = 20f)
        {
            const float Frame = 1f / 60f;
            float x = 0f, touchedAt = 0f;
            bool passed = false;
            for (float t = 0f; t < 2f; t += Frame)
            {
                bool told = word != null && t >= wordAfter;
                if (touchedAt >= 0f && !passed)
                {
                    float place = told ? word!.Value : 0f;
                    var turn = FriendTouch.At(told, System.Math.Abs(place - x), place > x, t >= FriendTouch.WaitSec);
                    if (turn == FriendTouch.Turn.Strikes) return place;
                    if (turn == FriendTouch.Turn.StandsStill) continue;
                    passed = true;
                }
                if (told && x >= word!.Value) return word.Value;
                x += speed * Frame;
            }
            return 99f;
        }

        // Frost Wing Dash: 0.5 s. A Bubble Barrage has no such time, and each bubble that touches ends.
        [Test]
        private static void ASisterOfAShotThatHasEndedThereWaitsForNoWord()
        {
            T.Check(FriendTouch.IsSpared(true, true, 0.5f, false), "the next shard at the same knight");
            T.Check(!FriendTouch.IsSpared(true, true, 0f, false), "a bubble: the host's can end there too");
            T.Check(!FriendTouch.IsSpared(true, true, 0.5f, true), "the word that this one ended is here");
            T.Check(!FriendTouch.IsSpared(true, false, 0.5f, false), "another knight");
            T.Check(!FriendTouch.IsSpared(false, true, 0.5f, false), "another arcana");
        }

        [Test]
        private static void AFriendsShotEndsAtTheHostsWord()
        {
            T.Equal(0.5f, Ends(0.5f, 0f), "the word was here first: at the host's place, not at its own touch");
            T.Equal(-0.5f, Ends(-0.5f, 0f), "the host's touched a little sooner");
            T.Equal(0.5f, Ends(0.5f, 0.05f), "it comes while the shot waits");
            T.Equal(0.5f, Ends(0.5f, 0.3f), "it comes when the shot has flown on: back to that place");
            T.Equal(99f, Ends(null, 0f), "the host's touched nobody: it flies on");
            T.Equal(13f, Ends(13f, 0f), "the host's ended at somebody else, further on");
        }

        // moments-4 2026-12-31_15-02-33, 324.9 s: the host's game stood still for 1.5 s, and the arrows of a friend's Phantom Archers flew through their knight.
        [Test]
        private static void NoWordFromAHostThatSaysNothingIsNoMiss()
        {
            T.Equal(FriendTouch.Unanswered.FliesOn, FriendTouch.WhenOver(16, 0, 90000, 300), "its news came all the while: the host's touched nobody");
            T.Equal(FriendTouch.Unanswered.StandsStill, FriendTouch.WhenOver(120, 0, 90000, 300), "nothing since the touch: it may be a pause of the line");
            T.Equal(FriendTouch.Unanswered.EndsHere, FriendTouch.WhenOver(250, 0, 90000, 300), "the host is silent");
            T.Equal(FriendTouch.Unanswered.EndsHere, FriendTouch.WhenOver(16, 1500, 60, 380), "the last arrow of the cast: news again since 0.06 s, its word is 1.4 s away");
            T.Equal(FriendTouch.Unanswered.EndsHere, FriendTouch.WhenOver(16, 1500, 900, 300), "made 0.6 s after it, in a cast that is 1.5 s late on the host");
            T.Equal(FriendTouch.Unanswered.FliesOn, FriendTouch.WhenOver(16, 1500, 2000, 300), "made 1.7 s after it");
            T.Equal(FriendTouch.Unanswered.FliesOn, FriendTouch.WhenOver(16, 195, 10, 300), "a pause as an uneven line has them");
        }

        [Test]
        private static void TheLastSilenceOfTheHostIsKnown()
        {
            var host = new Standstill();
            host.Begins(1000);
            host.FromGame(1100);
            T.Equal(0, host.LastGap(1100, out _), "a pause of the line is none");
            host.FromThread(1900);
            host.FromGame(2600);
            T.Equal(1500, host.LastGap(2700, out int since), "answers of its network thread are no news of the game");
            T.Equal(100, since, "it ended with the first news");
            host.FromGame(2716);
            T.Equal(1500, host.LastGap(2716, out _), "the news after it do not wipe it out");
            host.Begins(900000);
            T.Equal(0, host.LastGap(900000, out _), "a new connection: the time without one is no silence");
        }

        [Test]
        private static void ALateWordIsOnlyAboutTheOneAtItsPlace()
        {
            T.Check(FriendTouch.IsAboutIt(1f), "the same body, a dash apart");
            T.Check(!FriendTouch.IsAboutIt(4f), "the host's ended at a crate behind it: no blow at whom it passed");
        }

        // at-rest-8-versus 2026-12-31_00-34-13, 57.8 s: a Chaos Weapon, 48 units a second, grazed the own wizard on its own screen only.
        [Test]
        private static void AShotThatOnlyThisScreenSawTouchFliesOn() => T.Equal(99f, Ends(null, 0f, 48f), "also at the own wizard");

        // relics-duel-16 2026-12-30_12-44-14, 144.0 s: an own fireball met another one, flew through the other wizard and burst 3 units behind.
        [Test]
        private static void AnOwnShotThatHasMetOneWaitsARoundTripLonger()
        {
            T.Check(System.Math.Abs(FriendTouch.OwnWaitSec(1f, 0) - FriendTouch.WaitSec) < 0.001f, "without a line as long as a friend's");
            T.Check(System.Math.Abs(FriendTouch.OwnWaitSec(1f, 200) - FriendTouch.WaitSec - 0.2f) < 0.001f, "the news of the host's is a round trip behind it");
            T.Check(System.Math.Abs(FriendTouch.OwnWaitSec(0.05f, 200) - 0.05f) < 0.001f, "no longer than the word of the meeting can take");
            T.Check(FriendTouch.OwnWaitSec(-0.1f, -1) == 0f, "that time is over, and the line is not known yet");
        }

        // relics-duel-10: this screen's wizard was back first, and the ball met it 1.6 units before the host's place. relics-duel-9: the host's was, 1.9 units before.
        [Test]
        private static void AtAWizardJustOutOfAPitTheHostSaysWhere()
        {
            T.Equal(1.6f, Ends(1.6f, 0.033f, 50f), "the word is about 0.03 s behind the touch");
            T.Equal(-1.9f, Ends(-1.9f, 0f, 50f), "the word was here first");
        }

        [Test]
        private static void AShotBeginsAtTheHostsHand()
        {
            T.Check(!ShotStart.Moves(0.2f, 0.9f), "off by less than anybody sees");
            T.Check(ShotStart.Moves(0.47f, 0.9f), "as at 226.4 s of playthrough-hard 2026-12-29_21-17-38");
            T.Check(ShotStart.Moves(1.7f, 0.9f), "the farthest that was recorded");
            T.Check(!ShotStart.Moves(5f, 0.9f), "it is about to be put elsewhere");
            T.Check(!ShotStart.Moves(0.9f, 7f), "it begins at a target, not at the hand");
            T.Check(ShotStart.Moves(2.8f, 0.9f), "the farthest copy that was still being brought back, of 26,000 shots");
            T.Check(!ShotStart.Moves(4.2f, 0.9f), "the nearest that had been put elsewhere");
            T.Check(ShotStart.Moves(0.41f, 5f, fromHand: true), "the far end of a Vacuum Shot, as at 233.4 s of moments-random-fight 2026-12-30_06-19-51");
            T.Check(!ShotStart.Moves(0.2f, 5f, fromHand: true) && !ShotStart.Moves(5f, 5f, fromHand: true), "the other two limits hold for it too");
        }

        [Test]
        private static void NobodySeesAShotStandForLong() => T.Check(FriendTouch.WaitSec <= 0.15f, "it would hang in the air");
    }
}

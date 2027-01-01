using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // What a screen does when a word that it waits for comes late, or never (coverage/waits.tsv).
    internal static class LateWordTests
    {
        [Test]
        private static void AShotWaitsForTheWordOnceAndNotAgain()
        {
            float until = 0f;
            T.Check(AwaitWord.IsAwaited(ref until, 10f, 0.25f), "it begins to wait");
            T.Check(AwaitWord.IsAwaited(ref until, 10.2f, 0.25f), "still in time");
            T.Check(!AwaitWord.IsAwaited(ref until, 10.3f, 0.25f), "the word is late: it goes on by itself");
            T.Check(!AwaitWord.IsAwaited(ref until, 10.4f, 5f), "and does not begin to wait anew");
        }

        // The word came while the game stood still, and the shot asked before that frame's news was read (arcana-meets-1+steps 2026-12-30_18-44-40, 80.4 s).
        [Test]
        private static void ALongFrameDoesNotEndAWaitBeforeItsNewsIsRead()
        {
            float until = 0f;
            T.Check(AwaitWord.IsAwaited(ref until, 10f, 0.25f, 9.98f), "it begins to wait");
            T.Check(AwaitWord.IsAwaited(ref until, 10.3f, 0.25f, 10.02f), "0.28 s in one frame: the news of that time is not read yet");
            T.Check(!AwaitWord.IsAwaited(ref until, 10.32f, 0.25f, 10.3f), "it is read, and there was no word");
            T.Check(!AwaitWord.IsAwaited(ref until, 11f, 0.25f, 10.32f), "another long frame does not begin it anew");
            until = 0f;
            AwaitWord.IsAwaited(ref until, 10f, 0.25f, 9.98f);
            T.Check(!AwaitWord.IsAwaited(ref until, 10.26f, 0.25f, 10.244f), "without a long frame it is over when it was before");
        }

        // The guest casts, and what it makes is due at the same age on both screens. Its press leaves only after the stutter, and each side shows and reads once a picture.
        private static float WordAfter(float stutter, float trip)
        {
            const float Frame = 1f / 60f;
            float pressThere = stutter + trip / 2f + Frame;
            return pressThere + trip / 2f + Frame;
        }

        [Test]
        private static void ThePatienceOutlastsAStutterOfTheCasterAndTheRoundTrip()
        {
            const float Stutter = 0.16f; // helpers-1 2026-12-29_19-34-44
            foreach (int rtt in new[] { 8, 100, 200 })
            {
                float word = WordAfter(Stutter, rtt / 1000f), until = 0f;
                T.Check(0.15f + rtt / 1000f < word, $"{rtt} ms: as it was, it gave up before the word");
                foreach (var (what, patience) in new[] { ("a shot", AwaitWord.Patience(rtt)), ("a knight or an archer", SharedRun.Patience(rtt)), ("a falcon", HeldTurn.Patience(rtt)), ("an own shot at a shield", ShotMet.DoubtSec(rtt)) })
                {
                    until = 0f;
                    T.Check(AwaitWord.IsAwaited(ref until, 10f, patience) && AwaitWord.IsAwaited(ref until, 10f + word, patience), $"{rtt} ms: {what} still waits as the word comes");
                }
            }
            T.Equal(AwaitWord.WaitSec, AwaitWord.Patience(-1), "the round trip is not known yet");
            T.Check(AwaitWord.WaitSec <= 0.3f, "nothing hangs there for long");
        }

        [Test]
        private static void ACastThatGaveUpOnAStepWaitsForNoOtherStep()
        {
            var wait = new OnceWait();
            T.Check(wait.Holds(true, true, 10f, 0.15f), "the first step waits");
            T.Check(!wait.Holds(true, false, 10.05f, 0.15f), "the word came in time");
            T.Check(wait.Holds(false, true, 10.1f, 0.15f), "the next step waits too");
            T.Check(!wait.Holds(false, true, 10.3f, 0.15f), "that word is late: the step goes");
            T.Check(!wait.Holds(false, true, 10.4f, 0.15f), "and no later step of this cast waits");
            T.Check(wait.Holds(true, true, 12f, 0.15f), "the next cast waits again");
            wait.CastBegins(); // a dash cut that one while it waited
            T.Check(wait.Holds(true, true, 20f, 0.15f), "and so does the one after a cast that was cut while it waited");
            T.Check(!wait.Holds(true, true, 20.2f, 0.15f), "no longer than any other");
        }

        // The copy is over with its draw at 10 s, its player's screen dashes 0.05 s later or lunges 0.05 s later.
        [Test]
        private static void ACopyDrawsBackForItsLungeUntilItsPlayersScreenLunges()
        {
            T.Check(!DashWindow.LungeIsDue(true, 0, true), "the first lunge: no dash can stop it");
            T.Check(!DashWindow.LungeIsDue(false, 1, true), "the plain arcana has only one");
            T.Check(!DashWindow.LungeIsDue(true, 1, false), "it still draws back");
            T.Check(DashWindow.LungeIsDue(true, 1, true) && DashWindow.LungeIsDue(true, 2, true), "the second and the third");
            var waits = new OnceWait();
            T.Check(DashWindow.Stays(ref waits, 1, false, 10f, 0.25f), "ahead: a dash may still come");
            T.Check(DashWindow.Stays(ref waits, 1, false, 10.05f, 0.25f), "and it is still in its draw as the dash is here");
            T.Check(!DashWindow.Stays(ref waits, 1, true, 10.06f, 0.25f), "told: it lunges");
            T.Check(!DashWindow.Stays(ref waits, 2, true, 10.5f, 0.25f), "behind its player: nothing waits");
            T.Check(DashWindow.Stays(ref waits, 1, false, 20f, 0.25f), "the next cast");
            T.Check(!DashWindow.Stays(ref waits, 1, false, 20.3f, 0.25f), "a word that never comes stops nobody for longer");
            T.Check(!DashWindow.Stays(ref waits, 2, false, 20.6f, 0.25f), "nor a second time in that cast");
        }

        [Test]
        private static void TheLastSpinOfAScytheAndTheBurstOfAShieldAreDueOnce()
        {
            T.Check(DashWindow.LastSpinIsDue(true, true, false, true), "now");
            T.Check(!DashWindow.LastSpinIsDue(true, true, false, false), "a dash can still stop it: the clock runs");
            T.Check(!DashWindow.LastSpinIsDue(true, false, false, true), "one of the spins before it");
            T.Check(!DashWindow.LastSpinIsDue(true, true, true, true), "it was made");
            T.Check(!DashWindow.LastSpinIsDue(false, true, false, true), "nothing spins");
            T.Check(DashWindow.BurstIsDue(true, false) && !DashWindow.BurstIsDue(false, false) && !DashWindow.BurstIsDue(true, true), "a shield goes off once, as its wizard has arrived");
            T.Check(DashWindow.BurstBegan(false, true, true) && !DashWindow.BurstBegan(true, true, true) && !DashWindow.BurstBegan(false, false, true), "it is told once, as it begins");
            T.Check(!DashWindow.BurstBegan(false, true, false), "not if a dash cut the cast in that moment");
        }

        [Test]
        private static void AWordForAShotThatIsMadeTooLateIsGone()
        {
            var words = new EarlyNews<int>(wait: 1f, most: 2);
            words.AddForgettingOldest(1, 10f);
            T.Check(words.TryTake(11f, word => word == 1, out int taken) && taken == 1, "made in time: it gets its word");
            T.Check(!words.TryTake(11f, word => word == 1, out _), "once");
            words.AddForgettingOldest(2, 20f);
            T.Check(!words.TryTake(21.1f, word => word == 2, out _), "made after the limit: the word is gone");
            words.AddForgettingOldest(3, 30f);
            words.AddForgettingOldest(4, 30f);
            words.AddForgettingOldest(5, 30f);
            T.Check(!words.Has(word => word == 3) && words.Has(word => word == 4) && words.Has(word => word == 5), "when full, the oldest goes");
        }

        // O856: while the host's game stands still no word comes about anything, so nothing is refused by that.
        [Test]
        private static void AWaitLastsAsLongAsTheHostIsSilent()
        {
            const float Most = AwaitWord.LongestSilenceSec;
            T.Equal(0f, AwaitWord.Longer(0.3f, 16, 0, 90000), "its news came all the while: the host's missed");
            T.Equal(Most, AwaitWord.Longer(0.3f, 60, 0, 90000), "nothing comes just now");
            T.Equal(0.8f, AwaitWord.Longer(0.3f, 16, 800, 50), "it has just gone on: its own is 0.8 s later");
            T.Equal(0.8f, AwaitWord.Longer(0.3f, 16, 800, 1000), "a wait that began 0.7 s after the silence: its cast was under way on the host");
            T.Equal(0f, AwaitWord.Longer(0.3f, 16, 800, 1200), "one that began 0.9 s after it");
            T.Equal(0f, AwaitWord.Longer(0.3f, 16, 195, 10), "a pause as an uneven line has them");
            T.Equal(Most, AwaitWord.Longer(0.3f, 16, 20000, 10), "nothing hangs in the air for longer than that");
        }

        [Test]
        private static void WhatWaitsByItselfWaitsForASilentHostToo()
        {
            System.Func<float, float> silent = waited => AwaitWord.Longer(waited, 800, 0, 90000), awake = waited => AwaitWord.Longer(waited, 16, 0, 90000);
            var missile = new MissileEnd();
            T.Check(!missile.MayEnd(false, 1f, 0.26f, 1f, silent) && !missile.MayEnd(false, 1.9f, 0.26f, 1.9f, silent), "a missile");
            T.Check(missile.MayEnd(false, 2f, 0.26f, 2f, awake), "the host speaks, and not about it");
            var balls = new BallAtWall();
            T.Equal(BallAtWall.Doing.Waits, balls.Asks(1, false, 1f, 0.26f, 1f, silent), "a ball at a wall");
            T.Equal(BallAtWall.Doing.Waits, balls.Asks(1, false, 1.9f, 0.26f, 1.9f, silent), "still");
            T.Equal(BallAtWall.Doing.Ends, balls.Asks(1, false, 2f, 0.26f, 2f, awake), "the host speaks");
            // An earth axe, a coffin, a shot that a blade took: until; a knight, a minion, a bomb: since.
            T.Check(AwaitWord.IsPast(1f, 1f, 0.26f, awake) && !AwaitWord.IsPast(1f, 0.99f, 0.26f, awake), "on time");
            T.Check(!AwaitWord.IsPast(1f, 5.9f, 0.26f, silent) && AwaitWord.IsPast(1f, 6f, 0.26f, silent), "five seconds later at most");
            T.Equal(0f, AwaitWord.Waited(1.4f, silent), "nothing of it counts");
            T.Equal(1.4f, AwaitWord.Waited(1.4f, awake), "all of it counts");
            T.Check(System.Math.Abs(AwaitWord.Waited(1.7f, waited => AwaitWord.Longer(waited, 5, 1500, 100)) - 0.2f) < 0.001f, "what is not of the silence counts");
            float asks = -1f;
            T.Check(!ArcherRange.GoesOn(ref asks, true, 1f, silent) && !ArcherRange.GoesOn(ref asks, true, 2.5f, silent), "an archer");
            T.Check(ArcherRange.GoesOn(ref asks, true, 2.6f, awake), "the host speaks");
            T.Equal(0f, DragonEnd.Longer(false, 0.05f, 0.4f), "a dragon that has flown on for its time");
            T.Check(DragonEnd.Longer(false, 0.05f, 0.4f, silent(0.4f)) > 0f, "flies on while the host is silent");
            T.Equal(0f, DragonEnd.Longer(false, 0.05f, 5.4f, silent(5.4f)), "but not for ever");
        }

    }
}

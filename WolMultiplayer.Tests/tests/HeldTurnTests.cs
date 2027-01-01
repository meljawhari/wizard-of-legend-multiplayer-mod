// Network/HeldTurn.cs: a guest's Wind Falcon turns where the host's did.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldTurnTests
    {
        private static Rebound Word(int nth) => new Rebound { Flight = 7, Nth = (byte)nth, Target = Rebound.Nobody, X = nth, Way = 1 };

        [Test]
        private static void OneThatIsThereFirstWaitsForTheWord()
        {
            var turn = new HeldTurn();
            T.Equal(HeldTurn.Step.FlyOn, turn.Next(1, false, 5f, 0.2f, out _), "on its way");
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 5.02f, 0.2f, out _), "at its turn");
            turn.Told(Word(1));
            T.Equal(HeldTurn.Step.There, turn.Next(1, true, 5.1f, 0.2f, out var there), "the word is here");
            T.Equal(1f, there.X, "at the host's place");
            T.Equal(HeldTurn.Step.FlyOn, turn.Next(2, false, 5.12f, 0.2f, out _), "one word, one turn");
        }

        // helpers-1 2026-12-29_19-34-44: the caster's falcons were due at 186.654 s, the word came at about 186.915 s, with a round trip of 8 ms.
        [Test]
        private static void ACasterWhoseGameStutteredStillWaitsLongEnough()
        {
            var turn = new HeldTurn();
            float patience = HeldTurn.Patience(8);
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 6.654f, patience, out _), "at its turn");
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 6.91f, patience, out _), "the word is not here yet");
            turn.Told(Word(1));
            T.Equal(HeldTurn.Step.There, turn.Next(1, true, 6.92f, patience, out _), "at the host's place");
            T.Check(HeldTurn.Patience(8) < 0.35f, "a falcon does not hang there for long");
            T.Equal(HeldTurn.Patience(0), HeldTurn.Patience(-5), "no round trip is known yet");
        }

        [Test]
        private static void OneThatTheWordOvertakesTurnsAtOnce()
        {
            var turn = new HeldTurn();
            turn.Told(Word(2));
            turn.Told(Word(3));
            turn.Told(Word(1));
            T.Equal(HeldTurn.Step.There, turn.Next(2, false, 5f, 0.2f, out var there), "the host's is further");
            T.Equal(3f, there.X, "the latest counts");
        }

        [Test]
        private static void OneWhoseTouchIsTakenBackWaitsAnewTheNextTime()
        {
            var turn = new HeldTurn();
            turn.Next(1, true, 5f, 0.2f, out _);
            turn.StopWaiting();
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 6f, 0.2f, out _), "a time of its own");
        }

        [Test]
        private static void WithoutAWordItGoesOnAloneAndTheLateWordIsNoneForTheNextTurn()
        {
            var turn = new HeldTurn();
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 5f, 0.2f, out _), "it waits");
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 5.19f, 0.2f, out _), "still");
            T.Equal(HeldTurn.Step.Alone, turn.Next(1, true, 5.21f, 0.2f, out _), "no longer");
            turn.Told(Word(1));
            T.Equal(HeldTurn.Step.FlyOn, turn.Next(2, false, 5.3f, 0.2f, out _), "that turn is over");
            T.Equal(HeldTurn.Step.Wait, turn.Next(2, true, 5.4f, 0.2f, out _), "the next has a time of its own");
        }

        // moments-4 2026-12-31_22-17-01, 294.8 s: the host's game stood still for 1.5 s, and each falcon of the guests turned alone after 0.3 s, five times.
        [Test]
        private static void OneWaitsForAsLongAsTheHostStandsStill()
        {
            var turn = new HeldTurn();
            float Patience(float now, int quietMs, int gapMs, int sinceGapMs) => HeldTurn.Patience(8) + AwaitWord.Longer(turn.Waited(now), quietMs, gapMs, sinceGapMs);
            T.Equal(0f, turn.Waited(1f), "it does not wait");
            for (int i = 0; i <= 14; i++)
                T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 1f + i / 10f, Patience(1f + i / 10f, 100 * i, 0, 90000), out _), "nothing comes from the host");
            T.Equal(HeldTurn.Step.Wait, turn.Next(1, true, 2.52f, Patience(2.52f, 5, 1500, 20), out _), "the host's goes on, and has not turned yet");
            turn.Told(Word(1));
            T.Equal(HeldTurn.Step.There, turn.Next(1, true, 2.6f, Patience(2.6f, 5, 1500, 100), out _), "with the host's");

            T.Equal(HeldTurn.Step.Wait, turn.Next(2, true, 9f, Patience(9f, 5, 1500, 6500), out _), "at its next turn");
            T.Equal(HeldTurn.Step.Alone, turn.Next(2, true, 9.32f, Patience(9.32f, 5, 1500, 6820), out _), "the silence was long ago: no longer than ever");
            turn.Next(3, true, 20f, Patience(20f, 60, 0, 90000), out _);
            T.Equal(HeldTurn.Step.Alone, turn.Next(3, true, 25.4f, Patience(25.4f, 5400, 0, 90000), out _), "nothing hangs for ever");
        }

    }
}

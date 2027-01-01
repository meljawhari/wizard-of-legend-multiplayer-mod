using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // fault-lossy-5 2026-12-30_00-18-43, 77.5 s: the earth boss's copy aimed a row of pillars before the host's word was there.
    internal static class WordWaitTests
    {
        [Test]
        private static void ACopyAimsWithTheWordOrAfterAWhile()
        {
            var wait = new WordWait();
            T.Check(!wait.GoesOn(due: false, told: false, now: 1f), "it is not its turn");
            T.Check(!wait.GoesOn(due: true, told: true, now: 2f), "the word is here");
            T.Check(wait.GoesOn(due: true, told: false, now: 3f) && wait.GoesOn(due: true, told: false, now: 3.2f), "the word is not here yet");
            T.Check(!wait.GoesOn(due: true, told: true, now: 3.25f), "now it is");
            T.Check(wait.GoesOn(due: true, told: false, now: 4f), "the next beat waits from its own beginning");
            T.Check(!wait.GoesOn(due: true, told: false, now: 4.31f), "no word at all: it aims by itself");
            T.Check(wait.GoesOn(due: true, told: false, now: 4.32f), "and the one after that waits again");
        }
    }
}

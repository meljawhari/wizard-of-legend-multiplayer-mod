using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LastTalkTests
    {
        // journey 2026-12-27_17-44-12: the guest asked 0.35 s before its wizard was at the last person on the host.
        [Test]
        private static void ARequestWaitsForTheWizardToArrive()
        {
            var talk = new LastTalk(4);
            T.Check(!talk.Waits(1, 100f) && !talk.GivesUp(1, 100f), "nobody has asked");
            talk.Asked(1, 100f);
            T.Check(talk.Waits(1, 100f) && talk.Waits(1, 100.4f), "it may still arrive");
            T.Check(!talk.Waits(2, 100.4f), "only for the one who asked");
            T.Check(!talk.GivesUp(1, 100.4f), "not over yet");
        }

        // A guest who asks from the entrance must not end the museum minutes later by walking up to that person.
        [Test]
        private static void ARequestDoesNotWaitForGood()
        {
            var talk = new LastTalk(4);
            talk.Asked(1, 100f);
            float late = 100f + LastTalk.WaitSec + 0.1f;
            T.Check(!talk.Waits(1, late), "too late");
            T.Check(talk.GivesUp(1, late) && !talk.GivesUp(1, late), "said once");
            talk.Asked(1, late);
            T.Check(talk.Waits(1, late + 1f), "it can ask again");
            talk.Clear(1);
            T.Check(!talk.Waits(1, late + 1f) && !talk.GivesUp(1, late + 60f), "it has left");
            T.Check(LastTalk.AgainSec > LastTalk.WaitSec + 1f, "the guest talks again only when the host has given up, on a slow line too");
        }
    }
}

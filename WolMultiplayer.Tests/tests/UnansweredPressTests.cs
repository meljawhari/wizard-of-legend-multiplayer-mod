// A guest's cast that the host's wizard never made, for another reason than a stun.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class UnansweredPressTests
    {
        // A tap lay at the host with all that came during its standstill: left out in one frame, let go in the next, and then the count jumped to the newest input.
        [Test]
        private static void APressLeftOutInAStandstillIsHeardOfAfterTheJump()
        {
            foreach (int jump in new[] { 5, 45, 90 })
                foreach (bool castsAfterAll in new[] { false, true })
                {
                    var host = new StunnedInput();
                    var guest = new StunnedInput();
                    var press = new UnansweredPress();
                    host.Record(99, false);
                    T.Check(!press.SaysAgain(100, true, 0, true), "its button is down: the wizard may yet cast with it");
                    host.Record(102, true);
                    if (press.SaysAgain(100, true, castsAfterAll ? 1 : 0, false)) host.BeganNothingHere(100, 3, true);
                    host.Record((ushort)(102 + jump), false);
                    guest.Hear(host.Newest, host.Stunned, host.ByButton); // the first message that arrives
                    if (!castsAfterAll) T.Check(guest.Refuses(100, 3), $"told after a jump of {jump}");
                    else if (jump > StunnedInput.Known) T.Check(!guest.Refuses(100, 3), "it cast: no second word");
                    T.Check(!press.SaysAgain(100, true, 0, false), "once");
                }
            var old = new UnansweredPress();
            old.SaysAgain(100, false, 1, false);
            T.Check(!old.SaysAgain(100, true, 1, false), "a blow long after its cast");
            old.SaysAgain(200, false, 0, true);
            T.Check(!old.SaysAgain(200, true, 0, false), "an older press: StunBegins speaks of it");
        }

        [Test]
        private static void AWizardThatStandsTakesAPressAtOnceOrNever()
        {
            var press = new UnansweredPress();
            T.Check(!press.BeganNothing(7, true, 0, false, true, true, 0), "it reads it now");
            T.Check(press.BeganNothing(7, true, 0, false, true, true, 16), "it did not cast");
            T.Check(!press.BeganNothing(7, true, 0, false, true, true, 32), "said once");
            T.Check(!press.BeganNothing(8, true, 0, false, true, true, 48), "the next one");
            T.Check(!press.BeganNothing(8, true, 1, false, false, true, 64) && !press.BeganNothing(8, true, 0, false, true, false, 900), "that was a cast");
        }

        [Test]
        private static void ABusyWizardMayTakeItLater()
        {
            var press = new UnansweredPress();
            press.BeganNothing(7, true, 0, false, false, true, 0);
            T.Check(!press.BeganNothing(7, true, 0, false, false, true, 900), "the button is down until that cast is over");
            T.Check(!press.BeganNothing(7, true, 0, false, true, false, 1000) && !press.BeganNothing(7, true, 0, false, true, false, 1000 + UnansweredPress.BusyMs - 1), "it may get it once more");
            T.Check(press.BeganNothing(7, true, 0, false, true, false, 1000 + UnansweredPress.BusyMs), "and did not cast");
        }

        [Test]
        private static void OtherPressesAreNotItsBusiness()
        {
            var press = new UnansweredPress();
            press.BeganNothing(7, false, 0, false, true, true, 0);
            T.Check(!press.BeganNothing(7, false, 0, false, true, true, 500), "it was no cast there");
            T.Check(press.BeganNothing(7, true, 0, false, true, false, 516), "but its release says so");
            press.BeganNothing(8, true, 0, true, true, true, 600);
            T.Check(!press.BeganNothing(8, true, 0, false, true, true, 616), "it met a stun: that is told already");
            press.BeganNothing(9, true, 0, false, true, true, 700);
            T.Check(!press.BeganNothing(9, true, 0, true, true, true, 716), "a stun as it was read");
            T.Check(!press.BeganNothing(0, false, 0, false, true, false, 800) && !press.BeganNothing(0, true, 0, false, true, false, 816), "none");
        }

        [Test]
        private static void TheHostNamesTheButton()
        {
            var host = new StunnedInput();
            var guest = new StunnedInput();
            host.Record(100, false);
            host.BeganNothingHere(100, 3, false);
            host.Record(104, false);
            guest.Hear(host.Newest, host.Stunned, host.ByButton);
            T.Check(guest.Refuses(100, 3), "the guest hears that nothing came of it");
            T.Check(!guest.Refuses(100, 2) && !guest.Refuses(101, 3), "of that button and press alone");
        }

        [Test]
        private static void TheArcanaRestsAsOnTheHost()
        {
            var cold = new ColdBefore();
            cold.Begins(7, 0f, 10f);
            T.Equal(0f, cold.Rest(10.1f), "here it was ready");
            cold.Told(7, 0.75f, 10.25f);
            T.Equal(0.5f, cold.Rest(10.5f), "there it had to rest");
            cold.Begins(8, 0f, 12f);
            cold.Told(7, 5f, 12f);
            T.Equal(0f, cold.Rest(12f), "a late word of an older press");
            cold.Told(9, 2f, 13f);
            T.Equal(0f, cold.Rest(13f), "not for the press before");
            cold.Begins(9, 0f, 13.5f);
            T.Equal(1f, cold.Rest(14f), "the word was there before the copy cast");
        }
    }
}

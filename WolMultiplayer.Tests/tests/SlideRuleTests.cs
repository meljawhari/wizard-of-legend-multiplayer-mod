// Whether the copy of a running wizard slides on when its player lets go.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SlideRuleTests
    {
        // spectate-3p 2026-12-27_16-44-15_L0, 43.7 s: 1.993 s on the host, 2.002 and 2.015 s on the guests.
        [Test]
        private static void NearTheLimitThePlayersOwnScreenDecides()
        {
            T.Check(SlideRule.Slides(false, 1.993f, 2f, true), "a little behind: it slides all the same");
            T.Check(!SlideRule.Slides(true, 2.015f, 2f, false), "a little ahead: it stops all the same");
            T.Check(SlideRule.Slides(true, 2.1f, 2f, true) && !SlideRule.Slides(false, 1.9f, 2f, false), "of one mind");
        }

        [Test]
        private static void FarFromItWhatThePlayerSaysIsAboutAnotherRun()
        {
            T.Check(!SlideRule.Slides(false, 0.1f, 2f, true), "a short run here after a long one there");
            T.Check(!SlideRule.Slides(false, 1.5f, 2f, true), "nobody gets fast half a second early by saying so");
            T.Check(SlideRule.Slides(true, 5f, 2f, false), "a long run");
        }

        // run-slide 2026-12-27_17-21-50: the burst of getting fast was seen on the host only, 0.1 s before the guest let go.
        [Test]
        private static void ACopyGetsFastWhenItsPlayersOwnDoes()
        {
            T.Equal((float?)0f, SlideRule.FastIn(false, 1.95f, 2f, true), "a little behind: now");
            float? wait = SlideRule.FastIn(false, 1.95f, 2f, false);
            T.Check(wait != null && System.Math.Abs(wait.Value - 0.3f) < 0.001f, "a little ahead: it waits for the word");
            T.Equal((float?)null, SlideRule.FastIn(false, 2.3f, 2f, false), "no word came: by itself");
            T.Equal((float?)null, SlideRule.FastIn(false, 1f, 2f, true), "what is said is about the run before");
            T.Equal((float?)null, SlideRule.FastIn(true, 2.1f, 2f, true), "once is enough");
        }

        [Test]
        private static void ARelicThatNeedsNoRunCountsToo()
        {
            T.Check(SlideRule.Slides(false, 0.02f, 0f, true), "at once");
            T.Check(SlideRule.Slides(true, 1f, 0f, false), "long since");
        }

        [Test]
        private static void TheInputCarriesIt()
        {
            var bytes = new System.IO.MemoryStream();
            new InputState { Options = AimOptions.MouseAim | AimOptions.FastRun }.Write(new System.IO.BinaryWriter(bytes), 0xFFFF);
            T.Equal(InputState.WireSize, (int)bytes.Length, "no byte more");
            bytes.Position = 0;
            T.Equal(AimOptions.MouseAim | AimOptions.FastRun, InputState.Read(new System.IO.BinaryReader(bytes)).Options, "options");
        }
    }
}

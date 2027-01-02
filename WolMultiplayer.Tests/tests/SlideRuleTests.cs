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

        // fault-jitter-50 at 120 2027-01-02_12-53-39_L0, 49.7 s: the host ran down, turned right for one picture and let go. The guest heard only of the stop.
        [Test]
        private static void ACopyTurnsBeforeItStopsIfItsPlayerDid()
        {
            T.Check(SlideRule.TurnsFirst(0f, -1f, 1f, 0f), "down here, to the right there");
            T.Check(SlideRule.TurnsFirst(0.7071f, 0.7071f, 1f, 0f), "one of two keys went up first");
            T.Check(SlideRule.TurnsFirst(0f, 0f, 1f, 0f), "the copy has not run one picture yet");
            T.Check(!SlideRule.TurnsFirst(0f, -1f, 0f, 0f), "no word: its player's own did not run");
            T.Check(!SlideRule.TurnsFirst(1f, 0f, 0.9988f, 0.05f), "a stick that comes back is never quite straight");
            T.Check(!SlideRule.TurnsFirst(0.7071f, 0.7071f, 0.7071f, 0.7071f), "the same way");
        }

        [Test]
        private static void TheStopSaysWhichWayItsWizardRan()
        {
            foreach (var way in new[] { new UnityEngine.Vector2(1f, 0f), new UnityEngine.Vector2(0f, -1f), new UnityEngine.Vector2(-0.70710677f, 0.70710677f), new UnityEngine.Vector2(0f, 0f) })
            {
                var bytes = new System.IO.MemoryStream();
                new InputState { StopWay = way }.Write(new System.IO.BinaryWriter(bytes), 0xFFFF);
                T.Equal(InputState.WireSize, (int)bytes.Length, "size");
                bytes.Position = 0;
                var back = InputState.Read(new System.IO.BinaryReader(bytes)).StopWay;
                T.Check(System.Math.Abs(back.x - way.x) < 0.001f && System.Math.Abs(back.y - way.y) < 0.001f, $"{way.x}, {way.y} came as {back.x}, {back.y}");
            }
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

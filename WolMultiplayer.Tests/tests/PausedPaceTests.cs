using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PausedPaceTests
    {
        // moments-random 2026-12-28_12-35-13, 73.9 s
        [Test]
        private static void ASlowMotionGoesOnBehindTheMenu()
        {
            T.Equal(0.3f, PausedPace.GoesOnWith(0.3f, true), "as slow as it was");
            T.Equal(1f, PausedPace.GoesOnWith(0f, true), "the game stood still: nothing to go on with");
            T.Equal(1f, PausedPace.GoesOnWith(0.3f, false), "nothing would end it");
            T.Equal(1f, PausedPace.GoesOnWith(1f, false), "as always");
        }

        [Test]
        private static void AWorldThatStoppedGoesOnAsItWas()
        {
            var pace = new PausedPace();
            pace.Stops(0.3f, true);
            pace.Stops(0.01f, true); // a death meanwhile sets another pace, and the world is stopped again
            T.Equal(0.3f, pace.Resumes(true), "the first one counts");
            T.Equal(1f, pace.Resumes(true), "and only once");
            pace.Stops(1f, false);
            pace.Stops(0.01f, true);
            T.Equal(1f, pace.Resumes(true), "at full speed before");
            pace.Stops(0.3f, true);
            T.Equal(1f, pace.Resumes(false), "it is over");
        }
    }
}

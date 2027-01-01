// Whom an earth wave of an enemy hunts (Network/HuntStory.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HuntStoryTests
    {
        [Test]
        private static void TheHostTellsOnlyChanges()
        {
            var story = new HuntStory();
            T.Check(story.Goes(1, 2) && !story.Goes(2, 2) && !story.Goes(3, 2), "the first choice, and no repeats");
            T.Check(story.Goes(4, 0) && story.Goes(5, 2) && story.Goes(6, ShotTarget.Enemy) && story.Goes(7, 2), "each change, also back and to a decoy");
        }

        [Test]
        private static void TheGuestTakesItFromThatStepOn()
        {
            var story = new HuntStory();
            T.Check(!story.At(1, out _), "nothing told yet: it chooses by itself");
            story.Hear(3, 1);
            T.Check(!story.At(2, out _), "the host's was not there yet at this step");
            story.Hear(8, 0);
            T.Check(story.At(3, out byte whom) && whom == 1, "from the step on");
            T.Check(story.At(7, out whom) && whom == 1, "the next word is for later, though it is here");
            T.Check(story.At(8, out whom) && whom == 0 && story.At(30, out whom) && whom == 0, "until the next one, also when that came late");
        }
    }
}

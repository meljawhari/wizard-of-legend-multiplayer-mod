// Name tags of wizards who stand close together.
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class TagStackTests
    {
        private const float Half = 30f, Height = 20f, Room = 8f;

        private static float Place(TagStack stack, int tag, float x, float bottom) =>
            stack.Place(tag, x - Half, x + Half, bottom - Height, bottom, Room);

        [Test]
        private static void TagsApartStayWhereTheyAre()
        {
            var stack = new TagStack(4);
            T.Check(Place(stack, 0, 100f, 200f) == 0f, "first");
            T.Check(Place(stack, 1, 160f, 200f) == 0f, "side by side, touching");
            T.Check(Place(stack, 2, 100f, 180f) == 0f, "above, touching");
        }

        [Test]
        private static void ThreeAtOneSpotMakeAPile()
        {
            var stack = new TagStack(4);
            T.Check(Place(stack, 0, 100f, 200f) == 0f, "the first stays");
            T.Check(Place(stack, 1, 110f, 205f) == 25f, "the second on top of it");
            T.Check(Place(stack, 2, 95f, 200f) == 40f, "the third on top of both");
        }

        [Test]
        private static void StaysClearOfReservedPlaces()
        {
            var stack = new TagStack(4);
            stack.Reserve(80f, 120f, 170f, 190f);
            T.Check(Place(stack, 0, 100f, 200f) == 30f, "above the reserved place");
        }

        // Nothing may be pushed past the top of the screen.
        [Test]
        private static void GoesBelowWhereTheScreenEnds()
        {
            var stack = new TagStack(4);
            stack.Reserve(80f, 120f, 0f, 36f);
            T.Check(Place(stack, 0, 100f, 20f) == -36f, "below the reserved place");
            T.Check(Place(stack, 1, 100f, 20f) == -56f, "below both");
            // As at every other side: it comes back only with room to spare.
            stack.Clear();
            stack.Reserve(80f, 120f, 0f, 36f);
            T.Check(Place(stack, 0, 151f, 20f) == -36f, "still below just beside it");
            stack.Clear();
            stack.Reserve(80f, 120f, 0f, 36f);
            T.Check(Place(stack, 0, 159f, 20f) == 0f, "back with room to spare");
            stack.Clear();
            stack.Reserve(80f, 120f, 0f, 36f);
            Place(stack, 0, 100f, 20f);
            stack.Clear();
            stack.Reserve(80f, 120f, 0f, 36f);
            T.Check(Place(stack, 0, 100f, 56f) == 0f, "right below it already");
        }

        // pause-sync-3p of 2026-12-27, 1024x768: the words "Paused" of two wizards 52 pixels apart, each 64 wide and 24 high.
        [Test]
        private static void TwoPausedSideBySideStandOnTopOfEachOther()
        {
            var stack = new TagStack(4);
            T.Equal(0f, stack.Place(0, 430f, 494f, 181f, 205f, 8f), "the first stays");
            T.Equal(24f, stack.Place(2, 378f, 442f, 181f, 205f, 8f), "the second goes on top of it");
        }

        // A wizard who trembles at the edge must not make the tag jump every frame.
        [Test]
        private static void DoesNotFlickerAtTheEdge()
        {
            var stack = new TagStack(4);
            int changes = 0;
            bool raised = false;
            for (int frame = 0; frame < 100; frame++)
            {
                stack.Clear();
                Place(stack, 0, 100f, 200f);
                bool now = Place(stack, 1, frame % 2 == 0 ? 159f : 161f, 200f) > 0f;
                if (now != raised) changes++;
                raised = now;
            }
            T.Check(changes == 1 && raised, $"{changes} changes");
            stack.Clear();
            Place(stack, 0, 100f, 200f);
            T.Check(Place(stack, 1, 169f, 200f) == 0f, "comes down with room to spare");
        }
    }
}

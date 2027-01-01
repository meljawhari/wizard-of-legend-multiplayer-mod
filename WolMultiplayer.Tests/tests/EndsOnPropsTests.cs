// Network/EndsOnProps.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EndsOnPropsTests
    {
        private const int Icicle = 7, Other = 8;

        private static EndsOnProps.End Shot(int id, float at) => new EndsOnProps.End { Id = id, X = id, At = at };

        // spells-earth 2026-12-29_00-43-43, 128.8 s
        [Test]
        private static void OfTwoAtOnceBothAreTold()
        {
            var ends = new EndsOnProps();
            T.Equal(0, ends.Note(Icicle, Shot(94, 10f), false).Id, "the first: the icicle's word can still name it");
            var alone = ends.Note(Icicle, Shot(95, 10f), false);
            T.Check(alone.Id == 94 && alone.X == 94f, "the one that the word has no room for, with its place");
            T.Equal(95, ends.LastOn(Icicle).Id, "the icicle's word names the other");
            T.Equal(95, ends.Note(Icicle, Shot(96, 10.02f), false).Id, "a third");
        }

        [Test]
        private static void OneThatEndsAfterTheWordIsToldToo()
        {
            var ends = new EndsOnProps();
            ends.Note(Icicle, Shot(94, 10f), false);
            T.Equal(95, ends.Note(Icicle, Shot(95, 10.02f), true).Id, "it touched what was broken by then");
            T.Equal(94, ends.LastOn(Icicle).Id, "the word stays as it was");
        }

        [Test]
        private static void NobodyElseIsTold()
        {
            var ends = new EndsOnProps();
            ends.Note(Icicle, Shot(94, 10f), false);
            T.Equal(0, ends.Note(Other, Shot(95, 10f), false).Id, "at another thing");
            T.Equal(0, ends.Note(Icicle, Shot(94, 10.02f), false).Id, "the same shot again");
            T.Equal(0, ends.Note(Icicle, Shot(96, 11f), false).Id, "long ago: the guest's has ended there as well, for the thing still stood");
            ends.Clear();
            T.Equal(0, ends.LastOn(Icicle).Id, "a new floor");
        }
    }
}

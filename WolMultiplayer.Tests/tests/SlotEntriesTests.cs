using System.Linq;

namespace WolMultiplayer.Tests
{
    internal static class SlotEntriesTests
    {
        [Test]
        private static void KeepsTheOwnEntriesAndFillsTheRest()
        {
            var own = new object();
            var second = new object();
            var wide = SlotEntries.Widen(new[] { own, second }, 4, () => new object());
            T.Check(wide.Length == 4 && wide[0] == own && wide[1] == second, "the entries of the file");
            T.Check(wide.All(e => e != null) && wide.Distinct().Count() == 4, "one entry for each slot");
            T.Check(SlotEntries.Widen(new object[] { own, null! }, 4, () => second)[1] == second, "an empty entry is filled");
        }

        [Test]
        private static void LeavesAFileThatIsLongEnoughAsItIs()
        {
            var four = new[] { new object(), new object(), new object(), new object() };
            T.Check(SlotEntries.Widen(four, 4, () => new object()) == four, "four of four");
            T.Check(SlotEntries.Widen(four, 2, () => new object()) == four, "never shortened");
        }

        // The save file keeps the game's shape (SaveShape), and what is in memory stays as it was.
        [Test]
        private static void TheFirstOnesAreACopy()
        {
            var four = new[] { new object(), new object(), new object(), new object() };
            var two = SlotEntries.First(four, 2);
            T.Check(two.Length == 2 && two[0] == four[0] && two[1] == four[1], "the first two");
            T.Check(four.Length == 4 && four.All(e => e != null), "the four are untouched");
            T.Check(SlotEntries.First(two, 2) == two, "two of two");
            T.Check(SlotEntries.Widen(two, 4, () => new object())[1] == four[1], "and wide again after it was read");
        }
    }
}

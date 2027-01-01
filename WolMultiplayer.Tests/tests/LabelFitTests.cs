// Level summary with three and four players: the names of the rows beside the columns.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LabelFitTests
    {
        // Pixels at 1280x720 with four players: the panel begins at 358, the first column at 627, the names are around 512.
        private const float Left = 366f, Right = 621f, Middle = 512f;

        // The widest row of each language, from the game's own texts and fonts; the German one is 329 wide in layout-4 of 2026-12-27.
        [Test]
        private static void TheWidestRowOfEveryLanguageFits()
        {
            foreach (var (language, width, moves, smaller) in new[]
            {
                ("English", 188f, false, false), ("Japanese", 172f, false, false), ("Chinese", 86f, false, false), ("Korean", 130f, false, false),
                ("French", 214f, false, false), ("Russian", 203f, false, false), ("Spanish", 269f, true, true), ("German", 329f, true, true),
            })
            {
                float scale = LabelFit.Scale(Left, Right, width), middle = LabelFit.Middle(Left, Right, Middle, width * scale);
                T.Check(middle + width * scale / 2f <= Right + 0.01f, language + " runs into the numbers");
                T.Check(middle - width * scale / 2f >= Left - 0.01f, language + " leaves the panel");
                T.Check(scale > 0.75f, language + " is too small to read");
                T.Equal(moves, middle != Middle, language + ": moves");
                T.Equal(smaller, scale < 1f, language + ": smaller");
            }
        }

        [Test]
        private static void ItOnlyMovesAsFarAsItMust()
        {
            T.Equal(501f, LabelFit.Middle(Left, Right, Middle, 240f), "to the edge of the numbers");
            T.Equal(486f, LabelFit.Middle(Left, Right, 300f, 240f), "from the other side");
            T.Equal(1f, LabelFit.Scale(Left, Right, 240f), "and keeps its size");
            T.Equal(1f, LabelFit.Scale(Left, Left, 240f), "not laid out yet");
        }
    }
}

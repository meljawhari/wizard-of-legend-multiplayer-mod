// Level summary: the rows in windows of every shape, with and without the bonus row.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RowPlacesTests
    {
        // Measured in the pictures of playthrough-hard: 1024x768 (2026-12-28_06-41-42) and 1398x586 (2026-12-28_07-15-55). The lines are 0.0252 of the width
        // apart and their letters 0.013 high; the rest are parts of the height.
        private const float Step = 0.0252f, Letter = 0.013f, First = 0.405f, Bonus = 0.647f, Total = 0.713f, Bottom = 0.77f;

        private static bool In(float width, float height, bool bonus, out float first, out float step, out float size, out float own)
        {
            own = Step * width;
            first = First * height;
            return RowPlaces.Squeeze(first, first + 4 * own, 5, bonus ? Bonus * height : (float?)null, Total * height, Bottom * height, out step, out size);
        }

        [Test]
        private static void TheUsualWindowsStayAsTheGameMadeThem()
        {
            foreach (var (width, height) in new[] { (1024f, 768f), (1280f, 800f), (1280f, 720f), (1920f, 1080f), (640f, 360f) })
                foreach (bool bonus in new[] { false, true })
                    T.Check(!In(width, height, bonus, out _, out float step, out float size, out float own) && System.Math.Abs(step - own) < 0.01f && size == 1f, $"{width}x{height}, bonus {bonus}");
            T.Check(!In(1398f, 586f, false, out _, out _, out _, out _), "without the bonus a wide one has room");
        }

        [Test]
        private static void NoRowLiesOnAnotherInAWideWindow()
        {
            foreach (var (width, height) in new[] { (1398f, 586f), (2160f, 1080f), (2560f, 1080f), (3440f, 1440f), (3840f, 1080f), (5120f, 1440f), (5120f, 1000f) })
                foreach (bool bonus in new[] { false, true })
                {
                    string what = $"{width}x{height}, bonus {bonus}";
                    int rows = bonus ? 7 : 6;
                    if (!In(width, height, bonus, out float first, out float step, out float size, out float own))
                    {
                        T.Check(!bonus && Total * height - (first + 4 * own) >= own, what + ": left as it is, though it is crowded");
                        continue;
                    }
                    T.Check(step > 1.2f * size * Letter * width, what + ": rows touch");
                    T.Check(first + (rows - 1) * step <= Bottom * height + 0.01f, what + ": leaves the panel");
                    T.Check(size > 0.6f && size <= 1f, what + ": too small to read");
                }
        }

        [Test]
        private static void TheTotalStaysWhereItIsAsLongAsThereIsRoom()
        {
            T.Check(In(1398f, 586f, true, out float first, out float step, out float size, out _), "crowded");
            T.Check(System.Math.Abs(first + 6 * step - Total * 586f) < 0.01f && size == 1f, "the total has not moved, and the letters are as large as before");
            T.Check(!RowPlaces.Squeeze(0f, 0f, 5, 0f, 0f, 0f, out _, out _) && !RowPlaces.Squeeze(5f, 5f, 1, null, 9f, 9f, out _, out _), "not laid out yet, or a single line");
        }
    }
}

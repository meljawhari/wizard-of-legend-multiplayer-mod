// The rounds won in versus, beside the health bar of whoever won them.
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class ScorePlacesTests
    {
        // In units of the bars' canvas, 480 wide in every window: seen in pictures. A friend's frame is 0.75 of the own one.
        private static readonly ScreenBox Own = new ScreenBox(17f, 21f, 97f, 40f);
        private static ScreenBox Friend(int row)
        {
            float top = FriendRows.TopOf(row, 19f) + FriendRows.NameLine;
            return new ScreenBox(403f, top, 463f, top + 19f * FriendRows.Scale);
        }

        [Test]
        private static void AsManyPlacesAsRoundsWinTheMatch()
        {
            T.Equal("2", ScorePlaces.Count(3, 0).ToString(), "best of three");
            T.Equal("3", ScorePlaces.Count(5, 1).ToString(), "best of five");
            T.Equal("7", ScorePlaces.Count(40, 0).ToString(), "not past the middle of the screen");
            T.Equal("3", ScorePlaces.Count(3, 3).ToString(), "a win is never left out");
        }

        [Test]
        private static void TheFirstWinIsNextToTheBar()
        {
            T.Check(ScorePlaces.Begin(0, true, 3) == 0f && ScorePlaces.Begin(2, true, 3) > 0.6f, "own: from the left");
            T.Check(ScorePlaces.Begin(2, false, 3) == 0f && ScorePlaces.Begin(0, false, 3) > 0.6f, "a friend's: from the right");
        }

        [Test]
        private static void FourRowsWithTheMostPlacesStayBesideTheirBarsAndApart()
        {
            ScreenBox own = ScorePlaces.Row(Own, true, ScorePlaces.Most);
            T.Check(own.Left > Own.Right && own.Left - Own.Right < 5f && own.Top > Own.Top && own.Bottom < Own.Bottom, "beside the own bar");
            for (int row = 0; row < 3; row++)
            {
                ScreenBox bar = Friend(row), at = ScorePlaces.Row(bar, false, ScorePlaces.Most);
                T.Check(at.Right < bar.Left && bar.Left - at.Right < 5f && at.Top > bar.Top && at.Bottom < bar.Bottom, "beside the bar of row " + row);
                T.Check(!at.Overlaps(own) && at.Left > 240f && own.Right < 240f, "each on its half of the screen, row " + row);
                T.Check(System.Math.Abs(at.Height - own.Height) < 0.1f && System.Math.Abs(at.Width - 7f * at.Height) < 0.1f, "round, and as large as the own, row " + row);
                if (row > 0) T.Check(!at.Overlaps(ScorePlaces.Row(Friend(row - 1), false, ScorePlaces.Most)), "apart, row " + row);
            }
        }
    }
}

using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LatestNewsTests
    {
        // As PlayerStateSync.ClientApply: true if none was lacking since the last picture.
        private static bool Shows(LatestNews waiting, StreamOrder shown)
        {
            var passed = new List<byte[]>();
            var newest = waiting.Take(passed);
            bool gapless = true;
            foreach (var one in passed) gapless &= shown.IsNewer(one) && shown.IsNext;
            return newest != null && shown.IsNewer(newest) && shown.IsNext && gapless;
        }

        // slow-guest 2026-12-30_13-18-53: 60 news a second and 15 pictures. Three of four counted as lost, and a cast that the host had refused struck.
        [Test]
        private static void NewsThatAPicturePassesOverAreNotLost()
        {
            var waiting = new LatestNews();
            var shown = new StreamOrder();
            ushort number = 65530; // over the end of the numbers too
            shown.IsNewer(System.BitConverter.GetBytes(number));
            for (int picture = 0; picture < 6; picture++)
            {
                for (int i = 0; i < 4; i++) waiting.Came(System.BitConverter.GetBytes(++number));
                T.Check(Shows(waiting, shown), $"picture {picture}: all four came");
            }
            for (int lost = 0; lost < 4; lost++)
            {
                for (int i = 0; i < 4; i++)
                {
                    number++;
                    if (i != lost) waiting.Came(System.BitConverter.GetBytes(number));
                }
                bool all = Shows(waiting, shown);
                T.Check(lost == 3 ? all : !all, $"the one of place {lost} was lost"); // the last one is missed only with the next picture
            }
            waiting.Came(System.BitConverter.GetBytes(++number));
            T.Check(!Shows(waiting, shown), "now it is");
        }

        [Test]
        private static void OnlyTheNewestIsShownAndNothingStays()
        {
            var waiting = new LatestNews();
            T.Check(waiting.Take() == null && waiting.Waiting == null, "nothing came");
            byte[] first = { 1, 0 }, second = { 2, 0 };
            waiting.Came(first);
            waiting.Came(second);
            var passed = new List<byte[]> { first, first };
            T.Check(ReferenceEquals(second, waiting.Waiting) && ReferenceEquals(second, waiting.Take(passed)), "the newest");
            T.Check(passed.Count == 1 && ReferenceEquals(first, passed[0]), "the one before it beside it");
            T.Check(waiting.Take(passed) == null && passed.Count == 0, "each once");
            for (int i = 0; i < 1000; i++) waiting.Came(first);
            waiting.Take(passed);
            T.Equal(LatestNews.Most, passed.Count, "a loading screen does not gather them for ever");
            waiting.Came(first);
            waiting.Came(second);
            waiting.Clear();
            T.Check(waiting.Waiting == null && waiting.Take(passed) == null && passed.Count == 0, "the session is over");
        }
    }
}

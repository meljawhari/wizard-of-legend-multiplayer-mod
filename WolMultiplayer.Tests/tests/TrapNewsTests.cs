// Network/TrapNews.cs
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TrapNewsTests
    {
        private static List<TrapGroup> On(params int[] rooms) => rooms.Select(r => new TrapGroup { Room = (ushort)r }).ToList();
        private static string Rooms(TrapNews news) => string.Join(",", news.Wanted.Select(g => g.Room.ToString()).ToArray());

        // rooms-lightning-1 2026-12-27_22-52-11, 103.9 s: on and off again 6 ms later. Both lists came within one frame.
        [Test]
        private static void OnAndOffInOneFrameIsShownAsBoth()
        {
            var news = new TrapNews();
            news.Hear(On(7));
            news.Hear(On());
            news.Next(false);
            T.Check(news.IsOpen && news.HasMore && Rooms(news) == "7", "first it goes on");
            news.Done();
            news.Next(false);
            T.Check(news.IsOpen && !news.HasMore && Rooms(news) == "", "in the next picture it goes off");
            news.Done();
            news.Next(false);
            T.Check(!news.IsOpen, "then nothing is left");
        }

        [Test]
        private static void OfWhatHappenedBeforeOnlyTheEndCounts()
        {
            var news = new TrapNews();
            news.Hear(On(1));
            news.Hear(On(1, 2));
            news.Hear(On(2));
            news.Next(true);
            T.Check(news.IsOpen && !news.HasMore && Rooms(news) == "2", Rooms(news));
        }

        [Test]
        private static void ANewFloorShowsTheSameListAgain()
        {
            var news = new TrapNews();
            news.Hear(On(3));
            news.Next(false);
            news.Done();
            news.Reopen();
            news.Next(false);
            T.Check(news.IsOpen && Rooms(news) == "3", "again");
            news.Clear();
            T.Check(!news.IsOpen && !news.HasMore && Rooms(news) == "", "cleared");
        }

        [Test]
        private static void AfterALongHangTheOldestAreLeftOutAndTheLastStays()
        {
            var news = new TrapNews();
            for (int i = 0; i < 3 * TrapNews.MostWaiting; i++) news.Hear(On(i));
            int shown = 0;
            while (news.HasMore) { news.Next(false); shown++; }
            T.Check(shown == TrapNews.MostWaiting && Rooms(news) == (3 * TrapNews.MostWaiting - 1).ToString(), $"{shown} shown, last {Rooms(news)}");
        }
    }
}

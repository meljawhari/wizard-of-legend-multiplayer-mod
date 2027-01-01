// Guest: numbers over an enemy that does not stand on this screen yet.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EarlyNewsTests
    {
        // fault-lossy-5 2026-12-27_15-53-46, 36.4 s: 7, 10 and 8 over a mage that stood there 0.13 s later.
        [Test]
        private static void TheyAreShownInOrderWhenItStandsThere()
        {
            var news = new EarlyNews<int>();
            news.Add(7, 1f);
            news.Add(10, 1.06f);
            T.Equal(0, news.Take(1.1f, _ => Arrival.ToCome).Count, "not yet");
            news.Add(8, 1.11f);
            T.Equal("7 10 8", string.Join(" ", news.Take(1.2f, _ => Arrival.Here)), "all, in order");
            T.Equal(0, news.Count, "and only once");
        }

        [Test]
        private static void TheyDoNotWaitForever()
        {
            var news = new EarlyNews<int>();
            news.Add(1, 1f);
            news.Add(2, 1.4f);
            T.Equal(0, news.Take(2.1f, _ => Arrival.ToCome).Count, "nothing to show");
            T.Equal(1, news.Count, "the older one waited too long");
            T.Equal(0, news.Take(2.2f, _ => Arrival.Gone).Count, "the enemy is gone");
            T.Equal(0, news.Count, "so is its number");
            for (int i = 0; i < EarlyNews<int>.Most + 5; i++) news.Add(i, 3f);
            T.Equal(EarlyNews<int>.Most, news.Count, "not more than that");
        }

        [Test]
        private static void SomeAreHereWhileOthersWait()
        {
            var news = new EarlyNews<int>();
            for (int i = 1; i <= 5; i++) news.Add(i, 1f);
            Arrival Where(int i) => i == 1 || i == 4 ? Arrival.Here : i == 2 || i == 5 ? Arrival.ToCome : Arrival.Gone;
            T.Equal("1 4", string.Join(" ", news.Take(1.1f, Where)), "those that are here");
            T.Equal("2 5", string.Join(" ", news.Take(1.2f, _ => Arrival.Here)), "3 is gone, the others waited");
            T.Equal(0, news.Take(1.3f, _ => Arrival.Here).Count, "none is left");
        }

        [Test]
        private static void EachIsTriedInOrderUntilItsTimeIsOver()
        {
            var news = new EarlyNews<int>(wait: 1f, most: 3);
            news.Add(1, 1f);
            news.Add(2, 1f, 0.5f);
            news.Add(3, 1f);
            news.Add(4, 1f);
            var tried = new List<int>();
            var lost = new List<int>();
            news.Show(1.1f, n => { tried.Add(n); return n == 1; }, lost.Add);
            T.Equal("1 2 3", string.Join(" ", tried), "in order, and no fourth");
            T.Check(news.Count == 2 && lost.Count == 0, "one shown, two wait");
            news.Show(1.5f, _ => false, lost.Add);
            T.Equal("2", string.Join(" ", lost), "its own time was shorter");
            news.Show(9f, _ => true, lost.Add);
            T.Check(news.Count == 0 && lost.Count == 1, "tried once more, however late");
        }

        [Test]
        private static void ShowingOneCanStopTheRestOrDropThem()
        {
            var news = new EarlyNews<int>();
            for (int i = 1; i <= 4; i++) news.Add(i, 1f);
            news.Show(1f, _ => true, enough: () => true);
            T.Equal(3, news.Count, "only the first");
            news.Show(1f, n => { news.Drop(other => other == 3); return n != 2; });
            T.Check(news.Count == 1 && news.Has(n => n == 2), "2 waits on, 3 was dropped, 4 is shown");
            T.Throws<System.InvalidOperationException>(() => news.Show(1f, _ => throw new System.InvalidOperationException()), "an error");
            T.Equal(0, news.Count, "is not made again in every frame");
        }
    }
}

// Two plants at one place: both must break on every screen, whoever broke them, and if one breaks it must be the same one everywhere.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BrokenPropsTests
    {
        private const ushort Plant = 7, Pot = 8;

        // One screen with some plants at the same place, breaking them as PropSync does. The look of each is its number's last digit, if they are unlike.
        private sealed class Screen
        {
            public readonly BrokenProps Counts = new BrokenProps();
            public readonly List<int> Standing = new List<int>();

            public bool Unlike;

            public Screen(params int[] ids) { Standing.AddRange(ids); }

            private ushort LookOf(int id) => (ushort)(Unlike ? id % 10 : 0);

            public PropBroken Break(int id)
            {
                Standing.Remove(id);
                byte count = Counts.Add(id, Plant, 295f, -249f, LookOf(id), out byte ofLook);
                return new PropBroken { Type = Plant, HomeX = 295f, HomeY = -249f, Count = count, Look = LookOf(id), OfLook = ofLook };
            }

            public void Hear(PropBroken news)
            {
                bool stands = Standing.Exists(id => LookOf(id) == news.Look);
                if (!Counts.Includes(news, stands)) Break(stands ? Standing.Find(id => LookOf(id) == news.Look) : Standing[0]);
            }
        }

        [Test]
        private static void BothOfTwoAtOnePlaceBreak()
        {
            Screen host = new Screen(1, 2), guest = new Screen(11, 12);
            var news = new[] { host.Break(1), host.Break(2) };
            guest.Hear(news[0]);
            T.Equal(1, guest.Standing.Count, "the first");
            guest.Hear(news[1]);
            T.Equal(0, guest.Standing.Count, "the second");
            foreach (var again in news) guest.Hear(again); // sent to a guest that joined again
        }

        [Test]
        private static void TheHostsAnswerToAGuestsReportBreaksNothingMore()
        {
            Screen host = new Screen(1, 2), guest = new Screen(11, 12);
            var report = guest.Break(12);
            host.Hear(report);
            T.Equal(1, host.Standing.Count, "one on the host");
            guest.Hear(new PropBroken { Type = Plant, HomeX = 295f, HomeY = -249f, Count = 1 });
            T.Equal(1, guest.Standing.Count, "the other still stands");
            host.Hear(guest.Break(11));
            T.Equal(0, host.Standing.Count, "both on the host");
        }

        // rooms-earth-2 2026-12-29_22-52-42, 243.2 s: a wide plant of the room and a tall one of the hallway. The host broke the wide one, the guest the tall one.
        [Test]
        private static void TheSameOneOfTwoUnlikeOnesBreaks()
        {
            foreach (int broken in new[] { 1, 2 })
            {
                Screen host = new Screen(1, 2) { Unlike = true }, guest = new Screen(12, 11) { Unlike = true };
                guest.Hear(host.Break(broken));
                T.Equal(13 - broken, guest.Standing[0], "the other one stands on the guest");
                T.Equal(1, guest.Standing.Count, "it alone");
            }
        }

        // Each side breaks another one, and then hears of the other's: "one is broken there" is true on both, and yet one is missing on each.
        [Test]
        private static void EachSideBreaksAnotherOne()
        {
            Screen host = new Screen(1, 2) { Unlike = true }, guest = new Screen(11, 12) { Unlike = true };
            PropBroken hosts = host.Break(1), guests = guest.Break(12);
            host.Hear(guests);
            guest.Hear(hosts);
            T.Equal(0, host.Standing.Count + guest.Standing.Count, "both are broken on both");
        }

        // A name that only one screen has must not break a second one, nor leave the one that was meant.
        [Test]
        private static void ALookThatThisSideDoesNotKnowCountsForNothing()
        {
            var news = new PropBroken { Type = Plant, HomeX = 295f, HomeY = -249f, Count = 1, Look = 99, OfLook = 1 };
            var guest = new Screen(11, 12) { Unlike = true };
            guest.Hear(news);
            T.Equal(1, guest.Standing.Count, "one of them breaks");
            guest.Hear(news);
            T.Equal(1, guest.Standing.Count, "told once more");
        }

        [Test]
        private static void CountsByKindAndPlaceAndOnce()
        {
            var counts = new BrokenProps();
            int Add(int id, ushort type, float x, float y) => counts.Add(id, type, x, y, 0, out _);
            T.Equal(1, Add(1, Plant, 5f, 5f), "first");
            T.Equal(1, Add(1, Plant, 5f, 5f), "the same again");
            T.Equal(2, Add(2, Plant, 5.05f, 5f), "second there");
            T.Equal(1, Add(1, Plant, 5f, 5f), "the first keeps its number");
            T.Equal(1, Add(3, Pot, 5f, 5f), "another kind");
            T.Equal(1, Add(4, Plant, 5.5f, 5f), "another place");
            T.Check(counts.Has(4) && !counts.Has(5), "has");
            counts.Clear();
            T.Check(!counts.Includes(new PropBroken { Type = Plant, HomeX = 5f, HomeY = 5f, Count = 1 }, false), "a new floor");
        }
    }
}

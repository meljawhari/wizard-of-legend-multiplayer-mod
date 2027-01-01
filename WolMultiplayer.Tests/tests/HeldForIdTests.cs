using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // Network/HeldForId.cs: news that came before the thing that it is about had its id.
    internal static class HeldForIdTests
    {
        private static string Delivered(HeldForId<string> held, float now, params int[] there)
        {
            var got = new List<string>();
            held.Deliver(now, (id, news) =>
            {
                if (System.Array.IndexOf(there, id) < 0) return false;
                got.Add(news);
                return true;
            });
            return string.Join(",", got.ToArray());
        }

        [Test]
        private static void WaitsForItsThingAndKeepsTheOrder()
        {
            var held = new HeldForId<string>();
            held.Add(5, "a", 10f);
            held.Add(6, "b", 10f);
            held.Add(5, "c", 10.1f);
            T.Check(held.Waits(5) && !held.Waits(7), "who waits");
            T.Equal("", Delivered(held, 10.2f), "nothing is there");
            T.Equal("a,c", Delivered(held, 10.3f, 5), "both of the one that is there");
            T.Equal("b", Delivered(held, 10.4f, 5, 6), "the other");
            T.Equal("", Delivered(held, 10.4f, 5, 6), "once");
        }

        [Test]
        private static void OneWhoseTakerThrowsIsNotTriedAgain()
        {
            var held = new HeldForId<string>();
            held.Add(5, "bad", 10f);
            held.Add(6, "good", 10f);
            int tries = 0;
            for (int i = 0; i < 3; i++)
                try
                {
                    held.Deliver(10.1f, (id, news) =>
                    {
                        if (id != 5) return false;
                        tries++;
                        throw new System.InvalidOperationException();
                    });
                }
                catch (System.InvalidOperationException) { }
            T.Check(tries == 1 && !held.Waits(5), tries + " tries");
            T.Equal("good", Delivered(held, 10.2f, 5, 6), "the one behind it still comes");
        }

        [Test]
        private static void GivenUpAfterAWhileAndBounded()
        {
            var held = new HeldForId<string>();
            held.Add(5, "old", 10f);
            T.Equal("", Delivered(held, 10.6f), "too late");
            T.Equal("", Delivered(held, 10.6f, 5), "gone");
            for (int i = 0; i < 100; i++) held.Add(i, "n" + i, 20f);
            T.Check(!held.Waits(0) && held.Waits(99), "the oldest make room");
            held.Clear();
            T.Check(!held.Waits(99), "cleared");
        }
    }
}

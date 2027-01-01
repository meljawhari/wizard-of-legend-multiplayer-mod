using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NewsAfterCallTests
    {
        private static readonly List<string> _told = new List<string>();

        /// <summary>A call of the game as Harmony wraps it: the finalizer runs in any case.</summary>
        private static void Call(NewsAfterCall<string> news, Func<bool> guestThere, Action body)
        {
            bool counted = news.Begins(guestThere());
            try { body(); }
            finally { news.IsDone(counted, guestThere(), _told.Add); }
        }

        private static void Spawn(NewsAfterCall<string> news, string name)
        {
            if (news.Runs) news.Waits(name);
            else _told.Add(name);
        }

        [Test]
        private static void TheOnlyGuestDropsOutDuringTheCall()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            bool there = true;
            Call(news, () => there, () => { Spawn(news, "clone"); there = false; });
            T.Check(!news.Runs, "counted down though nobody is there");
            T.Equal(0, _told.Count, "nobody to tell");
            there = true;
            Spawn(news, "later");
            T.Equal("later", string.Join(" ", _told.ToArray()), "the guest is back: a later enemy is told at once, the old news is not told again");
            Call(news, () => there, () => Spawn(news, "clone 2"));
            T.Equal("later clone 2", string.Join(" ", _told.ToArray()), "and so is one from the next call");
        }

        [Test]
        private static void AGuestWhoComesDuringTheCallChangesNothing()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            bool there = false;
            Call(news, () => there, () => { there = true; Spawn(news, "clone"); });
            T.Check(!news.Runs, "was not counted, so is not counted down");
            T.Equal("clone", string.Join(" ", _told.ToArray()), "told at once");
        }

        [Test]
        private static void OneCallInAnother()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            Call(news, () => true, () =>
            {
                Spawn(news, "a");
                Call(news, () => true, () => Spawn(news, "b"));
                T.Equal(0, _told.Count, "the outer one still runs");
                Spawn(news, "c");
            });
            T.Equal("a b c", string.Join(" ", _told.ToArray()), "in their order");
            T.Check(!news.Runs, "both are over");
        }

        [Test]
        private static void TheGuestDropsOutInTheInnerCall()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            bool there = true;
            Call(news, () => there, () => Call(news, () => there, () => { Spawn(news, "a"); there = false; }));
            T.Check(!news.Runs, "both are counted down");
            T.Equal(0, _told.Count, "nobody to tell");
        }

        [Test]
        private static void TheCallThrows()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            try
            {
                Call(news, () => true, () => { Spawn(news, "a"); throw new InvalidOperationException(); });
            }
            catch (InvalidOperationException) { }
            T.Check(!news.Runs, "counted down");
            T.Equal("a", string.Join(" ", _told.ToArray()), "what was made before the error is there, so it is told");
        }

        [Test]
        private static void TheSessionEndsDuringTheCall()
        {
            _told.Clear();
            var news = new NewsAfterCall<string>();
            Call(news, () => true, () => { Spawn(news, "a"); news.Clear(); });
            T.Check(!news.Runs, "not below nothing");
            T.Equal(0, _told.Count, "news of the old session");
            Call(news, () => true, () => Spawn(news, "b"));
            T.Equal("b", string.Join(" ", _told.ToArray()), "the next session counts from the start");
        }
    }
}

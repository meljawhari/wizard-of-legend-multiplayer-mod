// How often the scene is searched for the shots that the host's news is about.
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SharedSearchTests
    {
        private static int _searches;
        private static string[] _scene = new string[0];

        private static SharedSearch<string> New(params string[] scene)
        {
            _searches = 0;
            _scene = scene;
            return new SharedSearch<string>(() => { _searches++; return _scene; });
        }

        [Test]
        private static void ManyThatWaitShareAFewSearches()
        {
            var search = New();
            search.Soon();
            for (int frame = 0; frame < 144; frame++)
            {
                float now = 10f + frame / 144f;
                search.Frame(now);
                for (int waiting = 0; waiting < 32; waiting++) search.Look(now);
                if (frame == 0) T.Equal(1, _searches, "at arrival");
            }
            T.Check(_searches >= 8 && _searches <= 10, _searches + " searches in a second");
        }

        [Test]
        private static void WhoMustSeeAllKnowsWhenNobodyLooks()
        {
            var search = New("a");
            search.Frame(10f);
            T.Check(search.Looks, "the first frame");
            search.Look(10f);
            T.Check(search.Looks, "and what it found counts for the whole frame");
            search.Frame(10.01f);
            T.Check(!search.Looks, "not again yet: finding none means nothing");
            search.Soon();
            search.Frame(10.02f);
            T.Check(search.Looks, "something new waits");
        }

        // playthrough-air 2026-12-28_12-45-02: the room of the last boss duel, and with it three wizards, was still named in the next run.
        // nothing-left-behind 2026-12-28_16-03-16: a search made after the last scene, so never due, was due once a session had gone by.
        [Test]
        private static void ASearchThatASessionUsedIsNotLeftOver()
        {
            New();
            var made = SessionResidue.Memory(typeof(SharedSearch).Assembly);
            SharedSearch.ForgetAll(); // the scenes of a session
            var after = SessionResidue.Memory(typeof(SharedSearch).Assembly, null, null, new[] { new SessionResidue.Span { From = 0, To = 100 } });
            var left = SessionResidue.Of(after, made);
            T.Check(left.Count == 0, string.Join("; ", left.ToArray()));
        }

        // playthrough-air 2026-12-28_12-45-02: the room of the last boss duel, and with it three wizards, was still named in the next run.
        [Test]
        private static void WhatWasFoundGoesWithItsScene()
        {
            var search = New("a room", "another");
            search.Frame(10f);
            search.Look(10f);
            _scene = new[] { "the next room" };
            SharedSearch.ForgetAll();
            T.Equal("the next room", string.Join(", ", search.Look(10f)), "in the frame of the new scene");
            T.Equal(2, _searches, "searched anew");
        }

        [Test]
        private static void NewsIsLookedUpAtOnce()
        {
            var search = New("a");
            search.Frame(10f);
            T.Equal(1, search.Look(10f).Length, "the first");
            search.Frame(10.01f);
            T.Equal(0, search.Look(10.01f).Length, "not again yet");
            search.Soon();
            T.Equal(0, search.Look(10.01f).Length, "from the next frame");
            search.Frame(10.02f);
            T.Equal(1, search.Look(10.02f).Length, "something new");
            search.Frame(10.03f);
            search.Look(10.03f);
            T.Equal(2, _searches, "once for each");
        }

        // The second eraser exists only once the first has caught somebody, and both messages can come together.
        [Test]
        private static void WhatOneOfThemMadeIsSeenInTheSameFrame()
        {
            var search = New("first");
            search.Frame(10f);
            search.Look(10f);
            _scene = new[] { "first", "second" };
            T.Equal(1, search.Look(10f).Length, "one search for a frame");
            search.Changed();
            T.Equal(2, search.Look(10f).Length, "both");
        }

        // While nobody asks, as when the target of the news is not known here yet, its turn is kept.
        [Test]
        private static void ATurnThatNobodyUsedIsKept()
        {
            var search = New("a");
            search.Frame(10f);
            search.Look(10f);
            search.Soon();
            search.Frame(10.01f);
            search.Frame(10.02f);
            T.Equal(1, search.Look(10.02f).Length, "still at once");
            search.Frame(10.03f);
            T.Equal(1, search.LookNow().Length, "for the log, whatever the time is");
        }
    }
}

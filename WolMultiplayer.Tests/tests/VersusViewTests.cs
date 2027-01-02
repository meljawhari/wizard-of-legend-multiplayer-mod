using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // Package VERSUSWATCH: whom the camera counts in versus, and whom a fallen player watches.
    internal static class VersusViewTests
    {
        private const float Aspect = 16f / 9f, GameSize = 7f, Later = VersusView.GlideSec + 0.01f;
        private static readonly VersusView.Picture Games = new VersusView.Picture { X = 50f, Y = 50f, Size = GameSize };

        private static VersusView.Wizard[] Four(params float[] places)
        {
            var all = new VersusView.Wizard[4];
            for (int i = 0; i * 2 < places.Length; i++) all[i] = new VersusView.Wizard { Here = true, Lives = true, X = places[i * 2], Y = places[i * 2 + 1] };
            return all;
        }

        private static void Near(float expected, float actual, string what, float by = 0.01f) =>
            T.Check(Math.Abs(expected - actual) <= by, $"{what}: {actual}, expected {expected}");

        // Long enough for any glide to be over.
        private static VersusView.Picture Rests(VersusView view, VersusView.Wizard[] all, int own, ref float now, bool runs = true, bool duel = false)
        {
            view.Look(all, own, runs, duel, Games, Aspect, now);
            return view.Look(all, own, runs, duel, Games, Aspect, now += Later);
        }

        [Test]
        private static void WithTwoPlayersAllIsAsItWas()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 20f, 0f);
            float now = 1f;
            var both = view.Look(all, 0, true, false, Games, Aspect, now);
            Near(7f, both.X, "65 % toward the own wizard");
            Near(8.4f, both.Size, "the game's zoom");
            all[0].Lives = false;
            var fallen = view.Look(all, 0, true, false, Games, Aspect, now + 0.01f);
            Near(7f, fallen.X, "the own body counts as before");
            Near(8.4f, fallen.Size, "and so does the zoom");
            T.Check(!view.Watches && !view.MayChoose, "nothing to choose");
            all[0].Lives = true;
            all[1].Lives = false;
            var won = view.Look(all, 0, true, false, Games, Aspect, now + 0.02f);
            Near(0f, won.X, "at once, as before");
            Near(8.4f, won.Size, "the zoom counts the body, as before");
        }

        [Test]
        private static void TheOwnBodyCountsForNothing()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 40f, 0f, 44f, 6f);
            float now = 1f;
            Rests(view, all, 0, ref now);
            all[0].Lives = false;
            var picture = Rests(view, all, 0, ref now);
            T.Check(view.Watches, "it watches");
            Near(42f, picture.X, "the middle of those who live");
            Near(3f, picture.Y, "the middle of those who live");
            Near(GameSize, picture.Size, "they are close to each other: the game's own size");
        }

        [Test]
        private static void EverybodyWhoLivesIsInThePicture()
        {
            foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 21f / 9f })
                foreach (var all in new[] { Four(0f, 0f, 40f, 0f, 0f, 30f, 5f, 2f), Four(0f, 0f, -30f, 12f, 35f, -9f, 34f, 9f), Four(9f, 9f, 0f, -25f, 1f, 25f) })
                {
                    var view = new VersusView(4);
                    all[0].Lives = false;
                    view.Look(all, 0, true, false, Games, aspect, 1f);
                    var picture = view.Look(all, 0, true, false, Games, aspect, 1f + Later);
                    for (int slot = 1; slot < 4; slot++)
                        if (all[slot].Here)
                            T.Check(Math.Abs(all[slot].X - picture.X) < picture.Size * aspect - 1f && Math.Abs(all[slot].Y - picture.Y) < picture.Size - 1f, $"slot {slot} at {aspect}");
                }
        }

        [Test]
        private static void AnotherBodyCountsForNobody()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 10f, 0f, 60f, 0f);
            float now = 1f;
            Near(25.2f, Rests(view, all, 0, ref now).Size, "all three");
            all[2].Lives = false;
            var picture = Rests(view, all, 0, ref now);
            Near(3.5f, picture.X, "65 % toward the own wizard");
            Near(GameSize, picture.Size, "the body is 60 units away and does not count");
            T.Check(!view.Watches, "the own wizard lives");
        }

        [Test]
        private static void NothingJumps()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 40f, 0f, 44f, 20f);
            float now = 1f;
            var before = Rests(view, all, 0, ref now);
            void Step(Action change, string what)
            {
                change();
                float most = 0f;
                for (int i = 0; i < 60; i++)
                {
                    var next = view.Look(all, 0, true, false, Games, Aspect, now += 0.016f);
                    most = Math.Max(most, Math.Max(Math.Abs(next.X - before.X), Math.Max(Math.Abs(next.Y - before.Y), Math.Abs(next.Size - before.Size))));
                    before = next;
                }
                T.Check(most < 2.5f, $"{what}: {most} units in one frame");
            }
            Step(() => all[0].Lives = false, "the own death");
            Step(() => view.Next(all), "one is chosen");
            Step(() => view.Next(all), "the next");
            Step(() => all[2].Lives = false, "that one dies");
            Step(() => { all = Four(20f, 0f, 30f, 0f, 10f, 9f); }, "the next round");
        }

        [Test]
        private static void TheButtonGoesRound()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 10f, 1f, 20f, 2f, 30f, 3f);
            float now = 1f;
            view.Next(all);
            Rests(view, all, 1, ref now);
            view.Next(all);
            T.Equal(VersusView.Everybody, view.Watched, "who is watched"); // who lives has nothing to choose
            all[1].Lives = false;
            Rests(view, all, 1, ref now);
            T.Equal(VersusView.Everybody, view.Watched, "who is watched");
            foreach (int next in new[] { 0, 2, 3, VersusView.Everybody, 0 })
            {
                view.Next(all);
                T.Equal(next, view.Watched, "who is watched");
                var picture = Rests(view, all, 1, ref now);
                if (next >= 0) Near(all[next].X, picture.X, "on the one who is watched");
                if (next >= 0) Near(GameSize, picture.Size, "the game's own size");
            }
        }

        [Test]
        private static void WhenTheWatchedOneDiesItIsTheNextOrAll()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 10f, 0f, 20f, 0f, 30f, 0f);
            float now = 1f;
            all[0].Lives = false;
            Rests(view, all, 0, ref now);
            view.Next(all);
            all[1].Lives = false;
            Rests(view, all, 0, ref now);
            T.Equal(2, view.Watched, "who is watched");
            all[2].Lives = false;
            var last = Rests(view, all, 0, ref now);
            T.Equal(VersusView.Everybody, view.Watched, "who is watched");
            Near(25f, last.X, "the two of the last fight");
            T.Check(!view.MayChoose, "one is left");
        }

        [Test]
        private static void TheLastDeathLeavesThePicture()
        {
            foreach (int own in new[] { 0, 1 }) // one who lies, and the winner
            {
                var view = new VersusView(4);
                var all = Four(0f, 0f, 20f, 0f, 40f, 0f);
                float now = 1f;
                all[0].Lives = false;
                var before = Rests(view, all, own, ref now);
                all[2].Lives = false;
                var after = Rests(view, all, own, ref now);
                Near(before.X, after.X, "the place");
                Near(before.Size, after.Size, "the zoom");
                all[1].Lives = false; // the winner burns to death after it
                Near(before.X, Rests(view, all, own, ref now).X, "nobody lives");
            }
        }

        [Test]
        private static void AWatchedWinnerStaysWatched()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 20f, 0f, 40f, 0f);
            float now = 1f;
            all[0].Lives = false;
            Rests(view, all, 0, ref now);
            view.Next(all);
            all[2].Lives = false;
            Near(20f, Rests(view, all, 0, ref now).X, "the winner");
            T.Equal(1, view.Watched, "who is watched");
        }

        [Test]
        private static void WithTheNextRoundAllIsAsUsual()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 20f, 0f, 40f, 0f);
            float now = 1f;
            var usual = Rests(view, all, 0, ref now);
            all[0].Lives = false;
            Rests(view, all, 0, ref now);
            view.Next(all);
            all[0].Lives = true;
            var again = Rests(view, all, 0, ref now);
            Near(usual.X, again.X, "the place");
            Near(usual.Size, again.Size, "the zoom");
            T.Check(!view.Watches, "it plays");
            T.Equal(VersusView.Everybody, view.Watched, "who is watched");
        }

        [Test]
        private static void WhoLeavesWhileOthersLieChangesNoRule()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 20f, 0f, 40f, 0f);
            float now = 1f;
            all[0].Lives = false;
            Rests(view, all, 0, ref now);
            all[2] = default;
            Near(20f, Rests(view, all, 0, ref now).X, "not back to the own body");
            T.Check(view.Watches, "still");
        }

        [Test]
        private static void WhoJoinsInTheMiddleWatchesToo()
        {
            var view = new VersusView(4);
            var all = Four(0f, 0f, 40f, 0f);
            float now = 1f;
            var picture = Rests(view, all, 2, ref now);
            Near(20f, picture.X, "the middle");
            T.Check(picture.Size > 12f, $"both are seen: {picture.Size}");
            view.Next(all);
            Near(0f, Rests(view, all, 2, ref now).X, "the first one");
            view.Clear();
            Near(50f, Rests(view, all, 2, ref now, runs: false).X, "no round runs: what the game shows");
            T.Check(!view.Watches, "nobody to watch");
        }

        [Test]
        private static void InTheDuelAfterABossItIsTheMiddleOfAllWhoLive()
        {
            var view = new VersusView(4);
            var two = Four(0f, 0f, 20f, 0f);
            float now = 1f;
            Near(50f, Rests(view, two, 0, ref now, duel: true).X, "with two what the game shows");
            view.Clear();
            var all = Four(0f, 0f, 30f, 0f, 60f, 0f, 90f, 0f);
            all[3].Lives = false;
            var picture = Rests(view, all, 0, ref now, duel: true);
            Near(30f, picture.X, "the middle of the three");
            Near(25.2f, picture.Size, "without the body");
            float size = view.SizeAfter(GameSize, now);
            Near(25.2f, size, "over: the zoom begins to glide back");
            Near(GameSize, view.SizeAfter(GameSize, now + Later), "and is back");
            Near(GameSize, view.SizeAfter(GameSize, now + 2f * Later), "and stays");
        }

        [Test]
        private static void TheLineNamesWhoIsWatched()
        {
            T.Equal("Watching everyone.\nPress E to watch one player", WatchWords.Of("", "E"), "the line");
            T.Equal("Watching Anna.\nPress Y to switch", WatchWords.Of("Anna", "Y"), "the line");
            T.Equal("Watching Anna", WatchWords.Of("Anna", ""), "the line");
        }
    }
}

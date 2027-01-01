// Shots that are held before their Start, which sets their clocks anew (a friend's Frost Fan, playthrough-earth 2026-12-30_14-49-56, 1122.4 s).
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EarlyTimeTests
    {
        private static bool Is(float a, float b) => Math.Abs(a - b) < 0.001f;

        [Test]
        private static void WhatAShotGotBeforeItsStartIsGivenAgainOnce()
        {
            var early = new EarlyTime();
            early.Add(7, 0.12f, 100);
            early.Add(7, -0.05f, 100);
            early.Add(8, 0.12f, 100);
            T.Check(Is(early.Take(7, 101), 0.07f), "all of it together");
            T.Check(early.Take(7, 101) == 0f, "and only once");
            T.Check(Is(early.Take(8, 101), 0.12f), "each shot its own");
        }

        [Test]
        private static void AFlightThatEndedBeforeItsStartIsOverWhateverTimeItWasGiven()
        {
            var early = new EarlyTime();
            early.Add(7, 0.12f, 100);
            early.Add(7, EarlyTime.Over, 100);
            early.Add(7, 0.12f, 100);
            early.Add(8, 0.12f, 100);
            T.Check(EarlyTime.IsOver(early.Take(7, 101)), "over it stays");
            T.Check(!EarlyTime.IsOver(early.Take(8, 101)), "and only that one");
            early.Add(7, EarlyTime.Over, 200);
            T.Check(!EarlyTime.IsOver(early.Take(7, 202)), "a shot that comes up again later flies");
        }

        [Test]
        private static void AnOlderNoteIsOfAShotThatHadItsStart()
        {
            var early = new EarlyTime();
            early.Add(7, 0.12f, 100);
            T.Check(early.Take(7, 102) == 0f, "two frames later no Start is due any more");
            early.Add(7, 0.12f, 200);
            early.Add(8, 0.12f, 210);
            T.Check(early.Take(7, 210) == 0f, "nor if another was noted since");
            T.Check(early.Take(9, 210) == 0f, "one of which nothing was noted");
        }
    }
}

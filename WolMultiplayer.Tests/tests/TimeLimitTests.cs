// A time between two screens is judged by a limit of named parts: AutoTest/TimeLimit.cs.
using System;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class TimeLimitTests
    {
        private static bool Refuses(Action what)
        {
            try { what(); }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { return true; }
            return false;
        }

        [Test]
        private static void TheLimitIsTheSumOfItsPartsAndNamesThem()
        {
            var limit = new TimeLimit().And("for the way", 15f).And("a picture there", 17f);
            T.Equal("at most 32 ms: 15 for the way, 17 a picture there", limit.ToString(), "what the verdict says");
            foreach (var (ms, holds) in new[] { (0f, true), (32f, true), (32.1f, false), (-32f, true), (-32.1f, false) })
                T.Equal(holds, limit.Holds(ms), $"{ms} ms");
        }

        [Test]
        private static void LongPicturesMakeRoomAndShortOnesDoNot()
        {
            var stream = TimeLimit.OfTheStream();
            T.Check(!stream.And("two pictures there", 33f).Holds(100f), "100 ms are too late on a quick computer");
            T.Check(stream.And("two pictures there", 90f).Holds(100f), "and right after two long pictures");
            T.Equal("at most 48 ms: 33 until it is sent, 15 for the way", stream.ToString(), "a part more is a limit of its own");
        }

        [Test]
        private static void WhatIsNoPartIsRefused()
        {
            T.Check(Refuses(() => new TimeLimit().Holds(1f)), "no part");
            T.Check(Refuses(() => new TimeLimit().And(" ", 1f)), "no name");
            foreach (float ms in new[] { -1f, float.NaN, float.PositiveInfinity })
                T.Check(Refuses(() => new TimeLimit().And("a picture", ms)), $"{ms}");
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // The swords of a storm go by the clock, however long the pictures are (OverdueSteps.cs, StormPace.cs, LostTimeSync.SetOnStorm).
    internal static class OverdueStepsTests
    {
        private const int Swords = 100, EveryMs = 20, SmoothMs = 17;

        // When the last sword goes. Of a picture at most 333 ms are counted. standsAt: in which picture the game stands still, and the clock is set on after it if setOn.
        private static int LastAt(IEnumerable<int> pictures, bool makesUp, bool setOn = false)
        {
            int real = 0, counted = 0, taken = 0, last = 0, due = 0, left = Swords;
            float next = EveryMs / 1000f;
            foreach (int ms in pictures)
            {
                real += ms;
                int now = ms < 333 ? ms : 333;
                counted += now;
                next -= now / 1000f;
                while (next <= 0f && left > 0) { next += EveryMs / 1000f; left--; due++; }
                if (setOn && ms > now) next = OverdueSteps.SetOn((ms - now) / 1000f, EveryMs / 1000f, next, ref left, ref due);
                for (int made = 0; makesUp && OverdueSteps.MakesAnother(due, made); made++) { due--; taken++; last = real; }
                if (due > 0) { due--; taken++; last = real; }
            }
            T.Check(taken == Swords, $"{taken} swords");
            return last;
        }

        private static readonly int[] Smooth = Enumerable.Repeat(SmoothMs, 400).ToArray();

        // shots-apart 2026-12-30_00-26-12: 3.8 s on the host, 3.0 s on the guest.
        [Test]
        private static void AStormIsAsLongWhenEveryThirdPictureTakesLong()
        {
            var stutters = Enumerable.Range(1, 400).Select(i => i % 3 == 0 ? 87 : SmoothMs).ToArray();
            int smooth = LastAt(Smooth, true);
            T.Check(LastAt(stutters, false) > smooth + 300, "without it the storm falls behind, else this tests nothing");
            T.Check(LastAt(stutters, true) <= smooth + 100, $"{LastAt(stutters, true)} ms against {smooth}");
        }

        [Test]
        private static void AfterAStandstillTheStormIsWhereItWouldBe()
        {
            var stands = Smooth.ToArray();
            stands[30] = 1200;
            int smooth = LastAt(Smooth, true);
            T.Check(LastAt(stands, true) > smooth + 800, "without setting it on it is behind");
            T.Check(LastAt(stands, true, setOn: true) <= smooth + 50, $"{LastAt(stands, true, setOn: true)} ms against {smooth}");
        }

        [Test]
        private static void NoSwordIsLeftOutAndNotAllComeAtOnce()
        {
            int left = 30, due = 0;
            float next = OverdueSteps.SetOn(1f, 0.02f, 0.01f, ref left, ref due);
            T.Check(left == 0 && due == 30 && next >= 0f, $"{due} due, {left} left");
            left = 30;
            due = 2;
            next = OverdueSteps.SetOn(-0.5f, 0.02f, 0.01f, ref left, ref due);
            T.Check(left == 30 && due == 2 && next > 0.5f, "the host's game stood still: the next one waits for so much longer");
            int made = 0;
            while (OverdueSteps.MakesAnother(50, made)) made++;
            T.Check(made == OverdueSteps.MostAtOnce && !OverdueSteps.MakesAnother(1, 0), "a few in a picture, and the one that is due anyway is the game's");
        }
    }
}

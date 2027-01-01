// Network/VolleyCount.cs: TakeEarly
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EarlyStepTests
    {
        private const float Every = 0.1f, Frame = 1f / 60f;

        // As the game's own clock counts, once per picture.
        private sealed class Clock
        {
            public int Charges, Left;
            public float Due = Every;

            public void Picture(float now)
            {
                if (Left <= 0 || Due > now) return;
                Due += Every;
                Left--;
                Charges++;
            }

            public bool Step() => Charges > 0 && Charges-- > 0;
        }

        // steps-cut-versus 2026-12-29_17-37-48: held for seven frames, the second step made up for, and the dash a picture later.
        [Test]
        private static void OneMadeUpForDoesNotComeOnceMore()
        {
            for (int behind = 1; behind <= 8; behind++)
            {
                var clock = new Clock { Left = 2 }; // the first of three is made
                int made = 1, picture = 0;
                for (; picture < behind; picture++) clock.Picture(picture * Frame);
                if (VolleyCount.TakeEarly(ref clock.Charges, clock.Left, ref clock.Due, Every)) clock.Left--;
                if (clock.Step()) made++;
                T.Equal(2, made, $"the missing one, after {behind} pictures");
                for (int last = picture + 2; picture < last; picture++)
                {
                    clock.Picture(picture * Frame);
                    if (clock.Step()) made++;
                }
                T.Equal(2, made, $"none by itself before the dash, after {behind} pictures");
                for (; picture < 60; picture++)
                {
                    clock.Picture(picture * Frame);
                    if (clock.Step()) made++;
                }
                T.Equal(3, made, "the game's number of them in the end");
            }
        }

        [Test]
        private static void NoneAfterTheLast()
        {
            int charges = 0;
            float due = 0.1f;
            T.Check(!VolleyCount.TakeEarly(ref charges, 0, ref due, Every) && charges == 0 && due == 0.1f, "there is none left");
        }
    }
}

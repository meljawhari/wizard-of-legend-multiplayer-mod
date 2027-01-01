using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class VainAsksTests
    {
        private static int Rows(VainAsks asks, int who, float from, float to, float gotAt)
        {
            int rows = 0;
            for (int i = 0; from + i / 120f <= to; i++)
            {
                float now = from + i / 120f;
                bool counts = asks.Counts(who, now);
                if (counts) rows++;
                asks.Asked(who, counts, now >= gotAt, now);
                if (now >= gotAt) return rows;
            }
            return rows;
        }

        // spells-earth 2027-01-01_01-20-34, 77.0 s: six bolas asked in every picture until each had its spin.
        [Test]
        private static void AskingInEveryPictureIsOneSound()
        {
            var asks = new VainAsks(1f);
            for (int bola = 0; bola < 6; bola++) T.Equal(1, Rows(asks, bola, 10f, 10.5f, 10.05f * (1 + bola * 0.005f)), "bola " + bola);
        }

        [Test]
        private static void WhatFellSilentSoundsAnew()
        {
            var asks = new VainAsks(1f);
            T.Equal(1, Rows(asks, 1, 10f, 11f, 10f), "it got its sound at once");
            T.Equal(1, Rows(asks, 1, 10.3f, 11f, 10.4f), "that was over: a new one");
        }

        // On the screen where it is too far away it never gets one, on the other it begins anew whenever its clip is over.
        [Test]
        private static void WhatIsTooFarAwayIsToldOnceASecond()
        {
            var asks = new VainAsks(1f);
            T.Equal(4, Rows(asks, 1, 10f, 13.5f, 99f), "3.5 s");
            asks.Clear();
            T.Check(asks.Counts(1, 13.6f), "a new recording");
        }
    }
}

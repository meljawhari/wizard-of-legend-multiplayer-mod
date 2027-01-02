// AutoTest/HereFor.cs
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class HereForTests
    {
        // departure 2027-01-02_04-44-04: the look "3 s after the arena is there" came 0.5 s after, as the time had begun in the arena that the guest was leaving.
        [Test]
        private static void TheArenaThatWasLeftDoesNotCountForTheNextOne()
        {
            var arena = new HereFor();
            T.Check(arena.Sec(true, 80f) == 0f, "the old one, as the guest leaves");
            T.Check(arena.Sec(true, 80.01f) > 0f, "it still stands for a frame");
            T.Check(arena.Sec(false, 80.02f) < 0f, "the title screen");
            T.Check(arena.Sec(true, 100.7f) == 0f, "the new one begins anew");
            T.Check(arena.Sec(true, 102.2f) < 3f && arena.Sec(true, 103.75f) >= 3f, "and has stood for 3 s only 3 s later");
        }

        [Test]
        private static void WhatWasNeverThereHasNoTime()
        {
            var arena = new HereFor();
            T.Check(arena.Sec(false, 0f) < 0f && arena.Sec(false, 10f) < 0f, "never there");
            T.Check(arena.Sec(true, 0f) == 0f && arena.Sec(true, 3f) == 3f, "a time of 0 is a time as well");
        }
    }
}

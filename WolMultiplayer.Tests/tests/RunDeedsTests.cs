// Network/RunDeeds.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunDeedsTests
    {
        private static void Same(int expected, int actual, string what) => T.Equal(expected, actual, what);

        [Test]
        private static void ADeedIsToldOnceAndStaysUntilTheHostHasIt()
        {
            var own = new OwnDeeds();
            Same(0, own.News(0), "nothing yet");
            Same(RunDeeds.Doctor, own.News(RunDeeds.Doctor), "told");
            Same(0, own.News(RunDeeds.Doctor), "once");
            Same(RunDeeds.Relics | RunDeeds.Doctor, own.Take(RunDeeds.Relics), "a sum from before the host heard of it");
            ushort sum = own.Take(RunDeeds.Relics | RunDeeds.Doctor);
            Same(RunDeeds.Relics | RunDeeds.Doctor, sum, "the sum");
            Same(0, own.News(sum), "the others' deeds are not told back");
            Same(RunDeeds.Banker, own.News((ushort)(sum | RunDeeds.Banker)), "the next one");
        }

        [Test]
        private static void ANewRunBeginsWithNothing()
        {
            var own = new OwnDeeds();
            own.News(RunDeeds.Tailor); // the host never answered
            own.News(0);               // the game has forgotten it
            Same(0, own.Take(0), "not carried into the new run");
            own.Take(RunDeeds.Tailor);
            own.News(0);
            Same(RunDeeds.Tailor, own.News(RunDeeds.Tailor), "the same deed in the new run is told again");
        }

        [Test]
        private static void WhatTheHostNotesItselfIsNotTold()
        {
            var own = new OwnDeeds();
            Same(RunDeeds.ByGuests, own.News(RunDeeds.All), "only what happens on a guest's screen alone");
            Same(RunDeeds.Pinata, new OwnDeeds().Take(RunDeeds.Pinata), "but it is taken over");
        }

        [Test]
        private static void LeavesOutWhatNoGuestCanHaveDone()
        {
            for (int deeds = 0; deeds <= ushort.MaxValue; deeds++)
                if (RunDeeds.Read(RunDeeds.Write((ushort)deeds)) != (deeds & 0xFC)) T.Check(false, $"{deeds} was read as {RunDeeds.Read(RunDeeds.Write((ushort)deeds))}");
            foreach (int length in new[] { 0, 1, 3, 200 })
            {
                try { RunDeeds.Read(new byte[length]); T.Check(false, length + " bytes were taken"); }
                catch (InvalidDataException) { }
            }
        }
    }
}

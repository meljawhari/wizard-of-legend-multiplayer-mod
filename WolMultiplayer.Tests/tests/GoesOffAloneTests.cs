// Network/GoesOffAlone.cs: a breath that goes off without its wizard, and what the word of a blow says of it
using WolMultiplayer.Network;
using Back = WolMultiplayer.Network.GoesOffAlone.Back;

namespace WolMultiplayer.Tests
{
    internal static class GoesOffAloneTests
    {
        [Test]
        private static void ItIsCertainOnceItsOwnClockOrItsCastHasCome()
        {
            T.Check(!GoesOffAlone.Certain(true, false, false), "it still draws in");
            T.Check(GoesOffAlone.Certain(true, false, true), "its own clock has come");
            T.Check(GoesOffAlone.Certain(true, true, false), "the cast is done, and no end of it takes the breath back");
            T.Check(!GoesOffAlone.Certain(false, true, true), "the breath of the cast before this one");
        }

        // clear-view-versus-4p 2027-01-02_02-54-28, 61.7 s: hit 435 ms after the cast on the host, 475 ms after on its player's screen. The breath draws in until some 470 ms after.
        [Test]
        private static void TheWordOfABlowTellsWhetherTheBlastWasCertain()
        {
            var cast = new CastId { Skill = 3, Press = 700, Number = 1 };
            int Made(int hitAtMs)
            {
                var made = new ShotsOfCast();
                made.Next(cast); // the breath
                if (GoesOffAlone.Certain(true, false, hitAtMs >= 470)) made.Next(cast);
                return made.MadeBy(cast);
            }
            T.Check(Made(475) > Made(435), "the guest's goes back");
            T.Equal(Made(429), Made(435), "the friend's copy, hit 429 ms after its cast, is as far as the host's");
            T.Check(Made(435) < Made(475), "the other way round the copy owes it");
        }

        [Test]
        private static void WhatWentOffGoesBackOnAGuestOnly()
        {
            T.Equal(Back.Quietly, GoesOffAlone.Takes(false, false, false), "a guest's before its blast");
            T.Equal(Back.WithItsBlast, GoesOffAlone.Takes(false, true, false), "a guest's after it, on a slow line");
            T.Equal(Back.Quietly, GoesOffAlone.Takes(false, false, true), "the host's copy of a guest that dashed");
            T.Equal(Back.Nothing, GoesOffAlone.Takes(false, true, true), "the host's has struck");
            T.Equal(Back.Nothing, GoesOffAlone.Takes(true, false, false), "it has ended already: every news of a fall asks again");
        }
    }
}

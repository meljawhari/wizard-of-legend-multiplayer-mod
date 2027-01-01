// How far a wizard got in a cast, whatever the frames were like.
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class FarthestInCastTests
    {
        private static float After(float[] during, params float[] after)
        {
            var went = new FarthestInCast();
            went.See(false, 0f);
            foreach (float away in during) went.See(true, away);
            foreach (float away in after) went.See(false, away);
            return went.Far;
        }

        // at-rest-1 2026-12-31_00-45-09, 91.4 s.
        [Test]
        private static void ALongFrameAtTheEndOfADashTakesNothingOfItsWay()
        {
            float host = After(new[] { 0f, 1.94f }, 5.06f, 5.41f, 5.94f), guest = After(new[] { 0f, 1.56f, 3.48f, 4.62f }, 5f, 5.02f, 5.9f);
            T.Check(host == 5.06f, $"the host's: {host}");
            T.Check(guest == 5f, $"the guest's: {guest}");
        }

        [Test]
        private static void WhatIsNoPartOfTheCastDoesNotCount()
        {
            T.Check(After(new[] { 0f, 0f }, 0f, 3f) == 0f, "it stood in its cast and was pushed away later");
            T.Check(After(new float[0], 3f) == 0f, "it never cast");
            T.Check(After(new[] { 0f, 4f, 1f }, 1f) == 4f, "it came back within its cast");
        }
    }
}

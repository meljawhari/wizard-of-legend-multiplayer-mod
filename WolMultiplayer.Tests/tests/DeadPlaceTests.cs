// AutoTest/DeadPlace.cs: which move of a dead wizard is a fault.
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class DeadPlaceTests
    {
        private const float Frame = 1f / 60f;

        // The farthest that is told in so many seconds, from this moment on.
        private static float Lies(DeadPlace place, ref float now, float sec, float x, int puts)
        {
            float most = 0f;
            for (float until = now + sec; now < until; now += Frame) most = System.Math.Max(most, place.Look(true, x, 0f, puts, now));
            return most;
        }

        // playthrough-earth 2026-12-29_20-50-34, 98 to 163 s: the test puts the party beside the next enemies every seven seconds, the dead one too.
        [Test]
        private static void ADeadWizardThatIsPutElsewhereLiesThere()
        {
            var place = new DeadPlace();
            float now = 0f;
            T.Equal(0f, Lies(place, ref now, 5f, 0f, 3), "it lies where it died");
            for (int put = 1; put <= 8; put++) T.Equal(0f, Lies(place, ref now, 7f, 15f * put, 3 + put), $"put away {put} times");
        }

        [Test]
        private static void ADeadWizardThatNobodyPutIsTold()
        {
            var place = new DeadPlace();
            float now = 0f;
            Lies(place, ref now, 5f, 0f, 3);
            T.Check(Lies(place, ref now, 1f, 14.7f, 3) > 14f, "a jump without a cause");
            place = new DeadPlace();
            Lies(place, ref now, 5f, 0f, 3);
            Lies(place, ref now, 5f, 15f, 4);
            T.Check(Lies(place, ref now, 1f, 0f, 4) > 14f, "back again after it was put away");
            T.Check(Lies(place, ref now, 1f, 17.5f, 4) > 2f, "a little further than a push");
        }

        [Test]
        private static void APushAndAGuestsWayAfterTheWordAreNoFault()
        {
            var place = new DeadPlace();
            float now = 0f;
            Lies(place, ref now, 1f, 0f, 3);
            T.Equal(0f, Lies(place, ref now, 5f, 6f, 3), "pushed by the blow that killed it");
            T.Equal(0f, Lies(place, ref now, 5f, 7.7f, 3), "1.7 units later on");
            Lies(place, ref now, 0.2f, 7.7f, 4);
            T.Equal(0f, Lies(place, ref now, 5f, 40f, 4), "the word came 0.2 s before the wizard");
            T.Equal(0f, place.Look(false, 90f, 0f, 4, now), "alive again");
            T.Equal(0f, Lies(place, ref now, 5f, 90f, 4), "and dead at another place");
        }
    }
}

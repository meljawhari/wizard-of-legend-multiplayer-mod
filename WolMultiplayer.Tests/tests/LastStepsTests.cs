// Network/LastSteps.cs
using WolMultiplayer.Network;
using static WolMultiplayer.Network.LastSteps;

namespace WolMultiplayer.Tests
{
    internal static class LastStepsTests
    {
        private static bool Same(float a, float b) => System.Math.Abs(a - b) < 0.001f;

        private const int Sword = 253;
        private const float Step = 0.01f, Speed = 32f;

        // How far it flies on in one picture with so many steps of the physics.
        private static float Flies(LastSteps last, Waits waits, int frame, int steps, int shot = Sword)
        {
            float far = 0f;
            for (int i = 0; i < steps; i++)
                if (!last.Holds(shot, waits, frame, Step)) far += Speed * Step;
            return far;
        }

        // spells-air 2026-12-29_12-46-10, 102.9 s: the sword turned, and flew back for a picture of 98 ms before it stood.
        [Test]
        private static void ASlowPictureCarriesItNoFurtherThanAFastOne()
        {
            var last = new LastSteps();
            float fast = Flies(last, Waits.ForItsEnd, 1, 2), stands = Flies(last, Waits.ForItsNextStage, 2, 2);
            T.Check(Same(fast, 0.64f) && Same(stands, 0.64f), $"two steps at sixty pictures a second, as the game has it: {fast}, {stands}");
            foreach (int steps in new[] { 3, 5, 10, 33 })
            {
                last = new LastSteps();
                float end = Flies(last, Waits.ForItsEnd, 7, steps), stage = Flies(last, Waits.ForItsNextStage, 8, steps);
                T.Check(Same(end, 0.64f) && Same(stage, 0.64f), $"{steps} steps: {end} to its end, {stage} to its next stage");
            }
        }

        [Test]
        private static void WhatFliesOnAfterThePictureIsMeantTo()
        {
            var last = new LastSteps();
            Flies(last, Waits.ForItsEnd, 1, 10);
            T.Check(Same(Flies(last, Waits.ForItsEnd, 2, 10), 3.2f), "the game has seen that its time is up and lets it fly on");
        }

        [Test]
        private static void AnotherFlightAndAnotherShotCountAnew()
        {
            var last = new LastSteps();
            Flies(last, Waits.ForItsEnd, 1, 10);
            T.Check(Same(Flies(last, Waits.ForItsEnd, 1, 10, Sword + 1), 0.64f), "another shot in the same picture");
            T.Check(Same(Flies(last, Waits.ForNothing, 2, 10), 3.2f), "it flies on to the next one");
            T.Check(Same(Flies(last, Waits.ForItsEnd, 3, 10), 0.64f), "and its time is up again");
        }
    }
}

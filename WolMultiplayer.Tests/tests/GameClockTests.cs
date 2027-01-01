// Diagnostics/GameClock.cs: how long ago something of the game's time was on the clock.
using System;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class GameClockTests
    {
        private static void Near(float expected, float actual, string what) => T.Check(Math.Abs(expected - actual) < 0.02f, $"{what}: {actual}, not {expected}");

        [Test]
        private static void SlowMotionIsNotCounted()
        {
            var clock = new GameClock();
            float game = 100f, real = 500f;
            void Run(float sec, float speed) { for (float t = 0; t < sec; t += 0.01f) clock.Note(game += 0.01f * speed, real += 0.01f); }
            Near(1.5f, clock.Ago(1.5f, game, real), "nothing noted yet");
            Run(1f, 1f);
            float then = game, thenReal = real;
            Near(0f, clock.Ago(0f, game, real), "just now");
            Run(0.5f, 1f);
            Run(1f, 0.25f);
            Near(real - thenReal, clock.Ago(game - then, game, real), "1.5 s of which one was slow");
            Run(20f, 1f);
            Near(1f, clock.Ago(1f, game, real), "after the memory has gone round");
            Near(15f, clock.Ago(15f, game, real), "longer ago than it remembers");
            clock.Note(0f, real += 0.01f);
            Near(3f, clock.Ago(3f, 0f, real), "the game's time began anew");
        }
    }
}

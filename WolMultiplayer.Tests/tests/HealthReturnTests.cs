// The health that a wizard gets back by itself (the outfit Fall): Network/HealthReturnWire.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HealthReturnTests
    {
        // 35 points, as in health-returns, and the wait for the next time, which puts the count back.
        [Test]
        private static void EveryFifthPointSounds()
        {
            int sounds = 0;
            for (int point = 0; point < 35; point++)
            {
                if (HealthReturnWire.Sounds(point, point + 1)) sounds++;
                T.Check(!HealthReturnWire.Sounds(point + 1, point + 1), "a frame without a point");
            }
            T.Equal(7, sounds, "of 35 points");
            T.Check(!HealthReturnWire.Sounds(33, 0), "the wait begins anew");
        }

        [Test]
        private static void WhoJoinsHearsOfAGlowThatRuns()
        {
            HealthReturnWire.Read(HealthReturnWire.Write(2, HealthReturnWire.Glows), out int slot, out byte step);
            T.Check(slot == 2 && step == HealthReturnWire.Glows, $"slot {slot}, step {step}");
            T.Throws<InvalidDataException>(() => HealthReturnWire.Read(new byte[] { 2, HealthReturnWire.Glows, 40 }, out _, out _), "with more than slot and step");
            T.Check(HealthReturnWire.Glows != HealthReturnWire.Begins, "without the sound of one that begins");
        }

        // MimicShake.TellOfRunning.
        [Test]
        private static void WhoJoinsHearsHowMuchOfAShakeIsOver()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.MimicShakes, By = ShotPlace.Boss, Enemy = 16391, X = 0.375f }));
            T.Check(word.Enemy == 16391 && word.X == 0.375f, $"mimic {word.Enemy}, {word.X} of it over");
        }

        [Test]
        private static void RefusesWhatTheHostNeverSays()
        {
            T.Throws<InvalidDataException>(() => HealthReturnWire.Read(new byte[] { 4, 0 }, out _, out _), "slot 4");
            T.Throws<InvalidDataException>(() => HealthReturnWire.Read(new byte[] { 0, 5 }, out _, out _), "step 5");
            T.Throws<InvalidDataException>(() => HealthReturnWire.Read(new byte[1], out _, out _), "cut off");
            T.Throws<InvalidDataException>(() => HealthReturnWire.Read(new byte[3], out _, out _), "too long");
        }
    }
}

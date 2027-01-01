// Network/Heading.cs
using System;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeadingTests
    {
        [Test]
        private static void WhatHasBentSinceIsTurnedByAsMuch()
        {
            // It flew right as it turned and has bent up by a right angle since; the host's flew up as it turned: so it must fly left now, not up.
            Heading.Bend(Heading.Of(1f, 0f), Heading.Of(0f, 1f), 0f, 1f, out float x, out float y);
            T.Check(x < -0.99f && System.Math.Abs(y) < 0.03f, $"flies {x}, {y}");
            Heading.Bend(Heading.Of(0.6f, 0.8f), Heading.Of(0.6f, 0.8f), -1f, 0f, out x, out y);
            T.Check(x < -0.99f && System.Math.Abs(y) < 0.03f, $"the same way: flies {x}, {y}");
        }

        [Test]
        private static void KeepsTheDirectionAtAnySpeed()
        {
            foreach (double speed in new[] { 0.0001, 0.02, 9, 400 })
                for (int degrees = -180; degrees <= 360; degrees++)
                {
                    double angle = degrees * Math.PI / 180;
                    byte heading = Heading.Of((float)(speed * Math.Cos(angle)), (float)(speed * Math.Sin(angle)));
                    Heading.Read(heading, out float x, out float y);
                    double off = Math.Sqrt(Math.Pow(x - Math.Cos(angle), 2) + Math.Pow(y - Math.Sin(angle), 2));
                    T.Check(heading != 0 && off < 0.0125, $"{degrees} degrees at {speed}: off by {off}");
                }
        }

        [Test]
        private static void StandingStillHasNone()
        {
            T.Equal((byte)0, Heading.Of(0f, 0f), "still");
            T.Equal((byte)0, Heading.Of(0.000005f, 0f), "too slow for the game");
            T.Equal((byte)0, Heading.Of(float.NaN, 0f), "not a number");
            Heading.Read(0, out float x, out float y);
            T.Check(x == 0f && y == 0f, "still again");
        }

        // playthrough-earth 2026-12-30_17-08-13, 1209.0 s: a familiar went for an ice decoy, and the word was that of a wizard, but named none.
        [Test]
        private static void WhomAHelperStrikesAtIsOneOfFour()
        {
            for (int way = 1; way <= 255; way++)
            {
                int word = StrikeWord.That((byte)way);
                T.Equal(way, (int)StrikeWord.WayOf(word), "the way " + way);
                T.Check(word != StrikeWord.Wizard && word != StrikeWord.Nobody && word < 0, $"way {way} is neither a wizard, nobody nor an enemy");
            }
            foreach (int other in new[] { StrikeWord.Wizard, StrikeWord.Nobody, 0, 16913, 65535, -10, -266, int.MinValue })
                T.Equal(0, (int)StrikeWord.WayOf(other), other + " is no way");
            T.Equal(StrikeWord.Nobody, StrikeWord.That(0), "right where the helper is: no way");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1557.7 s: the eight boulders of a shield, 1.73 units around their wizard, and a sentry that shot one arrow at each. A guest's flew at the first one.
        [Test]
        private static void OneOfEightAlikeIsTheOneThatLiesThatWay()
        {
            const double Ring = 1.73;
            foreach (double off in new[] { 0.0, 3.0, -3.0 }) // degrees that they have circled further here
                for (int nth = 0; nth < 8; nth++)
                {
                    float[] X(double turn) => Enumerable.Range(0, 8).Select(i => (float)(0.3 + Ring * Math.Cos((i * 45 + turn) * Math.PI / 180))).ToArray();
                    float[] Y(double turn) => Enumerable.Range(0, 8).Select(i => (float)(0.2 + Ring * Math.Sin((i * 45 + turn) * Math.PI / 180))).ToArray();
                    T.Equal(nth, Heading.Nearest(Heading.Of(X(0)[nth], Y(0)[nth]), X(off), Y(off)), $"boulder {nth}, {off} degrees further");
                }
            T.Equal(-1, Heading.Nearest(9, new float[0], new float[0]), "there is none");
            T.Equal(0, Heading.Nearest(0, new[] { 1f, 2f }, new[] { 0f, 0f }), "no way was told: the first");
            T.Equal(1, Heading.Nearest(Heading.Of(1f, 0f), new[] { 0f, 1f }, new[] { 0f, 0f }), "one that stands right here is no way");
        }
    }
}

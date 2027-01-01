// Network/TrailPlaces.cs
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TrailPlacesTests
    {
        // own-kicks 2026-12-30_18-04-26, 73.75 s: the fire boss's trail on the host.
        private static readonly float[] Hosts = { 0f, -0.58f, -1.45f, -2.32f };

        [Test]
        private static void ALateTrailLiesWhereTheHostsDoes()
        {
            for (int lost = 0; lost <= Hosts.Length; lost++) // 0: none
            {
                var trails = new TrailPlaces();
                for (int step = 1; step <= Hosts.Length; step++)
                    if (step != lost) trails.Hears(7, step, Hosts[step - 1], 38f, 0.03f * step);
                for (int step = 1; step <= Hosts.Length; step++)
                {
                    bool known = trails.Place(7, step, out float x, out float y);
                    T.Equal(lost != Hosts.Length || step != lost, known, $"piece {step}, lost {lost}: the last one cannot be known to be lost");
                    if (known) T.Check(Math.Abs(x - Hosts[step - 1]) < 0.6f && y == 38f, $"piece {step} at {x:0.00}, the host's at {Hosts[step - 1]:0.00}, lost {lost}");
                }
            }
        }

        [Test]
        private static void APieceThatTheHostHasNotToldComesUpAtTheCopy()
        {
            var trails = new TrailPlaces();
            T.Check(!trails.Place(7, 1, out _, out _), "nothing told");
            trails.Hears(7, 1, 0f, 38f, 1f);
            T.Check(!trails.Place(7, 2, out _, out _), "the copy is ahead of the host's");
            T.Check(!trails.Place(8, 1, out _, out _), "another trail");
            trails.Hears(8, 1, 5f, 5f, 1f + 2f * TrailPlaces.KeptSec);
            T.Check(!trails.Place(7, 1, out _, out _), "an old one is forgotten");
            trails.Clear();
            T.Check(!trails.Place(8, 1, out _, out _), "all are forgotten");
        }
    }
}

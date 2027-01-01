using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: which of its own copies is the enemy that the host announced, by name and place where each started.
    // Uses no Unity type.
    internal static class CopyPairs
    {
        internal const float Range = 3f;
        // Both sides had time to show the right partner. What is left then belongs together however far apart it is:
        // an announced enemy without a copy strikes unseen, and a copy without an id stands there for good.
        internal const float WaitSec = 1f;

        // A copy gets its id, and the host's state with it, when the game has given it what an enemy gets in its first frame, and its
        // room has done with it what it does right after that: a guest that joins has the last boss's form only then (BossFightJoin.ShowForm).
        internal const int FramesUntilStarted = 2;

        internal static bool HasStarted(int startedInFrame, int frame) => frame - startedInFrame >= FramesUntilStarted;

        internal struct Place
        {
            public string Key;
            public float X, Y;
            public float Since; // when this screen first knew of it
        }

        internal struct Pair { public int Announced, Copy; }

        /// <summary>The nearest first, so that no pair takes the partner of a nearer one.</summary>
        internal static List<Pair> Find(List<Place> announced, List<Place> copies, float now)
        {
            var pairs = new List<Pair>();
            var usedAnnounced = new bool[announced.Count];
            var usedCopies = new bool[copies.Count];
            while (true)
            {
                var best = new Pair();
                double nearest = double.PositiveInfinity;
                for (int a = 0; a < announced.Count; a++)
                    for (int c = 0; c < copies.Count; c++)
                    {
                        if (usedAnnounced[a] || usedCopies[c] || announced[a].Key != copies[c].Key) continue;
                        double x = announced[a].X - copies[c].X, y = announced[a].Y - copies[c].Y, distance = Math.Sqrt(x * x + y * y);
                        bool waited = now - announced[a].Since >= WaitSec && now - copies[c].Since >= WaitSec;
                        if (distance >= nearest || (distance > Range && !waited)) continue;
                        nearest = distance;
                        best = new Pair { Announced = a, Copy = c };
                    }
                if (double.IsPositiveInfinity(nearest)) return pairs;
                usedAnnounced[best.Announced] = usedCopies[best.Copy] = true;
                pairs.Add(best);
            }
        }
    }
}

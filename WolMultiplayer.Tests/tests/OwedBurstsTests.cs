using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // ground-aims 2026-12-31_22-55-03, 19.2 s: the host's word broke an icicle while the guest's own arc of fire was still 2.2 units off, and no screen of a guest showed the burst.
    internal static class OwedBurstsTests
    {
        private static int Bursts(float first, params float[] then)
        {
            var owed = new OwedBursts();
            int bursts = 0;
            owed.Owe(9f, 33f, first, 10f);
            for (int i = 0; i < then.Length; i++)
            {
                float here = then[i];
                owed.Look(10f + 0.017f * (i + 1), (x, y) => here, (x, y) => bursts++);
            }
            return bursts;
        }

        [Test]
        private static void TheBurstComesAsTheArcIsThereAndOnlyOnce()
        {
            T.Equal(0, Bursts(2.2f, 1.9f, 1.6f), "it is still on its way");
            T.Equal(1, Bursts(2.2f, 1.9f, 1.6f, 1.2f, 0.9f, 1.2f), "as near as the host's was");
            T.Equal(1, Bursts(2.2f, 1.8f, 1.7f, 1.9f, 2.2f), "it passes at some distance");
        }

        [Test]
        private static void NoBurstWithoutAnArcOnItsWay()
        {
            T.Equal(0, Bursts(2.4f, 2.2f, 2.1f, 2.3f), "it passes too far away");
            T.Equal(0, Bursts(5f, 1f), "none was near as the thing broke: something else of fire broke it");
            T.Equal(0, Bursts(float.MaxValue, 1f), "there is no arc");
            var late = new float[20];
            for (int i = 0; i < late.Length; i++) late[i] = i < 18 ? 3f : 1f;
            T.Equal(0, Bursts(3f, late), "another arc, 0.3 s later");
        }

        [Test]
        private static void TwoThingsOfOneArcAreTwoBursts()
        {
            var owed = new OwedBursts();
            var at = new List<float>();
            owed.Owe(8f, 34f, 2.1f, 10f);
            owed.Owe(9f, 33f, 3f, 10f);
            owed.Look(10.02f, (x, y) => x == 8f ? 1.2f : 2.2f, (x, y) => at.Add(x));
            owed.Look(10.08f, (x, y) => x == 8f ? 1.5f : 1.2f, (x, y) => at.Add(x));
            T.Equal(2, at.Count, "bursts");
            T.Check(at[0] == 8f && at[1] == 9f && !owed.Any, "each at its own thing");
        }
    }
}

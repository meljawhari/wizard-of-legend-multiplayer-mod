using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class WalkPlanTests
    {
        private const float Frame = 0.1f, Step = 0.5f;

        // The walker's distance when it arrives, or where it still stands after a minute.
        private static float Walk(bool hostWalks, float distance, bool blocked, out int helped)
        {
            helped = 0;
            float began = -1f;
            bool carried = false;
            for (float now = 0f; now < 60f && distance > WalkPlan.Reach; now += Frame)
            {
                var help = WalkPlan.Next(hostWalks, true, distance, began < 0f ? -1f : now - began, carried, out bool walks);
                if (!hostWalks) WalkPlan.Next(true, false, distance, -1f, false, out walks);
                if (began < 0f) began = now;
                if (walks && !blocked) distance -= Step;
                if (help != WalkPlan.Help.None) helped++;
                if (help == WalkPlan.Help.PutNear) distance = WalkPlan.WalkUnits;
                if (help == WalkPlan.Help.PutThere) { carried = true; distance = 0f; }
            }
            return distance;
        }

        [Test]
        private static void EverybodyArrivesFromAnywhere()
        {
            foreach (bool hostWalks in new[] { true, false })
                foreach (float from in new[] { 0.5f, 2f, 3.5f, 5.4f, 40f }) // 5.4: the host after the duel on 154
                    foreach (bool blocked in new[] { false, true })
                    {
                        string what = $"hostWalks={hostWalks} from={from} blocked={blocked}";
                        T.Equal(true, Walk(hostWalks, from, blocked, out int helped) <= WalkPlan.Reach, what);
                        int near = from > WalkPlan.WalkUnits ? 1 : 0, there = blocked && from > WalkPlan.Reach ? 1 : 0;
                        T.Equal(near + there, helped, what + " helped");
                    }
        }

        [Test]
        private static void NobodyElseIsMovedOrWalks()
        {
            T.Equal(WalkPlan.Help.None, WalkPlan.Next(false, false, 9f, -1f, false, out bool walks), "a guest never puts anybody anywhere");
            T.Equal(false, walks, "not the walker");
            WalkPlan.Next(true, false, 9f, -1f, false, out walks);
            T.Equal(false, walks, "a guest waits until the host has put it near");
        }
    }
}

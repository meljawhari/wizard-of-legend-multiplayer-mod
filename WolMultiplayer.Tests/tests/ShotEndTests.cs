// Network/ShotEnd.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShotEndTests
    {
        // Where the shot ends that flies to the right at this height in steps of this length, or 99.
        private static float Ends(float height, float step, float from = -6f)
        {
            var end = new ShotEnd(0f, 0f);
            for (float x = from; x < 12f; x += step)
                if (end.Reached(x, height)) return x;
            return 99f;
        }

        [Test]
        private static void AShotEndsWhereTheHostsDid()
        {
            T.Check(Ends(0f, 0.5f) <= 0.5f, "straight at it");
            T.Check(Ends(0f, 2.5f) <= 2.5f, "a long frame jumps over the place");
            float beside = Ends(1f, 0.5f);
            T.Check(beside > -1f && beside <= 0.5f, "a little beside: where it came nearest, not before, but " + beside);
        }

        [Test]
        private static void AShotThatStaysAwayGoesOn()
        {
            T.Equal(99f, Ends(1.6f, 0.5f), "too far beside");
            T.Equal(99f, Ends(0f, 0.5f, from: 2f), "it was past the place already");
        }

        // playthrough-earth 2026-12-27, 1121.4 s: a shard broke as it appeared on the host, and the guest's was past the place when it heard.
        [Test]
        private static void AShotThatIsPastThePlaceKnowsIt()
        {
            var end = new ShotEnd(2f, 1f);
            T.Check(end.IsBehind(5f, 1f, 1f, 0f), "it flies away from it");
            T.Check(!end.IsBehind(5f, 1f, -1f, 0f) && !end.IsBehind(0f, 0f, 1f, 0f), "it is still to come there");
            T.Check(!end.IsBehind(5f, 1f, 0f, 0f), "one that stands has nothing behind it");
        }

        // rooms-lightning-1 2026-12-27, 105.2 s: the arrow hit a wizard right in front of the bow, and the guest's was still on it.
        [Test]
        private static void AShotThatWasHeldAtThePlaceEndsOnlyOnceItIsLetGo()
        {
            foreach (float step in new[] { 0f, 0.1f, 3f })
            {
                var end = new ShotEnd(0f, 0f);
                for (int i = 0; i < 3; i++) end.Rests(0.1f * i, 0f); // the arm still moves
                T.Check(end.Reached(0.2f + step, 0f), "it began there, however long the first frame of its flight is: " + step);
            }
            var far = new ShotEnd(0f, 0f);
            far.Rests(-3f, 0f);
            T.Check(!far.Reached(-2f, 0f) && far.Reached(0f, 0f), "held elsewhere, it flies to the place");
        }

        // How fast a wind shuriken is as it ends that has just turned and gets faster by 1.3 with each of its steps, or 0. The host's
        // touched after that many steps, and the word is there from the beginning.
        private static float SpeedAtItsEnd(int hostsSteps, float touch)
        {
            const float More = 1.3f, StepSec = 0.02f;
            float Way(int steps) => More * StepSec * steps * (steps + 1) / 2f;
            var end = new ShotEnd(Way(hostsSteps), 0f, touch);
            for (int step = 0; step < 30; step++)
                if (end.Reached(Way(step), 0f)) return More * step;
            return 0f;
        }

        // rooms-air-1 2026-12-28, 86.8 s: the host's had its gust of wind (faster than 8) and touched right after. The guest's never had it.
        [Test]
        private static void AShotFromStandstillIsAsFastAtItsEndAsTheHosts()
        {
            for (int steps = 4; steps < 18; steps++)
                T.Equal(1.3f * steps, SpeedAtItsEnd(steps, ShotEnd.AtThePlace), "the host's touched after so many steps: " + steps);
            T.Check(SpeedAtItsEnd(7, 0.4f) < 8f, "with the width for other shots it ends before its gust");
        }

        [Test]
        private static void AShotThatIsHeldOrStillFarDoesNotEnd()
        {
            var end = new ShotEnd(0f, 0f);
            for (int i = 0; i < 10; i++) T.Check(!end.Reached(-1f, 0f), "it does not move");
            T.Check(!end.Reached(-0.8f, 0f) && end.Reached(0f, 0f), "then it flies there");
            var turned = new ShotEnd(0f, 0f);
            T.Check(!turned.Reached(-5f, 0f) && !turned.Reached(-4f, 0f) && !turned.Reached(-5f, 0f), "it turned far away");
        }
    }
}

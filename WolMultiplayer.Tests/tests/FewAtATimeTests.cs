// Network/FewAtATime.cs
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FewAtATimeTests
    {
        private sealed class Thing { public bool Gone; public int Looks; }

        // All in one frame took 6 to 7 ms (memory-floors 2026-12-30_11-29-19).
        [Test]
        private static void EachIsLookedAtOnceAndAFewInAFrame()
        {
            var few = new FewAtATime<Thing>();
            var things = new List<Thing>();
            for (int i = 0; i < 1000; i++) things.Add(new Thing { Gone = i % 3 == 0 });
            foreach (var one in things) few.Made(one);
            few.Begin();
            var late = new List<Thing>();
            int frames = 0, before = -1;
            while (before != 0 && frames < 1000)
            {
                before = 0;
                few.GoOn(50, one => one.Gone, one => { one.Looks++; before++; });
                T.Check(before <= 50, $"{before} in one frame");
                if (++frames > 5) continue;
                late.Add(new Thing()); // made while it goes on
                few.Made(late[late.Count - 1]);
            }
            T.Check(frames == 21, $"{frames} frames"); // the last one finds nothing more
            foreach (var one in things) T.Check(one.Looks == (one.Gone ? 0 : 1), $"gone {one.Gone}: looked at {one.Looks} times");
            T.Check(few.Count == things.FindAll(one => !one.Gone).Count + late.Count, $"{few.Count} are left");

            few.Begin();
            for (int i = 0; i < 20; i++) few.GoOn(50, one => one.Gone, one => one.Looks++);
            foreach (var one in things) T.Check(one.Gone || one.Looks == 2, "the second time each again");
            foreach (var one in late) T.Check(one.Looks == 1, "and those made since");
        }

        [Test]
        private static void ANewLevelBeginsAnew()
        {
            var few = new FewAtATime<Thing>();
            for (int i = 0; i < 100; i++) few.Made(new Thing { Gone = true });
            few.Begin();
            var here = new Thing();
            few.AreNow(new[] { here });
            few.GoOn(50, one => one.Gone, one => one.Looks++);
            T.Check(few.Count == 1 && here.Looks == 0, "nothing of the last level is gone through");
            here.Gone = true;
            few.Begin();
            few.DropGone(one => one.Gone);
            few.GoOn(50, one => one.Gone, one => one.Looks++);
            T.Check(few.Count == 0, "none is left");
        }
    }
}

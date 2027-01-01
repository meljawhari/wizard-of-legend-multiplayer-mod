using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // Two coroutines of one arcana share its clock (NewestSteps.cs, StormTurns.cs).
    internal static class NewestStepsTests
    {
        private const int Due = 100;

        // A sword is due every 20 ms. Both ask once in each picture, the older one first or last; returns who took each of them.
        private static List<int> Taken(IEnumerable<int> pictures, bool olderFirst, NewestSteps? turns)
        {
            object older = new object(), newer = new object();
            var by = new List<int>();
            int ms = 0, picture = 10;
            turns?.MayWork(older, true, picture);
            turns?.MayWork(newer, true, picture);
            foreach (int length in pictures)
            {
                ms += length;
                picture++;
                foreach (int who in olderFirst ? new[] { 0, 1 } : new[] { 1, 0 })
                    if ((turns == null || turns.MayWork(who == 0 ? older : newer, false, picture)) && by.Count < Due && by.Count < ms / 20) by.Add(who);
            }
            return by;
        }

        // moments-random-versus 2026-12-29_21-38-30, 335.9 s: pictures of 33 to 83 ms on the host.
        [Test]
        private static void InALongPictureTheOlderStormTakesNothing()
        {
            var smooth = Enumerable.Repeat(17, 200).ToList();
            var stutters = Enumerable.Range(0, 200).Select(i => i % 9 == 0 ? 66 : 17).ToList();
            T.Check(Taken(smooth, false, null).All(who => who == 1), "the game at 60 pictures a second: all are the newer one's");
            T.Check(Taken(stutters, false, null).Contains(0), "the game with long pictures: the older one takes some, else this tests nothing");
            foreach (var pictures in new[] { smooth, stutters })
                foreach (bool olderFirst in new[] { true, false })
                {
                    var by = Taken(pictures, olderFirst, new NewestSteps());
                    T.Check(by.Count == Due && by.All(who => who == 1), $"{by.Count(who => who == 0)} of {by.Count} are the older one's (older first: {olderFirst})");
                }
        }

        [Test]
        private static void WhenTheNewerOneIsStoppedTheOlderGoesOn()
        {
            object older = new object(), newer = new object();
            var turns = new NewestSteps();
            T.Check(turns.MayWork(older, true, 1) && turns.MayWork(older, false, 2), "alone it works");
            T.Check(turns.MayWork(newer, true, 2), "the newer one begins");
            T.Check(!turns.MayWork(older, false, 3) && turns.MayWork(newer, false, 3) && !turns.MayWork(older, false, 4), "the older one stands back, also when it is asked first");
            T.Check(turns.MayWork(older, false, 5), "nothing was seen of the newer one in the picture before");
            turns.Forget();
            T.Check(turns.MayWork(newer, false, 6), "after a level load there is none");
        }

        [Test]
        private static void AStormWhoseWizardIsGoneIsLetGo()
        {
            var steps = new NewestSteps();
            object gone = new object(), here = new object();
            steps.MayWork(gone, true, 1);
            steps.ForgetIf(one => ReferenceEquals(one, gone));
            T.Check(steps.MayWork(here, false, 2), "nothing newer is known any more");
            steps.ForgetIf(one => ReferenceEquals(one, gone));
            T.Check(!steps.MayWork(gone, false, 3), "one that is still there stays the newest");
        }
    }
}

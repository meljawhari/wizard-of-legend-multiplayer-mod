// Network/DyingBlows.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DyingBlowsTests
    {
        private const int Icicle = 7, Other = 8;
        private const ushort Ice = 3, Air = 5;

        // moments-random-fight 2026-12-30_09-21-49, 29.3 s
        [Test]
        private static void OfTwoBlowsInOneFrameTheWordTellsTheFirstAndTheOtherIsToldByItself()
        {
            var blows = new DyingBlows();
            T.Check(!blows.IsFurther(Icicle, Ice, 10f), "the first goes into the word");
            T.Check(blows.IsFurther(Icicle, Air, 10f), "the word has no room for the second");
            T.Check(blows.IsFurther(Icicle, Air, 10f), "nor for a third");
            T.Check(blows.TryTake(Icicle, 10.02f, out ushort look) && look == Ice, "the word tells the first");
        }

        // spells-chaos 2026-12-30_19-32-57, 151.9 s: the second one shows nothing, so nobody notes it.
        [Test]
        private static void ABlowThatShowsNothingDoesNotHideTheOneBefore()
        {
            var blows = new DyingBlows();
            blows.IsFurther(Icicle, Ice, 10f);
            T.Check(blows.TryTake(Icicle, 10.3f, out ushort look) && look == Ice, "also after a long picture");
        }

        // smooth 2027-01-02_00-28-27, 20.3 s: a wizard ran into it in the same step. That word names no blow, so the blow is told by itself, as its wizard's.
        [Test]
        private static void OfOneThatATouchBrokeTheBlowIsTakenWithWhoseItWas()
        {
            var blows = new DyingBlows();
            blows.IsFurther(Icicle, Air, 10f, 1);
            T.Check(blows.TryTake(Icicle, 10f, out ushort look, out int slot) && look == Air && slot == 1, "the guest's air");
            T.Check(!blows.TryTake(Icicle, 10f, out _, out slot) && slot == -1, "once");
            blows.IsFurther(Other, Ice, 10f);
            T.Check(blows.TryTake(Other, 10f, out _, out slot) && slot == -1, "no wizard's");
        }

        [Test]
        private static void EachThingHasItsOwnAndAnOldBlowSaysNothing()
        {
            var blows = new DyingBlows();
            blows.IsFurther(Icicle, Ice, 10f);
            T.Check(!blows.TryTake(Other, 10f, out ushort none) && none == 0, "another thing");
            T.Check(!blows.IsFurther(Other, Air, 10f), "nor does it make that one's first a further one");
            T.Check(!blows.TryTake(Icicle, 11f, out _), "one that did not break then");
            blows.IsFurther(Icicle, Ice, 20f);
            T.Check(!blows.IsFurther(Icicle, Air, 21f), "a second later it is a first one again");
            T.Check(blows.TryTake(Icicle, 21f, out ushort look) && look == Air, "and that is told");
            T.Check(!blows.TryTake(Icicle, 21f, out _), "once");
            blows.IsFurther(Icicle, Ice, 30f);
            blows.Clear();
            T.Check(!blows.TryTake(Icicle, 30f, out _), "another floor");
        }
    }
}

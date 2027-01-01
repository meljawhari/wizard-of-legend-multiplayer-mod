using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PictureOnceTests
    {
        private const string Bite = "PlayChompEffect", Swing = "PlayAudioWithDistanceHeavySwing";

        // last-shots-3 2026-12-31_01-38-45, Mimic-bite-killed: the mod had made the bite as the death came, and the picture bit once more.
        [Test]
        private static void WhatWasMadeForAPictureItDoesNotMakeAgain()
        {
            var made = new PictureOnce();
            T.Check(!made.WasMade(4, Bite), "nothing was made: the picture's own");
            made.Made(4, Bite);
            T.Check(!made.WasMade(4, Swing), "another sound is the picture's own");
            T.Check(made.WasMade(4, Bite), "made already");
            T.Check(!made.WasMade(4, Bite), "one that was made stands for one of the picture's");
        }

        [Test]
        private static void TheNextAttackHasItsOwn()
        {
            var made = new PictureOnce();
            made.Made(4, Bite);
            T.Check(!made.WasMade(5, Bite), "a blow had put another picture on: the bite of the next attack is its own");
            made.Made(5, Swing);
            T.Check(!made.WasMade(5, Bite), "what was made in the attack before is forgotten");
            T.Check(made.WasMade(5, Swing), "that of this one is not");
        }

        [Test]
        private static void TwoOfOnePictureAreTwo()
        {
            var made = new PictureOnce();
            made.Made(4, Swing);
            made.Made(4, Swing);
            T.Check(made.WasMade(4, Swing) && made.WasMade(4, Swing), "both were made");
            T.Check(!made.WasMade(4, Swing), "the third was not");
        }
    }
}

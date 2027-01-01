// Network/PressCasts.cs and ReleaseCounts.cs: casts that the host never made, and the count of a release (REFUSEDCOUNTS).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PressCastsTests
    {
        private const ushort Press = 42778;

        private static PressCasts After(int casts)
        {
            var count = new PressCasts();
            for (int i = 1; i <= casts; i++) T.Equal(i, count.Begins(Press, out _), "they count from 1");
            return count;
        }

        [Test]
        private static void TheStrikeAfterARefusedOneHasTheNumberThatItHasOnTheHost()
        {
            var count = After(1);
            count.NeverWas(Press, 1, true, false);
            T.Equal(1, count.Last, "whoever takes it back still asks by it");
            T.Equal(0, count.Real, "the strike after a refused one has the number that it has on the host");
            T.Equal(1, count.Next(Press), "the strike after a refused one has the number that it has on the host");
            T.Equal(1, count.Begins(Press, out bool again), "the strike after a refused one has the number that it has on the host");
            T.Check(again, "the strike after a refused one has the number that it has on the host");
            T.Equal(1, count.Real, "the strike after a refused one has the number that it has on the host");
            T.Equal(2, count.All, "the strike after a refused one has the number that it has on the host");
            T.Equal(2, count.Begins(Press, out again), "the strike after a refused one has the number that it has on the host");
            T.Check(!again, "the strike after a refused one has the number that it has on the host");
        }

        [Test]
        private static void TheSameWordCountsOnce()
        {
            var count = After(3);
            count.NeverWas(Press, 3, true, false);
            count.NeverWas(Press, 3, true, false);
            T.Equal(2, count.Real, "the same word counts once");
            T.Equal(3, count.Next(Press), "the same word counts once");
        }

        [Test]
        private static void OneBeforeTheLastOnlyLeavesTheCount()
        {
            var count = After(2);
            count.NeverWas(Press, 1, true, false);
            T.Equal(1, count.Real, "one before the last only leaves the count");
            T.Equal(3, count.Begins(Press, out bool again), "the second keeps its own");
            T.Check(!again, "one before the last only leaves the count");
            T.Equal(2, count.Real, "one before the last only leaves the count");
        }

        [Test]
        private static void NoneAfterACutOne()
        {
            var count = After(4);
            count.NeverWas(Press, 2, false, true);
            T.Equal(2, count.Real, "none after a cut one");
            T.Equal(3, count.Begins(Press, out bool again), "none after a cut one");
            T.Check(again, "none after a cut one");
            T.Equal(4, count.Begins(Press, out again), "none after a cut one");
            T.Check(again, "the fourth never was either");
            T.Equal(5, count.Begins(Press, out again), "none after a cut one");
            T.Check(!again, "none after a cut one");
        }

        [Test]
        private static void ACastThatNeverBeganHereChangesNothing()
        {
            var count = After(2);
            count.NeverWas(Press, 5, true, true);
            count.NeverWas(Press + 1, 1, true, true);
            count.NeverWas(0, 1, true, true);
            T.Equal(2, count.Real, "a cast that never began here changes nothing");
        }

        [Test]
        private static void ANewPressBeginsAnew()
        {
            var count = After(3);
            count.NeverWas(Press, 3, true, false);
            T.Equal(1, count.Next(Press + 1), "a new press begins anew");
            T.Equal(1, count.Begins(Press + 1, out bool again), "a new press begins anew");
            T.Check(!again, "a new press begins anew");
            T.Equal(1, count.Real, "a new press begins anew");
            T.Equal(1, count.All, "a new press begins anew");
        }

        [Test]
        private static void ANumberGoesRoundInOneByte()
        {
            var count = After(256);
            count.NeverWas(Press, 1, true, false); // the 256th
            T.Equal(255, count.Real, "a number goes round in one byte");
            T.Equal(256, count.Next(Press), "a number goes round in one byte");
        }

        // With a release: which casts the host's wizard still owes.
        private const ushort Basic = 1, Seen = 7, Blow = 8;

        private static ReleaseCounts Hit(int begun)
        {
            var releases = new ReleaseCounts();
            T.Equal(0, releases.Of(Basic, 0, Press, Seen, 0), "a release that says none");
            releases.Blow(Blow);
            releases.Had(0, begun > 0 ? Press : (ushort)0, begun);
            return releases;
        }

        [Test]
        private static void AReleaseFromBeforeTheWordOfTheBlowSaysNoMoreThanHadBegun() => T.Equal(1, Hit(1).Of(0, Basic, Press + 9, Seen, 2), "a release from before the word of the blow says no more than had begun");

        [Test]
        private static void OneFromAfterItIsTakenAsItIs() => T.Equal(2, Hit(1).Of(0, Basic, Press + 9, Blow, 2), "one from after it is taken as it is");

        [Test]
        private static void OneThatSaysFewerStays() => T.Equal(1, Hit(3).Of(0, Basic, Press + 9, Seen, 1), "one that says fewer stays");

        [Test]
        private static void OneOfALaterPressStays()
        {
            var releases = Hit(1);
            releases.Of(Basic, 0, Press + 20, Seen, 0);
            T.Equal(2, releases.Of(0, Basic, Press + 30, Seen, 2), "one of a later press stays");
        }

        [Test]
        private static void ThatOfAFallenWizardStays() => T.Equal(InputState.ByFallen, Hit(1).Of(0, Basic, Press + 9, Seen, InputState.ByFallen), "that of a fallen wizard stays");
    }
}

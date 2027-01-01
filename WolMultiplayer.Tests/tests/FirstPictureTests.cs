// Guest: an attack that was made after the pictures of a frame were moved on strikes only once it has its own (FreshStrikes.cs).
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FirstPictureTests
    {
        // rooms-earth-2 2026-12-29_14-25-36, 207.4 s: a drill struck three crates in the step after it was made, half a second before it turned.
        [Test]
        private static void ATouchWaitsForTheFirstPicture()
        {
            var fresh = new FirstPicture<string, int>();
            var told = new List<string>();
            void Pictures(int frame) => fresh.PicturesAreThere(frame, (attack, touched) => told.Add(attack + touched));
            string drill = "drill", other = "other";
            fresh.Made(drill, 10);
            Pictures(10);
            T.Check(fresh.Waits(drill, 1) && fresh.Waits(drill, 2), "in the frame in which it was made its picture is not there yet: both touches wait");
            T.Check(!fresh.Waits(other, 1), "another attack does not wait");
            T.Check(told.Count == 0, "nothing is told before");
            Pictures(11);
            T.Check(string.Join(" ", told.ToArray()) == "drill1 drill2", "told in the next frame, in order: " + string.Join(" ", told.ToArray()));
            T.Check(!fresh.Waits(drill, 3), "from then on it touches at once");
            Pictures(12);
            T.Check(told.Count == 2, "each only once");
        }

        [Test]
        private static void ATouchThatFailsDoesNotComeAgain()
        {
            var fresh = new FirstPicture<string, int>();
            fresh.Made("drill", 10);
            fresh.Waits("drill", 1);
            int told = 0;
            for (int frame = 11; frame < 13; frame++)
                try { fresh.PicturesAreThere(frame, (attack, touched) => { told++; throw new System.InvalidOperationException(); }); }
                catch (System.InvalidOperationException) { }
            T.Check(told == 1, $"told {told} times");
        }
    }
}

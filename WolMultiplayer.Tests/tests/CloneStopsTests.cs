// Where a clone of the Chaos Clone Dash stops, and when a guest's waits for the host's word about it (CloneDashes.cs).
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CloneStopsTests
    {
        private static CloneStops.Met Hit(float far, float x, float y) => new CloneStops.Met { Any = true, Far = far, NormalX = x, NormalY = y };
        private static readonly CloneStops.Met Nothing = new CloneStops.Met();

        // clear-view-versus-who 2027-01-02_02-11-32, 60.2 s: a rock below, its corner just beside the way.
        [Test]
        private static void ACornerOnItsWayIsInDoubt()
        {
            T.Check(CloneStops.IsInDoubt(Hit(3.5f, 0f, 1f), Hit(3.6f, 0.42f, 0.91f)), "on top of the rock, and at its corner");
            T.Check(CloneStops.IsInDoubt(Hit(3.5f, 0f, 1f), Nothing) && CloneStops.IsInDoubt(Nothing, Hit(3.5f, 0f, 1f)), "held, and past it");
            T.Check(CloneStops.IsInDoubt(Hit(2f, 0f, 1f), Hit(4f, 0f, 1f)), "two rocks, one behind the other");
        }

        [Test]
        private static void NobodyWaitsWithoutACorner()
        {
            T.Check(!CloneStops.IsInDoubt(Nothing, Nothing), "nothing in the way");
            T.Check(!CloneStops.IsInDoubt(Hit(3.5f, 0f, 1f), Hit(3.5f, 0f, 1f)), "squarely at a wall");
            T.Check(!CloneStops.IsInDoubt(Hit(3.3f, 0f, 1f), Hit(3.6f, 0f, 1f)), "aslant at a wall");
            var along = Hit(0f, 0f, 1f);
            along.Inside = true;
            T.Check(!CloneStops.IsInDoubt(along, Nothing) && !CloneStops.IsInDoubt(Nothing, along), "along a wall");
        }

        [Test]
        private static void TheStopsOfACloneAreCounted()
        {
            byte next = 0;
            T.Check(CloneStops.Number(0, true) == next++, "the slide with which it comes");
            for (int dash = 1; dash <= 3; dash++) T.Check(CloneStops.Number(dash, false) == next++ && CloneStops.Number(dash, true) == next++, "dash and slide " + dash);
        }

        // clear-view-versus-who 2027-01-02_03-09-16, 49.5 s: the guest's slide stopped at 35.97, the host's at 36.70; the dash after it ended 0.7 units too far.
        [Test]
        private static void TheTwoWordsPutItRightOnce()
        {
            float fromX = 35.97f, fromY = -19.59f, x = fromX + 1f, y = fromY, wayX = 1f, wayY = 0f, offX = 36.70f - fromX, offY = -19.71f - fromY;
            x += offX;
            y += offY;
            CloneStops.BeginsThere(CloneStops.Number(0, true), offX, offY, ref fromX, ref fromY);
            ShotTargetWire.Follow(new ShotTarget { X = 36.70f, Y = -19.71f, Way = 0 }, fromX, fromY, ref x, ref y, ref wayX, ref wayY);
            T.Check(System.Math.Abs(x - 37.70f) < 0.01f && System.Math.Abs(y + 19.71f) < 0.01f, $"one unit on from where the host's began, not {x}, {y}");
            CloneStops.BeginsThere(CloneStops.Number(1, false), 5f, 5f, ref fromX, ref fromY);
            T.Check(System.Math.Abs(fromX - 36.70f) < 0.01f, "the stop of a dash says nothing of where it began");
        }

        // The same cast as on the guest: its clone was made at 34.07, the host's at 34.80, and both slid up and to the right for 0.3 s. Then each dashed to its wizard, which the host's word had put right.
        [Test]
        private static void AWordAsItIsMadePutsItsFirstDashRight()
        {
            const float Half = 0.70711f, Slide = 3f;
            float TurnOf(float x, float y) => (float)(System.Math.Atan2(-18.65f - y, 34.79f - x) * 180 / System.Math.PI); // the way to the wizard
            float hostX = 34.80f + Slide * Half, hostY = -18.71f + Slide * Half, x = 34.07f + 1f * Half, y = -18.59f + 1f * Half, wayX = Half, wayY = Half;
            float alone = TurnOf(x + 2f * Half, y + 2f * Half) - TurnOf(hostX, hostY);
            T.Check(System.Math.Abs(alone) > 10f, $"without the word {alone} degrees apart");
            T.Check(ShotTargetWire.Due(0, CloneStops.AsItIsMade) == 0, "taken up while it slides");
            ShotTargetWire.Follow(new ShotTarget { X = 34.80f, Y = -18.71f, Way = SharedRun.Way(Half, Half) }, 34.07f, -18.59f, ref x, ref y, ref wayX, ref wayY);
            x += 2f * wayX;
            y += 2f * wayY;
            T.Check(System.Math.Abs(x - hostX) < 0.05f && System.Math.Abs(y - hostY) < 0.05f && System.Math.Abs(TurnOf(x, y) - TurnOf(hostX, hostY)) < 1f, $"at {x}, {y} and not {hostX}, {hostY}");
        }

        [Test]
        private static void OnlyASlideInALongPictureWaitsForItsBeginning()
        {
            T.Check(CloneStops.CameInALongPicture(0, false, 1) && CloneStops.CameInALongPicture(0, false, 4), "over in the picture of the cast, or right after it");
            T.Check(!CloneStops.CameInALongPicture(0, true, 1), "the host's word is here");
            T.Check(!CloneStops.CameInALongPicture(0, false, 18) && !CloneStops.CameInALongPicture(0, false, 9), "at 60 and at 30 pictures a second, over a slow line");
            T.Check(!CloneStops.CameInALongPicture(CloneStops.Number(1, false), false, 1) && !CloneStops.CameInALongPicture(CloneStops.Number(1, true), false, 1), "a later stop");
        }

        [Test]
        private static void TheWordNamesThePlace()
        {
            byte[] data = ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.CloneStop, Index = 1, Cast = 300, Round = 3, Target = 1, X = 34.2f, Y = -17.84f });
            var word = ShotTargetWire.Read(data);
            T.Check(word.Kind == ShotTarget.CloneStop && word.IsAbout(1, 300, 1) && word.Round == 3 && word.X == 34.2f && word.Y == -17.84f, "over the wire");
            System.Array.Resize(ref data, data.Length - 1);
            T.Throws<EndOfStreamException>(() => ShotTargetWire.Read(data), "a word cut short");
        }
    }
}

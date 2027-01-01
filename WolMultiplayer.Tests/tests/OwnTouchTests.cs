// Network/OwnTouch.cs: the touch of the player whose Frost Surf it is counts on the host too, as far as the host can see that it may have been.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnTouchTests
    {
        private static OwnTouch Said() => new OwnTouch { Slot = 1, By = Catcher.FrostSurf, Target = TargetCaught.Enemy, EnemyId = 16449, Cast = new CastId { Skill = 2, Press = 513, Number = 4 } };

        [Test]
        private static void TheWordComesThroughAndABadOneDoesNot()
        {
            var good = OwnTouchWire.Write(Said());
            T.Equal(OwnTouchWire.Length, good.Length, "bytes");
            T.Equal(Said(), OwnTouchWire.Read(good), "as it was said");
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(good.Take(good.Length - 1).ToArray()), "a byte short");
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(good.Concat(new byte[1]).ToArray()), "a byte more");
            byte[] With(int at, byte what) { var bad = (byte[])good.Clone(); bad[at] = what; return bad; }
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(With(0, 4)), "slot 4");
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(With(2, 4)), "wizard 4");
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(With(2, TargetCaught.Nobody)), "nobody");
            T.Throws<InvalidDataException>(() => OwnTouchWire.Read(With(5, (byte)InputState.Skills)), "one button too many");
            foreach (Catcher by in Enum.GetValues(typeof(Catcher)))
                if (!OwnTouchWire.Counts(by)) T.Throws<InvalidDataException>(() => OwnTouchWire.Read(With(1, (byte)by)), by + " is the host's to say");
        }

        private static OwnTouchWire.Answer Judge(bool hasIt = true, bool began = true, bool runs = true, bool rides = true, bool over = false, bool canStop = true, float gap = 0.4f, bool isLate = false) =>
            OwnTouchWire.Judge(hasIt, began, runs, rides, over, canStop, gap, isLate);

        [Test]
        private static void ATouchAtTheEdgeOfTheReachCounts()
        {
            T.Equal(OwnTouchWire.Answer.Take, Judge(), "the host's passed 0.4 units beside it");
            T.Equal(OwnTouchWire.Answer.Take, Judge(gap: OwnTouchWire.SpareReach), "just near enough");
            T.Equal(OwnTouchWire.Answer.Take, Judge(isLate: true), "in the last frame too");
        }

        [Test]
        private static void TheHostsCopyMayComeALittleLater()
        {
            foreach (bool late in new[] { false, true })
            {
                var want = late ? OwnTouchWire.Answer.No : OwnTouchWire.Answer.Wait;
                T.Equal(want, Judge(began: false, runs: false, rides: false, isLate: late), "its cast has not begun");
                T.Equal(want, Judge(rides: false, over: true, isLate: late), "it has not landed: the clock of the ride stands, as after a touch");
                T.Equal(want, Judge(gap: OwnTouchWire.SpareReach + 0.1f, isLate: late), "it has not come so far");
                T.Equal(want, Judge(canStop: false, isLate: late), "that one cannot be touched right now");
            }
        }

        [Test]
        private static void WhatCannotHaveBeenDoesNotCount()
        {
            T.Equal(OwnTouchWire.Answer.No, Judge(hasIt: false, began: false, runs: false), "no such arcana on that button");
            T.Equal(OwnTouchWire.Answer.No, Judge(over: true), "the host's has met somebody itself");
            T.Equal(OwnTouchWire.Answer.No, Judge(runs: false), "a blow threw the wizard out of it, or its time was over");
        }
    }
}

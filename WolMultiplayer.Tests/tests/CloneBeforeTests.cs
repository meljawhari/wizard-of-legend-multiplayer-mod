// A clone that dashed along with a dash that the host's wizard never did is as before (CloneDashes.NeverWas).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CloneBeforeTests
    {
        private static CastId Cast(ushort press, byte number = 1, int skill = 1) => new CastId { Skill = skill, Press = press, Number = number };

        // clear-view-versus-who 2027-01-02_06-37-15: press 2411 at 51.606 s, refused at 51.641 s. The host's clones set off at 51.711 and 51.777 s, from where they had stood.
        [Test]
        private static void AtRestItStandsWhereItStoodAndItsClockRanOn()
        {
            var before = new CloneBefore { Dash = Cast(2411), Dashes = 1, X = 34.21f, Y = -15.68f, WayY = 1f, At = 51.606f, LeftSec = 0.105f };
            T.Check(before.IsOf(Cast(2411), true) && before.GoesBack(2, 1), "the refused dash, and the host has not spoken of that dash of the clone");
            before.Now(51.641f, out float x, out float y, out float left);
            T.Check(x == 34.21f && y == -15.68f, "where it stood");
            T.Check(System.Math.Abs(51.641f + left - 51.711f) < 0.001f, $"it goes off as the host's does, not {left} s later");
        }

        [Test]
        private static void ASlideGoesOnToItsEnd()
        {
            var before = new CloneBefore { Slides = true, WayX = 1f, At = 10f, LeftSec = 0.2f };
            before.Now(10.05f, out float x, out _, out float left);
            T.Check(System.Math.Abs(x - 0.5f) < 0.001f && System.Math.Abs(left - 0.15f) < 0.001f, $"in the middle: {x}, {left}");
            before.Now(10.5f, out x, out _, out left);
            T.Check(System.Math.Abs(x - 2f) < 0.001f && left == CloneBefore.LeastSec, $"past its end: {x}, {left}");
        }

        [Test]
        private static void OnlyTheDashThatNeverWasIsTakenBack()
        {
            var before = new CloneBefore { Dash = Cast(2411, 2), Dashes = 1 };
            T.Check(!before.IsOf(Cast(2215), true) && !before.IsOf(Cast(2411, 2, 0), true), "another press, another button");
            T.Check(!before.IsOf(Cast(2411), false) && before.IsOf(Cast(2411), true), "the second dash of a press goes only if all after the first do");
            T.Check(!new CloneBefore().IsOf(new CastId(), true), "no cast");
            T.Check(!before.GoesBack(2, 2), "the host's clone has begun that dash by its own clock");
            T.Check(!before.GoesBack(3, 1), "it is in the next one already");
        }
    }
}

// When a wizard that appears on a guest's screen is somebody who joins.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ArrivalsTests
    {
        [Test]
        private static void WhoComesLaterThanTheOthersJoins()
        {
            var here = new Arrivals(4);
            T.Check(!here.Joins(0, 100f), "the first");
            T.Check(!here.Joins(1, 100.5f), "right after it, as at every start of a scene");
            T.Check(here.Joins(2, 130f), "half a minute later");
            T.Check(here.Joins(1, 150f), "back again");
            here.SceneBegins();
            T.Check(!here.Joins(0, 160f), "the first of the next scene");
            T.Check(!here.Joins(2, 160.2f), "the next scene, together");
        }

        [Test]
        private static void AWizardCameThroughAPortalUnlessTheGamePickedZero()
        {
            T.Check(!Arrivals.ThroughPortal(0f, 0f, 0f, 0f), "no free place: it stays where it was created");
            T.Check(!Arrivals.ThroughPortal(0f, 0f, 0.01f, 0f), "rounded on the wire");
            T.Check(Arrivals.ThroughPortal(20f, -88f, 20f, -88f), "the museum: the place that the game picked is the one where it was created");
            T.Check(Arrivals.ThroughPortal(0f, 5f, 0f, 5f) && Arrivals.ThroughPortal(5f, 0f, 5f, 0f), "only 0,0 itself counts as none");
            T.Check(Arrivals.ThroughPortal(0f, 0f, 1f, 0f) && Arrivals.ThroughPortal(0f, 0f, 0f, -1f), "beside the first wizard");
        }

        [Test]
        private static void InTheArenaNoTwoArriveAtOnePlace()
        {
            T.Check(Arrivals.BesideX(0) == 0f && Arrivals.BesideY(0) == 0f, "the first one stays where it was created");
            for (int a = 0; a < 4; a++)
                for (int b = 0; b < a; b++)
                    T.Check(Arrivals.BesideX(a) != Arrivals.BesideX(b) || Arrivals.BesideY(a) != Arrivals.BesideY(b), $"{a} and {b}");
        }

        [Test]
        private static void AWizardIsNotItsOwnCompany()
        {
            var here = new Arrivals(4);
            here.Joins(1, 100f);
            T.Check(!here.Joins(1, 120f), "alone, and appears again");
        }
    }

    // Network/LampsWire.cs
    internal static class LampsWireTests
    {
        [Test]
        private static void EveryLampHasItsBit()
        {
            ushort some = LampsWire.Read(LampsWire.Write(0x8005));
            for (int lamp = 0; lamp < LampsWire.MaxLamps; lamp++)
                T.Equal(lamp == 0 || lamp == 2 || lamp == 15, LampsWire.Stands(some, lamp), "lamp " + lamp);
            T.Check(LampsWire.Stands(0, LampsWire.MaxLamps), "one that the message has no room for stays");
            foreach (int length in new[] { 0, 1, 3 })
                T.Throws<System.IO.InvalidDataException>(() => LampsWire.Read(new byte[length]), length + " bytes");
        }
    }
}

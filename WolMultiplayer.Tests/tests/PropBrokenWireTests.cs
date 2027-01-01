// Network/PropBrokenWire.cs.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PropBrokenWireTests
    {
        private static PropBroken Pot(PropEnd end = PropEnd.Killed) => new PropBroken
        {
            End = end, Type = PropBrokenWire.TypeOf("Pot"), HomeX = 12.5f, HomeY = -40.25f, X = 13f, Y = -41f, PushX = 3.5f, PushY = -8f, Count = 2, Look = 0x1234, OfLook = 1
        };

        private static PropBroken ByAShot()
        {
            var pot = Pot();
            pot.Shot = -123456789;
            pot.ShotX = 12.75f;
            pot.ShotY = -41.5f;
            return pot;
        }

        // crate-shot 2026-12-29_02-02-22, tree-co-op: the spark at the wall inside a tree was missing on the guest.
        [Test]
        private static void ThatAShotEndedAtTheWallComesWithIt()
        {
            foreach (bool atWall in new[] { true, false })
            {
                var tree = ByAShot();
                tree.AtWall = atWall;
                var message = new PropBrokenMessage();
                message.Props.Add(tree);
                T.Check(PropBrokenWire.ReadReport(PropBrokenWire.Write(message)).Equals(tree), "a guest says it too: " + atWall);
            }
            var noShot = Pot();
            noShot.AtWall = true;
            var wrong = new PropBrokenMessage();
            wrong.Props.Add(noShot);
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(PropBrokenWire.Write(wrong)), "at a wall, but no shot");
        }

        // ground-aims 2026-12-27_19-43-55, 87.3 s: the guest broke an icicle by the host's word and showed no splash of the water bomb.
        [Test]
        private static void TheLookOfTheBlowComesWithIt()
        {
            foreach (byte element in new byte[] { 0, 1, HitLook.MostElement })
            {
                var look = new HitLook { Element = element, Critical = element == 1, FromStatus = element == 0, Spark = SparkSize.Large, From = HitLook.Directions - 1 };
                T.Check(look.Bits != 0 && HitLook.Of(look.Bits).Equals(look), "element " + element);
                var pot = Pot();
                pot.Blow = look.Bits;
                var message = new PropBrokenMessage();
                message.Props.Add(pot);
                T.Check(PropBrokenWire.ReadReport(PropBrokenWire.Write(message)).Equals(pot), "a guest says it too");
            }
            T.Check(new HitLook().Bits != 0, "fire from the right without a spark is not \"not known\"");
            var bad = Pot();
            bad.Blow = new HitLook { Element = HitLook.MostElement + 1 }.Bits;
            var wrong = new PropBrokenMessage();
            wrong.Props.Add(bad);
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(PropBrokenWire.Write(wrong)), "no such element");
        }

        private static byte[] Bytes(int count, PropEnd end = PropEnd.Killed, bool newFloor = false, bool earlier = false)
        {
            var message = new PropBrokenMessage { NewFloor = newFloor, Earlier = earlier };
            for (int i = 0; i < count; i++) message.Props.Add(Pot(end));
            return PropBrokenWire.Write(message);
        }

        [Test]
        private static void RoundTrip()
        {
            foreach (PropEnd end in Enum.GetValues(typeof(PropEnd)))
            {
                var read = PropBrokenWire.Read(Bytes(2, end, earlier: true));
                T.Check(read.Earlier && !read.NewFloor && read.Props.Count == 2 && read.Props[1].Equals(Pot(end)), "changed on the way: " + end);
            }
            var empty = PropBrokenWire.Read(Bytes(0, newFloor: true));
            T.Check(empty.NewFloor && !empty.Earlier && empty.Props.Count == 0, "new floor");
        }

        [Test]
        private static void TheHostNamesTheShotAndAGuestItsOwn()
        {
            var message = new PropBrokenMessage();
            message.Props.Add(ByAShot());
            message.Props.Add(Pot());
            var read = PropBrokenWire.Read(PropBrokenWire.Write(message));
            T.Check(read.Props[0].Equals(ByAShot()) && read.Props[1].Equals(Pot()), "with and without one");
            message.Props.RemoveAt(1);
            T.Check(PropBrokenWire.ReadReport(PropBrokenWire.Write(message)).Equals(ByAShot()), "a guest's");
            var ranInto = ByAShot();
            ranInto.End = PropEnd.Touched;
            message.Props[0] = ranInto;
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(PropBrokenWire.Write(message)), "run into, and by a shot");
            var nowhere = ByAShot();
            nowhere.ShotY = float.PositiveInfinity;
            message.Props[0] = nowhere;
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(PropBrokenWire.Write(message)), "no place");
        }

        [Test]
        private static void AFullMessageFitsAndOneMoreIsRefused()
        {
            T.Check(Bytes(PropBrokenWire.MaxProps).Length <= MsgPolicy.HostInboundMax, "size");
            T.Equal(PropBrokenWire.MaxProps, PropBrokenWire.Read(Bytes(PropBrokenWire.MaxProps)).Props.Count, "full");
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(Bytes(PropBrokenWire.MaxProps + 1)), "one more");
        }

        [Test]
        private static void AGuestReportsOnePropOnly()
        {
            T.Check(PropBrokenWire.ReadReport(Bytes(1)).Equals(Pot()), "killed");
            T.Check(PropBrokenWire.ReadReport(Bytes(1, PropEnd.Touched)).End == PropEnd.Touched, "touched");
            var touched = Pot(PropEnd.Touched);
            (touched.ShotX, touched.ShotY) = (13.5f, -39f);
            var said = new PropBrokenMessage();
            said.Props.Add(touched);
            T.Check(PropBrokenWire.ReadReport(PropBrokenWire.Write(said)).Equals(touched), "and where the wizard stood");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(0)), "none");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(2)), "two");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, newFloor: true)), "new floor");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, earlier: true)), "earlier");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, PropEnd.Broken)), "by the game");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, PropEnd.Fell)), "fell");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, PropEnd.Moved)), "moved: the host's word");
            T.Throws<InvalidDataException>(() => PropBrokenWire.ReadReport(Bytes(1, PropEnd.Slides)), "slides: the host's word");
            T.Check(PropBrokenWire.Read(Bytes(1, PropEnd.Slides)).Props[0].End == PropEnd.Slides, "the host may say so");
        }

        [Test]
        private static void AGuestPushesNoHarderThanTheGame()
        {
            PropBroken Pushed(float x, float y)
            {
                var message = new PropBrokenMessage();
                var pot = Pot();
                pot.PushX = x;
                pot.PushY = y;
                message.Props.Add(pot);
                return PropBrokenWire.ReadReport(PropBrokenWire.Write(message));
            }
            var most = Pushed(0f, -PropBrokenWire.StrongestPush);
            T.Check(most.PushX == 0f && most.PushY == -PropBrokenWire.StrongestPush, "the strongest blow stays");
            var far = Pushed(3000f, -4000f);
            T.Check(Math.Abs(far.PushX - 135f) < 0.01f && Math.Abs(far.PushY + 180f) < 0.01f, "the same way, but no further");
            var huge = Pushed(float.MaxValue, float.MaxValue);
            T.Check(Math.Abs(huge.PushX - huge.PushY) < 0.01f && huge.PushX > 159f && huge.PushX < 160f, "the largest number there is");
        }

        [Test]
        private static void BadBytesAreRefused()
        {
            var good = Bytes(1);
            void Spoiled(int at, byte value, string what)
            {
                var data = (byte[])good.Clone();
                data[at] = value;
                T.Throws<InvalidDataException>(() => PropBrokenWire.Read(data), what);
            }
            Spoiled(0, 4, "flag");
            Spoiled(1, 2, "count");
            Spoiled(2, 6, "end");
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            for (int length = 2; length < good.Length; length++)
                T.Throws<InvalidDataException>(() => PropBrokenWire.Read(good.Take(length).ToArray()), "cut to " + length);
            var nan = new PropBrokenMessage();
            nan.Props.Add(new PropBroken { X = float.NaN, Count = 1 });
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(PropBrokenWire.Write(nan)), "NaN");
            var none = new PropBrokenMessage();
            none.Props.Add(new PropBroken());
            T.Throws<InvalidDataException>(() => PropBrokenWire.Read(PropBrokenWire.Write(none)), "count 0");
        }

        // Every class of the game that can be broken, so that two never look the same.
        [Test]
        private static void ClassNamesStayApart()
        {
            var names = new[] { "BalloonDestructible", "BarricadedDoor", "Blockcade", "Candelabra", "Destructible", "EarthSprout",
                "ExplosiveBarrel", "FinalBossTorch", "HealthCrystal", "Icicle", "OutfitDestructible", "Painting", "PlantDestructible",
                "Planter", "Pot", "RockDestructible", "Torch", "TreasureChest", "TreasureChestElemental", "TreasureChestParty",
                "Tree", "WallCalendar", "WallTorch", "Window", "WoodDestructible" };
            T.Equal(names.Length, names.Select(PropBrokenWire.TypeOf).Distinct().Count(), "types");
        }
    }
}

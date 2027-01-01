// Network/StruckWire.cs: elemental chests and candles go by the host's blows.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StruckWireTests
    {
        private static byte[] One(StruckKind kind, byte state, float x = 1f) =>
            StruckWire.Write(new StruckMessage { Things = { new Struck { Kind = kind, State = state, X = x, Y = -2.5f } } });

        [Test]
        private static void TheOrderOfTheBlowsIsKept()
        {
            var sent = new StruckMessage { Earlier = true };
            foreach (byte state in new byte[] { 1, 2, 0, 1 }) sent.Things.Add(new Struck { Kind = StruckKind.Chest, State = state, X = 4f, Y = 5f });
            sent.Things.Add(new Struck { Kind = StruckKind.Candle, State = 1, X = -6f });
            var back = StruckWire.Read(StruckWire.Write(sent));
            T.Check(back.Earlier && !back.NewFloor && back.Things.SequenceEqual(sent.Things), "changed on the way");
        }

        [Test]
        private static void WhatCannotBeIsRefused()
        {
            void Refused(byte[] data, string what) => T.Throws<InvalidDataException>(() => StruckWire.Read(data), what);
            StruckWire.Read(One(StruckKind.Chest, ChestWire.MaxElements));
            StruckWire.Read(One(StruckKind.Candle, 1));
            StruckWire.Read(One(StruckKind.Heavy, 0));
            Refused(One(StruckKind.Chest, ChestWire.MaxElements + 1), "more elements than a chest has");
            Refused(One(StruckKind.Candle, 2), "a candle with a third state");
            Refused(One(StruckKind.Heavy, 1), "a heavy blow with a state");
            Refused(One(StruckKind.Blow + 1, 0), "an unknown thing");
            Refused(One(StruckKind.Chest, 1, float.NaN), "no place");
            Refused(One(StruckKind.Chest, 1).Concat(new byte[1]).ToArray(), "extra byte");
            Refused(One(StruckKind.Chest, 1).Take(13).ToArray(), "cut short");
            var many = new StruckMessage();
            for (int i = 0; i <= StruckWire.MaxThings; i++) many.Things.Add(new Struck());
            Refused(StruckWire.Write(many), "too many");
        }

        [Test]
        private static void LeavesSayWhoseBlowItWas()
        {
            foreach (int color in new[] { 0, 1, 4 })
                foreach (bool small in new[] { false, true })
                    for (int slot = -1; slot < 4; slot++)
                    {
                        byte state = StruckWire.Leaves(color, small, slot);
                        StruckWire.Read(One(StruckKind.Leaves, state));
                        StruckWire.ReadLeaves(state, out int c, out bool s, out int by);
                        T.Check(c == color && s == small && by == slot, $"{color}, {small}, {slot} came as {c}, {s}, {by}");
                    }
            T.Throws<InvalidDataException>(() => StruckWire.Read(One(StruckKind.Leaves, StruckWire.Leaves(5, false, 0))), "a sixth color");
            T.Throws<InvalidDataException>(() => StruckWire.Read(One(StruckKind.Leaves, StruckWire.Leaves(0, false, 4))), "a fifth wizard");
        }

        [Test]
        private static void ABlowSaysHowItLookedAndWhoseItWas()
        {
            byte[] Told(byte state, ushort look, StruckKind kind = StruckKind.Blow) =>
                StruckWire.Write(new StruckMessage { Things = { new Struck { Kind = kind, State = state, Look = look, X = 2f, Y = -5.25f } } });
            var air = new HitLook { Element = 3, Spark = SparkSize.Small, From = 40 };
            foreach (bool flashes in new[] { false, true })
                for (int slot = -1; slot < 4; slot++)
                {
                    var back = StruckWire.Read(Told(StruckWire.Blow(flashes, slot), air.Bits)).Things.Single();
                    StruckWire.ReadBlow(back.State, out bool f, out int by);
                    var look = HitLook.Of(back.Look);
                    T.Check(f == flashes && by == slot && back.X == 2f && back.Y == -5.25f, $"{flashes}, {slot} came as {f}, {by}");
                    T.Check(look.Element == 3 && look.Spark == SparkSize.Small && look.From == 40, "the look came as another");
                }
            T.Throws<InvalidDataException>(() => StruckWire.Read(Told(StruckWire.Blow(false, 0), 0)), "a blow without a look");
            T.Throws<InvalidDataException>(() => StruckWire.Read(Told(StruckWire.Blow(false, 4), air.Bits)), "a fifth wizard");
            T.Throws<InvalidDataException>(() => StruckWire.Read(Told(2, air.Bits)), "a bit without a meaning");
            T.Throws<InvalidDataException>(() => StruckWire.Read(Told(StruckWire.Blow(false, 0), 10 ^ 15)), "an element that the game does not have");
            T.Throws<InvalidDataException>(() => StruckWire.Read(Told(1, air.Bits, StruckKind.Candle)), "a candle with a look");
        }

        // The game plays a critical blow at the body of what it hits. The thing's own place is its foot: crate-shot 2026-12-29_23-36-25, 0.75 units below for an icicle. The code is read.
        [Test]
        private static void AHeavyBlowIsToldWhereTheGameLetsItSound()
        {
            if (!(SuiteTests.Root() is string root)) return;
            string code = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.Combine(root, "WolMultiplayer"), "StruckSync.cs"));
            int begins = code.IndexOf("static void TellHeavy(", System.StringComparison.Ordinal), ends = code.IndexOf("StruckKind.Heavy", begins + 1, System.StringComparison.Ordinal);
            T.Check(begins > 0 && ends > begins && code.Substring(begins, ends - begins).Contains("HitLooks.PlaceOf(thing)"), "the place of its body");
        }

        [Test]
        private static void AGuestsChestShowsWhatTheHostsHas()
        {
            void Case(int shown, int told, int steps, bool over)
            {
                T.Equal(steps, StruckWire.Steps(shown, told, out bool startsOver), $"steps from {shown} to {told}");
                T.Equal(over, startsOver, $"starts over from {shown} to {told}");
            }
            Case(0, 1, 1, false); // the usual one
            Case(1, 2, 1, false);
            Case(0, 3, 3, false); // for one who joins
            Case(2, 0, 0, true);  // a wrong element
            Case(0, 0, 0, true);  // a wrong one at once is shown too
            Case(2, 1, 1, true);
            Case(2, 2, 0, false);
        }
    }
}

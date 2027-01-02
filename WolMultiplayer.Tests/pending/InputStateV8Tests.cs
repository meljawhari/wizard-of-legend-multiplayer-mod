// InputState v8 (PLAN 2.2 item 4), built in once W1-A is merged:
// [u8 slot][u16 seq][f32 mx][f32 my][f32 ax][f32 ay][u16 held][u16 pressed][u16 released]
// [u8 aim options][u8 mouse distance * 32] = 27 bytes. (PLAN has no aim options.)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class InputStateV8Tests
    {
        private const int Size = 45; // 1 + 2 + 4*4 + 3*2 + 2 + 7 (the shot, with the rest of a swing's name) + 6 (the name of the last cast) + 1 (what the cast cut short) + 1 (a run-out: none) + 1 (where it looks) + 2 (which way it ran last)

        private static byte[] Serialize(InputState s, ushort allowed = 0xFFFF)
        {
            var ms = new MemoryStream();
            s.Write(new BinaryWriter(ms), allowed);
            return ms.ToArray();
        }

        private static InputState Deserialize(byte[] data) => InputState.Read(new BinaryReader(new MemoryStream(data)));

        private static InputState Typical() => new InputState
        {
            Slot = 2,
            Seq = 0x0201,
            MoveVector = new Vector2(0.5f, -0.5f),
            AimVector = new Vector2(-0.25f, 0.75f),
            HeldButtons = new HashSet<string> { "Skill0", "Interact" },
            PressedButtons = new HashSet<string> { "Skill0" },
            ReleasedButtons = new HashSet<string> { "Confirm" },
            Options = AimOptions.MouseAim | AimOptions.LockAim,
            MouseDistance = 2.25f,
            Shot = 5, ShotMore = 0x1B2C3D4E, ShotWay = new Vector2(0f, 1f), Hand = 0xA5C312345678, Cut = 0x27, Looks = 3, StopWay = new Vector2(-1f, 0f),
        };

        private static byte[] Frame(byte slot, ushort seq, float mx, float my, float ax, float ay,
                                    ushort held, ushort pressed, ushort released, byte options = 0, byte mouse = 0, byte shot = 0, ushort way = 0, ulong hand = 0, byte looks = 0, byte cut = 0, uint more = 0, sbyte stopX = 0, sbyte stopY = 0)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(slot); w.Write(seq);
            w.Write(mx); w.Write(my); w.Write(ax); w.Write(ay);
            w.Write(held); w.Write(pressed); w.Write(released);
            w.Write(options); w.Write(mouse);
            w.Write(shot); w.Write(more); w.Write(way); w.Write((uint)hand); w.Write((ushort)(hand >> 32)); w.Write(cut);
            w.Write((byte)0); // no run out of a cast
            w.Write(looks);
            w.Write(stopX); w.Write(stopY);
            return ms.ToArray();
        }

        private static void RoundTrip(InputState a, string what)
        {
            var bytes = Serialize(a);
            T.Equal(Size, bytes.Length, what + " size");
            var b = Deserialize(bytes);
            T.Equal(a.Slot, b.Slot, what + " slot");
            T.Equal(a.Seq, b.Seq, what + " seq");
            T.Equal(a.MoveVector.x, b.MoveVector.x, what + " move.x");
            T.Equal(a.MoveVector.y, b.MoveVector.y, what + " move.y");
            T.Equal(a.AimVector.x, b.AimVector.x, what + " aim.x");
            T.Equal(a.AimVector.y, b.AimVector.y, what + " aim.y");
            T.Check(a.HeldButtons.SetEquals(b.HeldButtons), what + " held set differs");
            T.Check(a.PressedButtons.SetEquals(b.PressedButtons), what + " pressed set differs");
            T.Check(a.ReleasedButtons.SetEquals(b.ReleasedButtons), what + " released set differs");
            T.Equal(a.Options, b.Options, what + " aim options");
            T.Equal(a.MouseDistance, b.MouseDistance, what + " mouse distance");
            T.Equal(a.Shot, b.Shot, what + " shot");
            T.Equal(a.ShotMore, b.ShotMore, what + " rest of the swing's name");
            T.Equal(a.Hand, b.Hand, what + " hand");
            T.Equal(a.Cut, b.Cut, what + " cut");
            T.Equal(a.Looks, b.Looks, what + " look");
            T.Equal(a.StopWay.x, b.StopWay.x, what + " stop way x");
            T.Equal(a.StopWay.y, b.StopWay.y, what + " stop way y");
            T.Check(a.Shot == 0 || (Math.Abs(a.ShotWay.x - b.ShotWay.x) < 0.0002f && Math.Abs(a.ShotWay.y - b.ShotWay.y) < 0.0002f), what + " way of the shot");
        }

        [Test]
        private static void WireLayout()
        {
            var want = Frame(2, 0x0201, 0.5f, -0.5f, -0.25f, 0.75f, 0x41, 0x01, 0x80, 0x0A, 72, 5, 0x4000, 0xA5C312345678, 3, 0x27, 0x1B2C3D4E, -127);
            T.Check(want.SequenceEqual(Serialize(Typical())), "frame differs from PLAN 2.2: " + BitConverter.ToString(Serialize(Typical())));
        }

        [Test]
        private static void RoundTrips()
        {
            RoundTrip(new InputState(), "empty");
            RoundTrip(Typical(), "typical");
            foreach (float turn in new[] { -3.1f, -1.5f, -0.01f, 0f, 0.7f, 3.14159f })
                RoundTrip(new InputState { Shot = 2, ShotWay = new Vector2((float)Math.Cos(turn), (float)Math.Sin(turn)) }, "turned by " + turn);
            var all = InputCapture.GameplayActions;
            RoundTrip(new InputState
            {
                Slot = 255, Seq = ushort.MaxValue, MoveVector = new Vector2(1f, 0f), AimVector = new Vector2(0f, -1f),
                HeldButtons = new HashSet<string>(all), PressedButtons = new HashSet<string>(all),
                ReleasedButtons = new HashSet<string>(all),
            }, "max");
        }

        [Test]
        private static void UnknownBitsAndNamesAreIgnored()
        {
            var s = Deserialize(Frame(0, 0, 0, 0, 0, 0, 0xFF00, 0x8001, 0xFFFF));
            T.Equal(0, s.HeldButtons.Count, "bits above the table");
            T.Check(s.PressedButtons.SetEquals(new[] { "Skill0" }), "bit 0 kept beside an unknown bit");
            T.Equal(8, s.ReleasedButtons.Count, "all bits");
            var odd = new InputState { HeldButtons = new HashSet<string> { "Pause", "Skill1" } };
            T.Check(Deserialize(Serialize(odd)).HeldButtons.SetEquals(new[] { "Skill1" }), "name outside the table");
        }

        // The other guests' copies of a wizard need its options too; a far pointer stays far.
        [Test]
        private static void AimOptionsReachEveryCopy()
        {
            var all = AimOptions.Gamepad | AimOptions.MouseAim | AimOptions.MouseDash | AimOptions.LockAim;
            var s = Deserialize(Serialize(new InputState { Options = all, MouseDistance = 500f }, InputState.PuppetButtons));
            T.Equal(all, s.Options, "options");
            T.Check(s.MouseDistance > 7.9f, "far pointer: " + s.MouseDistance);
            s = Deserialize(Serialize(new InputState { MouseDistance = 2.24f }));
            T.Check(s.MouseDistance < 2.25f && s.MouseDistance > 2.2f, "just inside the melee limit: " + s.MouseDistance);
        }

        // What other guests receive must not press Interact or Confirm a second time.
        [Test]
        private static void PuppetCopyNeverInteracts()
        {
            var all = InputCapture.GameplayActions;
            var s = new InputState
            {
                HeldButtons = new HashSet<string>(all), PressedButtons = new HashSet<string>(all),
                ReleasedButtons = new HashSet<string>(all),
            };
            var copy = Deserialize(Serialize(s, InputState.PuppetButtons));
            foreach (var set in new[] { copy.HeldButtons, copy.PressedButtons, copy.ReleasedButtons })
                T.Check(set.SetEquals(all.Take(6)), "puppet copy: " + string.Join(",", set));
        }

        [Test]
        private static void HostileVectorsComeOutSane()
        {
            float[] nasty = { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, float.MinValue, 1e30f, -5f, 1f, 0f };
            foreach (float x in nasty)
                foreach (float y in nasty)
                {
                    var s = Deserialize(Frame(1, 0, x, y, y, x, 0, 0, 0, stopX: sbyte.MinValue, stopY: sbyte.MaxValue));
                    foreach (var v in new[] { s.MoveVector, s.AimVector, s.StopWay })
                    {
                        double length = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y);
                        T.Check(length <= 1.0001, $"({x}, {y}) gave ({v.x}, {v.y})");
                    }
                }
        }

        [Test]
        private static void TooShortThrows()
        {
            var full = Serialize(Typical());
            for (int len = 0; len < Size; len++)
            {
                var cut = Hostile.Cut(full, len);
                T.Throws<EndOfStreamException>(() => Deserialize(cut), $"cut to {len}/{Size} bytes");
            }
        }

        [Test]
        private static void RandomBytes()
        {
            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(601, 5000, 40).Concat(Hostile.Mutated(602, 5000, Serialize(Typical()))))
                bad.Run(() =>
                {
                    var s = Deserialize(data);
                    double length = (double)s.MoveVector.x * s.MoveVector.x + (double)s.MoveVector.y * s.MoveVector.y;
                    if (!(length <= 1.001)) T.Check(false, what + ": move vector " + length);
                }, what);
            T.Check(!bad.Any, "InputState noise: " + bad);
        }
    }
}

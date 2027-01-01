// InputState codec, current (v7 layout) format: [slot][4 floats][3 x (i32 count, strings)].
// Dropped from the build once W1-A is merged (pending/InputStateV8Tests.cs replaces it).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class InputStateTests
    {
        private static InputState Typical() => new InputState
        {
            Slot = 2,
            MoveVector = new Vector2(1f, -0.5f),
            AimVector = new Vector2(-0.25f, 0.75f),
            HeldButtons = new HashSet<string> { "Skill0", "Interact" },
            PressedButtons = new HashSet<string> { "Skill0" },
            ReleasedButtons = new HashSet<string> { "Confirm" },
        };

        private static HashSet<string> Buttons(int n) =>
            new HashSet<string>(Enumerable.Range(0, n).Select(i => "Button" + i));

        private static void RoundTrip(InputState a, string what)
        {
            var b = InputState.Deserialize(a.Serialize());
            T.Equal(a.Slot, b.Slot, what + " slot");
            T.Equal(a.MoveVector.x, b.MoveVector.x, what + " move.x");
            T.Equal(a.MoveVector.y, b.MoveVector.y, what + " move.y");
            T.Equal(a.AimVector.x, b.AimVector.x, what + " aim.x");
            T.Equal(a.AimVector.y, b.AimVector.y, what + " aim.y");
            T.Check(a.HeldButtons.SetEquals(b.HeldButtons), what + " held set differs");
            T.Check(a.PressedButtons.SetEquals(b.PressedButtons), what + " pressed set differs");
            T.Check(a.ReleasedButtons.SetEquals(b.ReleasedButtons), what + " released set differs");
        }

        [Test]
        private static void RoundTrips()
        {
            RoundTrip(new InputState(), "empty");
            RoundTrip(Typical(), "typical");
            RoundTrip(new InputState
            {
                Slot = 255,
                MoveVector = new Vector2(float.MinValue, float.MaxValue),
                HeldButtons = Buttons(64), PressedButtons = Buttons(64), ReleasedButtons = Buttons(64),
            }, "max");
        }

        [Test]
        private static void TruncationAtEveryOffsetThrows()
        {
            var full = Typical().Serialize();
            for (int len = 0; len < full.Length; len++)
            {
                var cut = full.Take(len).ToArray();
                T.Throws<EndOfStreamException>(() => InputState.Deserialize(cut), $"cut to {len}/{full.Length} bytes");
            }
        }

        [Test]
        private static void OutOfRangeSetCountThrows()
        {
            var empty = new InputState().Serialize(); // counts at 17, 21, 25
            foreach (int offset in new[] { 17, 21, 25 })
                foreach (int count in new[] { -1, int.MinValue, 65, int.MaxValue })
                {
                    var bad = (byte[])empty.Clone();
                    BitConverter.GetBytes(count).CopyTo(bad, offset);
                    T.Throws<InvalidDataException>(() => InputState.Deserialize(bad), $"count {count} at byte {offset}");
                }
        }

        [Test]
        private static void BadInput()
        {
            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(301, 3000, 80).Concat(Hostile.Mutated(302, 3000, Typical().Serialize())))
                bad.Run(() => InputState.Deserialize(data), what);
            T.KnownDefect(bad.Any, "InputState (v7) throws other than InvalidData/EndOfStream: " + bad);
        }
    }
}

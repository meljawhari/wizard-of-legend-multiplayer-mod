using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // RingWay 0x6E, host to guests: [u8 slot][u8 heading, see Heading]: the way of this wizard behind which its Chaos Weapons stand on the host, see WeaponRing.cs.
    // Uses no Unity type.
    internal static class RingWayWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(int slot, byte heading) => new[] { (byte)slot, heading };

        internal static byte Read(byte[] data, out int slot)
        {
            if (data.Length != 2 || data[0] > MaxSlot || data[1] == 0) throw new InvalidDataException("one slot 0..3 and a way expected");
            slot = data[0];
            return data[1];
        }
    }

    // The ways of the rings: what the host told last of each wizard, and on a guest how long that holds. Uses no Unity type.
    internal sealed class RingWords
    {
        internal const float AgainSec = 1f;  // said again though it is the same: for who joins, and it says that the weapons are still there
        internal const float HoldsSec = 2.5f; // two of those may come late
        internal const float OwnSec = 0.3f;  // the own wizard has just walked by itself: the host's word is as old as the way there and back
        private const int Same = 2;          // steps of Heading: 3 degrees are a tenth of a unit at the ring

        private readonly byte[] _way;
        private readonly float[] _at;
        private float _walkedAt = float.NegativeInfinity;

        internal RingWords(int slots)
        {
            _way = new byte[slots];
            _at = new float[slots];
        }

        /// <summary>Host: the ring stands for this way now. True: the guests have to hear it.</summary>
        internal bool Tells(int slot, byte heading, float now)
        {
            if (heading == 0 || _way[slot] != 0 && now - _at[slot] < AgainSec && Apart(heading, _way[slot]) <= Same) return false;
            Hear(slot, heading, now);
            return true;
        }

        internal void Hear(int slot, byte heading, float now)
        {
            _way[slot] = heading;
            _at[slot] = now;
        }

        /// <summary>Guest: the host's way for this ring, 0 = none that still holds.</summary>
        internal byte Of(int slot, float now) => _way[slot] != 0 && now - _at[slot] < HoldsSec ? _way[slot] : (byte)0;

        /// <summary>Guest, own wizard: whether its ring goes by its own body. It does while the player walks or dashes, and a moment longer.</summary>
        internal bool GoesByItself(bool walks, float now)
        {
            if (walks) _walkedAt = now;
            return now - _walkedAt < OwnSec;
        }

        internal void Clear()
        {
            Array.Clear(_way, 0, _way.Length);
            Array.Clear(_at, 0, _at.Length);
            _walkedAt = float.NegativeInfinity;
        }

        private static int Apart(byte one, byte other)
        {
            int steps = Math.Abs(one - other);
            return Math.Min(steps, Heading.Steps - steps);
        }
    }
}

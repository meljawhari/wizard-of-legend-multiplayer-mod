using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>What a guest says of its own wizard's cast: it met this one here, and is over with that.</summary>
    internal struct OwnTouch
    {
        public byte Slot;     // the sender's: the host writes it
        public Catcher By;
        public byte Target;   // a wizard, or TargetCaught.Enemy
        public ushort EnemyId; // 0 for a wizard
        public CastId Cast;
    }

    // OwnTouch 0x6C, guest to host, reliable: [u8 slot][u8 what][u8 wizard, or 0xFF][u16 enemy id][u8 skill button][u16 press][u8 cast].
    // An arcana that rides on until it meets somebody ends there. Where that one stood at the edge of its reach the two screens disagreed, and the host's ride went on for seconds in which
    // its player already did something else. The host goes by the player's touch then, but only by what it can see itself: that very cast rides, that one can stop it and is near.
    // The word says nothing about a place or a blow. All that a guest that lies can win is that its ride ends SpareReach before it would touch. No Unity types: the unit tests link this file.
    internal static class OwnTouchWire
    {
        internal const int Length = 9;

        internal const float WaitSec = 0.25f;    // the host's copy may land, or come so far, a little after the word
        internal const float SpareReach = 2f;    // units beyond the reach of the host's own: the ride makes 1 in 40 ms, and the enemy has walked on since the guest saw it there

        internal enum Answer { Wait, Take, No }

        /// <summary>Whose cast ends with a touch, long before it would end by itself. What becomes of all others: coverage/met-other.tsv.</summary>
        internal static bool Counts(Catcher by) => by == Catcher.FrostSurf;

        internal static byte[] Write(OwnTouch touch)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(touch.Slot);
                w.Write((byte)touch.By);
                w.Write(touch.Target);
                w.Write(touch.EnemyId);
                w.Write((byte)touch.Cast.Skill);
                w.Write(touch.Cast.Press);
                w.Write(touch.Cast.Number);
                return ms.ToArray();
            }
        }

        internal static OwnTouch Read(byte[] data)
        {
            if (data.Length != Length) throw new InvalidDataException($"own touch of {data.Length} bytes");
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var touch = new OwnTouch
                {
                    Slot = r.ReadByte(), By = (Catcher)r.ReadByte(), Target = r.ReadByte(), EnemyId = r.ReadUInt16(),
                    Cast = new CastId { Skill = r.ReadByte(), Press = r.ReadUInt16(), Number = r.ReadByte() }
                };
                if (touch.Slot > 3) throw new InvalidDataException($"own touch of slot {touch.Slot}");
                if (!Counts(touch.By)) throw new InvalidDataException($"own touch of a {touch.By}");
                if (touch.Target > 3 && touch.Target != TargetCaught.Enemy) throw new InvalidDataException($"own touch at slot {touch.Target}");
                if (touch.Cast.Skill >= InputState.Skills) throw new InvalidDataException($"own touch by skill {touch.Cast.Skill}");
                return touch;
            }
        }

        /// <summary>The host's answer in this frame, by what its own screen has.</summary>
        /// <param name="hasIt">the wizard carries that arcana on that button</param>
        /// <param name="began">its last cast there is the one that the word names</param>
        /// <param name="runs">the wizard is still in it</param>
        /// <param name="rides">it has landed: only now it can touch somebody</param>
        /// <param name="over">it has met somebody here already</param>
        /// <param name="canStop">such a one ends it, is alive and can be touched now</param>
        /// <param name="gap">units between that one and the farthest that the host's reaches</param>
        /// <param name="isLate">the time to wait is over</param>
        internal static Answer Judge(bool hasIt, bool began, bool runs, bool rides, bool over, bool canStop, float gap, bool isLate)
        {
            if (!hasIt) return Answer.No;
            if (began && !runs || runs && rides && over) return Answer.No;
            if (runs && rides && canStop && gap <= SpareReach) return Answer.Take;
            return isLate ? Answer.No : Answer.Wait;
        }
    }
}

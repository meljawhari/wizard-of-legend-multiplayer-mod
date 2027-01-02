using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // The small fire that a Fire Arc or a returning fire orb makes at each one that it strikes, told with the host's news of that blow. Uses no Unity type.
    internal struct BlowBurst
    {
        internal const byte None = 0, FireArc = 1, FireOrb = 2, Last = FireOrb;
        private const float PerUnit = 16f;

        public byte Kind;
        public sbyte X, Y; // from the body of the one that was struck, in 1/16 of a unit
        public int Shot;   // which orb or arc, the same number on every screen (AttackDice.SeedOf)
        public byte Nth;   // the how manieth time that it struck this one: an orb does so on its way out and back

        internal static BlowBurst Of(byte kind, float x, float y, int shot, int nth) => new BlowBurst
        {
            Kind = kind, X = Told(x), Y = Told(y), Shot = shot, Nth = WireFit.Byte("how manieth fire of a shot", nth)
        };

        // An attack that touches somebody is never 8 units off; one that is, bursts as far off as can be told.
        private static sbyte Told(float units) => (sbyte)Math.Round(WireFit.Within("place of the fire of a blow", units * PerUnit, sbyte.MinValue, sbyte.MaxValue));

        internal float OffX => X / PerUnit;
        internal float OffY => Y / PerUnit;

        /// <summary>All but its kind, which its message says elsewhere.</summary>
        internal void Write(BinaryWriter w)
        {
            w.Write(X);
            w.Write(Y);
            w.Write(Shot);
            w.Write(Nth);
        }

        internal static BlowBurst Read(BinaryReader r, int kind)
        {
            if (kind <= None || kind > Last) throw new InvalidDataException($"burst {kind} of a blow");
            var burst = new BlowBurst { Kind = (byte)kind, X = r.ReadSByte(), Y = r.ReadSByte(), Shot = r.ReadInt32(), Nth = r.ReadByte() };
            if (burst.Shot == 0 || burst.Nth == 0) throw new InvalidDataException($"burst {burst.Nth} of shot {burst.Shot}");
            return burst;
        }
    }
}

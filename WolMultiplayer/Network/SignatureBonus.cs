using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // SignatureBonus 0x50, host to guests, while a wizard carries a relic that counts its casts, every second and when it
    // changes: what the relic has collected there. [u8 slot][u8 relic][f32 bonus]. Uses no Unity type.
    internal sealed class SignatureBonus
    {
        internal const byte Signature = 0, Dashes = 1; // ODIncreaseOnUse, DamageUpWithDash
        internal const int Relics = 2;
        private static readonly float[] Most = { 0.5f, 0.15f }; // the game's own limits
        internal const float OnTheWaySec = 1f; // a use counts here before the host has it
        internal const float FreshSec = 2.5f;  // older news may be of another run
        private const float Same = 0.001f;  // one use is 0.01, one dash 0.05
        private const int MaxSlot = 3;

        public byte Slot, Relic;
        public float Bonus;

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write(Relic);
                w.Write(Bonus);
                return ms.ToArray();
            }
        }

        internal static SignatureBonus Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new SignatureBonus { Slot = r.ReadByte(), Relic = r.ReadByte(), Bonus = WireRead.Finite(r) };
                if (news.Slot > MaxSlot) throw new InvalidDataException($"slot {news.Slot}");
                if (news.Relic >= Relics) throw new InvalidDataException($"relic {news.Relic}");
                if (news.Bonus < 0f || news.Bonus > Most[news.Relic] + Same) throw new InvalidDataException($"a bonus of {news.Bonus}");
                if (ms.Position != ms.Length) throw new InvalidDataException("signature bonus: bytes left over");
                return news;
            }
        }

        internal static bool Differs(float a, float b) => Math.Abs(a - b) > Same;

        /// <summary>Guest: is the host's number to be taken over? sinceUse: seconds since a cast last counted here; sinceNews: since the host said so.</summary>
        internal static bool HostCounts(float here, float host, float sinceUse, float sinceNews) =>
            sinceUse > OnTheWaySec && sinceNews < FreshSec && Differs(here, host);
    }
}

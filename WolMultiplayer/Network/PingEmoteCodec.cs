using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // What travels in PingEmote (0x26): [u8 slot][u8 kind][f32 x][f32 y]. Kind 0 is a "look here"
    // mark at (x, y); kinds 1..4 are expressions shown above the sender's wizard, which ignore the
    // position. No game types here: the unit tests link this file.
    internal static class PingEmoteCodec
    {
        internal const byte Marker = 0;
        internal const int EmoteCount = 4; // kinds 1..EmoteCount
        internal const int Length = 10;
        private const float MaxCoordinate = 100000f;

        internal static byte[] Encode(byte slot, byte kind, float x, float y)
        {
            using (var ms = new MemoryStream(Length))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(slot);
                w.Write(kind);
                w.Write(x);
                w.Write(y);
                w.Flush();
                return ms.ToArray();
            }
        }

        internal static bool TryDecode(byte[] data, out byte slot, out byte kind, out float x, out float y)
        {
            slot = kind = 0;
            x = y = 0f;
            if (data.Length != Length || data[1] > EmoteCount) return false;
            slot = data[0];
            kind = data[1];
            x = BitConverter.ToSingle(data, 2);
            y = BitConverter.ToSingle(data, 6);
            // False for NaN too.
            return Math.Abs(x) <= MaxCoordinate && Math.Abs(y) <= MaxCoordinate;
        }
    }

    // A few at once, then one every RefillSeconds. Times are seconds from any steady clock.
    internal sealed class RateLimit
    {
        private readonly int _burst;
        private readonly float _refillSeconds;
        private float _tokens;
        private float _last;

        internal RateLimit(int burst, float refillSeconds)
        {
            _burst = burst;
            _refillSeconds = refillSeconds;
            _tokens = burst;
        }

        internal bool TryTake(float now)
        {
            if (now > _last) _tokens = Math.Min(_burst, _tokens + (now - _last) / _refillSeconds);
            _last = now;
            if (_tokens < 1f) return false;
            _tokens -= 1f;
            return true;
        }
    }
}

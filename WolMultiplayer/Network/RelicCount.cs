using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace WolMultiplayer.Network
{
    // RelicCount 0x66, host to guests: what a relic of a wizard has collected or remembers there (RelicMemory), or the level of its outfit.
    // [u8 slot][text relic][text memory]. Half a second after it has changed on the host, and every 10 s again. Uses no Unity type.
    internal sealed class RelicCount
    {
        internal const string Outfit = "";
        internal const int LongestName = 64, LongestMemory = 32;
        private const int MaxSlot = 3;
        private const float SameNumber = 0.0005f; // the smallest step of a relic is 0.0025; sums that were added in another order differ by less

        public byte Slot;
        public string Relic = "", Memory = "";

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write(Relic);
                w.Write(Memory);
                return ms.ToArray();
            }
        }

        internal static RelicCount Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new RelicCount { Slot = r.ReadByte(), Relic = WireRead.Name(r, LongestName), Memory = WireRead.Name(r, LongestMemory) };
                if (news.Slot > MaxSlot) throw new InvalidDataException($"slot {news.Slot}");
                if (ms.Position != ms.Length) throw new InvalidDataException("relic count: bytes left over");
                return news;
            }
        }

        /// <summary>Nothing remembered yet means 0, or for the crown that it is ready.</summary>
        internal static bool Same(string a, string b)
        {
            if (a == b) return true;
            if (a.Length == 0 || b.Length == 0)
            {
                string other = a + b;
                return other == bool.TrueString || Number(other, out float alone) && Math.Abs(alone) < SameNumber;
            }
            if (Number(a, out float one) && Number(b, out float two)) return Math.Abs(one - two) < SameNumber;
            return NumberPair.Read(a, out float a1, out float a2) && NumberPair.Read(b, out float b1, out float b2)
                && Math.Abs(a1 - b1) < SameNumber && Math.Abs(a2 - b2) < SameNumber;
        }

        private static bool Number(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>A PurseWord for each of many values: when the host says each, and whether a guest may take the host's for it. A value that is not looked at in a round is forgotten.</summary>
    internal sealed class ToldAgain
    {
        private sealed class Value
        {
            public readonly PurseWord Word = new PurseWord();
            public string Now = "";
            public int Changes, Round;
        }

        private readonly Dictionary<string, Value> _values = new Dictionary<string, Value>();
        private readonly List<string> _gone = new List<string>();
        private int _round;

        internal int Count => _values.Count;

        internal void Clear()
        {
            _values.Clear();
            _round = 0;
        }

        /// <summary>Both, before each look at all values.</summary>
        internal void BeginRound() => _round++;

        internal void See(string key, string value, bool loading, float now)
        {
            if (!_values.TryGetValue(key, out Value known)) _values[key] = known = new Value { Now = value };
            else if (known.Now != value)
            {
                known.Now = value;
                known.Changes++;
            }
            known.Round = _round;
            known.Word.See(known.Changes, 0, loading, now);
        }

        /// <summary>After each look: what was not there any more is new if it comes back.</summary>
        internal void EndRound()
        {
            foreach (var pair in _values) if (pair.Value.Round != _round) _gone.Add(pair.Key);
            foreach (string key in _gone) _values.Remove(key);
            _gone.Clear();
        }

        /// <summary>Host: whether to say this one now.</summary>
        internal bool Tells(string key, float now) => _values.TryGetValue(key, out Value known) && known.Word.Tells(now, out bool _);

        /// <summary>Guest: whether the host's word counts. value: what it is here at this moment.</summary>
        internal bool Takes(string key, string value, float now) =>
            _values.TryGetValue(key, out Value known) && known.Now == value && known.Word.Takes(true, now);
    }
}

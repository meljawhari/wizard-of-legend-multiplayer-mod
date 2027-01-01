using System.IO;

namespace WolMultiplayer.Network
{
    // HitCount 0x5C, host to guests, reliable: [u8 what][u16 blows], how many blows in a row have hit a stunned boss (HitCountSync.cs).
    // With AllYours, to one guest: so many of the row were its own wizard's, enough for the achievement.
    // With BrokeFree the number is that of the enemy: these blows took so much health that the boss breaks out of its stun, with a burst.
    // Uses no Unity type.
    internal struct HitCount
    {
        internal const byte GoesOn = 0, Over = 1, OverOnADummy = 2, BrokeFree = 3, AllYours = 4; // the line that counts along; the big text at the end
        internal const int Least = 5;         // the game speaks of fewer nowhere
        internal const int ForAchievement = 50;

        public byte What;
        public ushort Blows; // or the enemy

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(What);
                w.Write(Blows);
                return ms.ToArray();
            }
        }

        internal static HitCount Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new HitCount { What = r.ReadByte(), Blows = r.ReadUInt16() };
                if (news.What > AllYours) throw new InvalidDataException($"hit count of kind {news.What}");
                if (news.What != BrokeFree && news.Blows < (news.What == AllYours ? ForAchievement : Least)) throw new InvalidDataException($"a hit count of {news.Blows}");
                if (ms.Position != ms.Length) throw new InvalidDataException("hit count: bytes left over");
                return news;
            }
        }
    }

    // Guest: how often the copies of bosses flinched in a row on this screen. An achievement is for good, so the host's word alone is not
    // enough for one. The copy flinches less often than the host's boss (four times for six blows, once for two at the same moment), so a
    // quarter of the blows is enough.
    internal sealed class FlinchRow
    {
        internal const float BreakSec = 4f; // no stun lasts that long without a blow
        private const int BlowsPerFlinch = 4;

        private int _flinches;
        private float _last = -BreakSec;

        internal void Flinched(float now)
        {
            _flinches = now - _last < BreakSec ? _flinches + 1 : 1;
            _last = now;
        }

        /// <summary>Whether a row of so many blows can have ended just now.</summary>
        internal bool Bears(int blows, float now) => now - _last < BreakSec && _flinches * BlowsPerFlinch >= blows;
    }
}

using System.IO;

namespace WolMultiplayer.Network
{
    internal struct AimRead
    {
        public byte Slot, Kind, Nth; // Nth: which jump of the arcana, from 0
        public float X, Y, Reach;    // Reach: how far a jump goes
    }

    // AimRead 0x5F, host to guests: the way that an arcana took when it asked for the aim again in the middle of a cast, see AimReadSync.
    //   [u8 slot][u8 kind][u8 nth][f32 x][f32 y][f32 reach]
    // Uses no Unity type.
    internal static class AimReadWire
    {
        internal const byte Drill = 0, Jump = 1;
        private const int MaxSlot = 3;

        internal static byte[] Write(AimRead aim)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(aim.Slot);
                w.Write(aim.Kind);
                w.Write(aim.Nth);
                w.Write(aim.X);
                w.Write(aim.Y);
                w.Write(aim.Reach);
                return ms.ToArray();
            }
        }

        internal static AimRead Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var aim = new AimRead { Slot = r.ReadByte(), Kind = r.ReadByte(), Nth = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Reach = WireRead.Finite(r) };
                if (aim.Slot > MaxSlot || aim.Kind > Jump) throw new InvalidDataException($"aim of slot {aim.Slot}, kind {aim.Kind}");
                if (ms.Position != ms.Length) throw new InvalidDataException("aim: bytes left over");
                return aim;
            }
        }
    }

    /// <summary>
    /// Guest: the host's word and the own game's moment meet, whichever comes first. A word is for one moment only, and not for long.
    /// </summary>
    internal sealed class AimMeeting
    {
        private AimRead _word;
        private float _wordAt, _mineAt;
        private byte _mine;
        private bool _hasWord, _hasMine;

        /// <summary>The host's word has come. True: the moment here has passed, at most "late" ago, so it is to be put right now.</summary>
        internal bool Told(AimRead word, float now, float late)
        {
            if (_hasMine && _mine == word.Nth && now - _mineAt <= late)
            {
                _hasMine = false;
                return true;
            }
            _word = word;
            _wordAt = now;
            _hasWord = true;
            return false;
        }

        /// <summary>The moment has come here. True: the word was here first, at most "early" ago.</summary>
        internal bool Comes(byte nth, float now, float early, out AimRead word)
        {
            word = _word;
            if (_hasWord && _word.Nth == nth && now - _wordAt <= early)
            {
                _hasWord = _hasMine = false;
                return true;
            }
            _mine = nth;
            _mineAt = now;
            _hasMine = true;
            return false;
        }
    }
}

using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The casts of one arcana of one wizard on this screen with the last press of its button. Their number is a part of their name, by which the screens speak of a cast and roll its dice, and
    /// their count goes out with the release. A cast that the host's wizard never made counted for good. A held button strikes again after the stun, and that strike was the first on the
    /// host and the second here: other dice, and the release said one too many. The host made it alone, and the dash that its player pressed next came late or never
    /// (playthrough-earth 2026-12-30_17-08-13, 774.7 s). So the next cast gets the number of one that never was. That one keeps it until then: whoever takes it back still asks by it.
    /// No Unity types.
    /// </summary>
    internal sealed class PressCasts
    {
        private const int Furthest = 16; // back from the last: further than any word is late

        private readonly List<int> _never = new List<int>();
        private int _last, _most, _all;

        internal ushort Press { get; private set; }

        /// <summary>The number of the last cast, from 1. 0 = none yet.</summary>
        internal int Last => _last;

        /// <summary>How many of them the host's wizard began too, or may have: what the release says.</summary>
        internal int Real => _last - _never.Count;

        /// <summary>How many began here at all, also those that never were.</summary>
        internal int All => _all;

        /// <summary>The number of the next cast with this press.</summary>
        internal int Next(ushort press)
        {
            if (press != Press) return 1;
            int last = _last;
            while (_never.Contains(last)) last--;
            return last + 1;
        }

        /// <summary>A cast begins. again: one that never was had this number before. What is still noted under it is of that one.</summary>
        internal int Begins(ushort press, out bool again)
        {
            int number = Next(press);
            if (press != Press)
            {
                Clear();
                Press = press;
            }
            _never.RemoveAll(one => one >= number);
            again = number <= _most;
            _last = number;
            if (!again) _most = number;
            _all++;
            return number;
        }

        /// <summary>The host's wizard never began this one (it), nor any after it with this press (later). The same word can come several times.</summary>
        internal void NeverWas(ushort press, int number, bool it, bool later)
        {
            if (press == 0 || press != Press) return;
            int from = _last;
            while (from > 0 && from > _last - Furthest && Numbers.InAByte(from) != number) from--;
            if (from <= 0 || Numbers.InAByte(from) != number) return; // it never was here
            for (int one = it ? from : from + 1; one <= (later ? _last : from); one++)
                if (!_never.Contains(one)) _never.Add(one);
        }

        internal void Clear()
        {
            _never.Clear();
            Press = 0;
            _last = _most = _all = 0;
        }
    }
}

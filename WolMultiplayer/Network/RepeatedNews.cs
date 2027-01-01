using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // News that is worth showing only for a moment. Each message goes out unreliably, with a number, and a few times
    // more; a guest takes the first copy that arrives. A lost one never holds up the others. Uses no Unity type.
    internal class RepeatedNews
    {
        private struct Pending
        {
            public byte[] Message;
            public float At;
            public int Repeats;
        }
        private readonly float[] _repeatSec;                          // after the first time
        private readonly List<Pending> _pending = new List<Pending>(); // host
        private ushort _number;                                       // host

        private const int Known = 64; // guest: news before the newest that it can tell apart
        private bool _any;
        private ushort _newest;
        private ulong _had;           // bit n: the one n before the newest has arrived

        internal RepeatedNews(float[] repeatSec) => _repeatSec = repeatSec;

        /// <summary>Host: writes the message with the next number and returns it. It has to be sent at once.</summary>
        internal byte[] Add(Func<ushort, byte[]> write, float now)
        {
            byte[] message = write(_number = Numbers.After(_number));
            _pending.Add(new Pending { Message = message, At = now });
            return message;
        }

        /// <summary>Host: sends what is to be repeated now.</summary>
        internal void Repeat(float now, Action<byte[]> send)
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                var one = _pending[i];
                if (now - one.At < _repeatSec[one.Repeats]) continue;
                send(one.Message);
                if (++one.Repeats < _repeatSec.Length) _pending[i] = one;
                else _pending.RemoveAt(i--);
            }
        }

        /// <summary>Guest: true the first time this number arrives.</summary>
        internal bool IsNew(ushort number)
        {
            int ahead = _any ? (short)(number - _newest) : Known;
            if (ahead > 0)
            {
                _had = ahead < Known ? _had << ahead | 1 : 1;
                _newest = number;
                _any = true;
                return true;
            }
            if (-ahead >= Known || (_had & 1UL << -ahead) != 0) return false;
            _had |= 1UL << -ahead;
            return true;
        }

        private ushort _shown;
        private bool _anyShown;

        /// <summary>Guest: one is about to be shown. False if a later one was shown already.</summary>
        internal bool IsNewestShown(ushort number)
        {
            if (_anyShown && (short)(number - _shown) <= 0) return false;
            _shown = number;
            return _anyShown = true;
        }

        /// <summary>Host: another level. The numbers go on, because the guests' do.</summary>
        internal void StopRepeating() => _pending.Clear();

        internal virtual void Clear()
        {
            _pending.Clear();
            _any = false;
            _shown = 0;
            _anyShown = false;
            _had = 0;
        }
    }
}

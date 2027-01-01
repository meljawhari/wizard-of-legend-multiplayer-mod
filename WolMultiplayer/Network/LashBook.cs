using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // The lashes of one cast of the Shock Whip: whom each one was for, and from which one on the host's lashed each (WhipLashes). Uses no Unity type.
    internal sealed class LashBook<T> where T : class
    {
        private CastId _cast;
        private readonly List<KeyValuePair<T, int>> _told = new List<KeyValuePair<T, int>>();   // as the host's met them, and from which lash on
        private readonly List<KeyValuePair<T, int>> _lashed = new List<KeyValuePair<T, int>>(); // and by which lash

        internal int Made { get; private set; }

        internal void Clear()
        {
            _cast = default(CastId);
            _told.Clear();
            _lashed.Clear();
            Made = 0;
        }

        /// <summary>It is about this cast from now on.</summary>
        internal void Of(CastId cast)
        {
            if (_cast.Equals(cast)) return;
            Clear();
            _cast = cast;
        }

        /// <summary>A cast begins under this name, and the one that had it never was on the host. What was lashed here was that one's; what the host's word names is this one's.</summary>
        internal void NamedAgain(CastId cast)
        {
            if (!_cast.Equals(cast)) return;
            _lashed.Clear();
            Made = 0;
        }

        private int Told(T whom) => _told.FindIndex(one => ReferenceEquals(one.Key, whom));

        /// <summary>The host's had made so many lashes when it met him.</summary>
        internal void Hear(T whom, int lashes)
        {
            if (Told(whom) < 0) _told.Add(new KeyValuePair<T, int>(whom, lashes));
        }

        internal int First(T whom) => Told(whom) is int at && at >= 0 ? _told[at].Value : 0;

        /// <summary>The next lash. Of those that the whip has met here, whom it is for, in the order of the host. waits: whether one that no word has named has to wait for it.</summary>
        internal List<T> Lash(T[] met, Func<T, bool> waits)
        {
            int nth = Made++;
            var now = new List<T>();
            foreach (var one in _told)
                if (one.Value <= nth && Array.IndexOf(met, one.Key) >= 0) now.Add(one.Key);
            foreach (var one in met)
                if (Told(one) < 0 && !waits(one)) now.Add(one);
            foreach (var one in now) _lashed.Add(new KeyValuePair<T, int>(one, nth));
            return now;
        }

        /// <summary>The lashes that have been, that the host's made at him too, and that he did not get here. He has them from now on.</summary>
        internal List<int> Missing(T whom)
        {
            var missing = new List<int>();
            if (Told(whom) < 0) return missing;
            for (int nth = First(whom); nth < Made; nth++)
            {
                int which = nth;
                if (_lashed.Exists(one => one.Value == which && ReferenceEquals(one.Key, whom))) continue;
                missing.Add(nth);
                _lashed.Add(new KeyValuePair<T, int>(whom, nth));
            }
            return missing;
        }

        /// <summary>How many the host's lashed before him with that one.</summary>
        internal int Before(T whom, int nth)
        {
            int before = 0;
            foreach (var one in _told)
            {
                if (ReferenceEquals(one.Key, whom)) break;
                if (one.Value <= nth) before++;
            }
            return before;
        }
    }
}

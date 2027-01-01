using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Goes through all things of a kind, a few in each frame, and drops those destroyed. The things are noted as they are made, so nobody has to search the scene for them.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class FewAtATime<T>
    {
        private readonly List<T> _all = new List<T>();
        private int _left; // the first so many are still to be gone through, from their end

        internal int Count => _all.Count;

        internal void Made(T one) => _all.Add(one);

        /// <summary>From the beginning. One made after this need not be gone through.</summary>
        internal void Begin() => _left = _all.Count;

        internal void AreNow(IEnumerable<T> all)
        {
            _left = 0;
            _all.Clear();
            _all.AddRange(all);
        }

        internal void DropGone(Predicate<T> isGone)
        {
            _left = 0;
            _all.RemoveAll(isGone);
        }

        internal void GoOn(int most, Predicate<T> isGone, Action<T> look)
        {
            for (int i = 0; i < most && _left > 0; i++)
            {
                int at = --_left;
                if (!isGone(_all[at]))
                {
                    look(_all[at]);
                    continue;
                }
                _all[at] = _all[_all.Count - 1]; // that one was gone through already, or made since
                _all.RemoveAt(_all.Count - 1);
            }
        }
    }
}

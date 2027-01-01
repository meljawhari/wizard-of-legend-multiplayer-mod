using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What is to come later, each for somebody (LateMeets). If that one is cut short, what was to come does not, and what
    /// puts something out again comes at once. Uses no Unity type.
    /// </summary>
    internal sealed class LaterList<T>
    {
        private struct One
        {
            public float At;
            public T Of;
            public Action What;
            public bool Ends;
        }
        private readonly List<One> _all = new List<One>();

        internal int Count => _all.Count;

        /// <param name="ends">It puts something out that is there already.</param>
        internal void Add(float at, T of, Action what, bool ends = false) => _all.Add(new One { At = at, Of = of, What = what, Ends = ends });

        /// <summary>Does what is due, oldest entry first. One that throws is not tried again.</summary>
        internal void Tick(float now, Predicate<T> isCut)
        {
            for (int i = 0; i < _all.Count;)
            {
                var next = _all[i];
                bool cut = isCut(next.Of);
                if (!cut && now < next.At) { i++; continue; }
                _all.RemoveAt(i);
                if (!cut || next.Ends) next.What();
            }
        }

        internal void Clear() => _all.Clear();

        internal void Forget(Predicate<T> isGone) => _all.RemoveAll(one => isGone(one.Of));
    }
}

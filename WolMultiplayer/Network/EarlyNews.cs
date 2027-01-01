using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    internal enum Arrival { ToCome, Here, Gone }

    /// <summary>
    /// Guest: news about something that is not there yet, and waits a while for it.
    /// An enemy that a card brings lies there inactive for a second, on each screen from when it heard of it, so the host can
    /// hit it a moment before it stands here. A shot of the host's can touch somebody before the guest's exists or has come so
    /// far. Uses no Unity type.
    /// </summary>
    internal sealed class EarlyNews<T>
    {
        internal const float WaitSec = 1f; // a card takes about a second. A late one opens when its enemy is hit (CardOpening)
        internal const int Most = 32;

        private struct One
        {
            public T Item;
            public float Until;
        }
        private readonly List<One> _waiting = new List<One>();
        private static readonly List<T> None = new List<T>(0);
        private readonly float _wait;
        private readonly int _most;

        internal EarlyNews(float wait = WaitSec, int most = Most)
        {
            _wait = wait;
            _most = most;
        }

        internal int Count => _waiting.Count;

        internal void Add(T item, float now) => Add(item, now, _wait);

        internal void Add(T item, float now, float wait)
        {
            if (_waiting.Count < _most) _waiting.Add(new One { Item = item, Until = now + wait });
        }

        /// <summary>As Add, but a full list drops its oldest and takes the new one.</summary>
        internal void AddForgettingOldest(T item, float now)
        {
            if (_waiting.Count >= _most) _waiting.RemoveAt(0);
            Add(item, now);
        }

        /// <summary>The oldest that fits, and it is no longer kept. What waited longer than its time is dropped first.</summary>
        internal bool TryTake(float now, Predicate<T> which, out T item)
        {
            _waiting.RemoveAll(one => now > one.Until);
            int found = _waiting.FindIndex(one => which(one.Item));
            item = found < 0 ? default! : _waiting[found].Item;
            if (found >= 0) _waiting.RemoveAt(found);
            return found >= 0;
        }

        internal bool Has(Predicate<T> which) => _waiting.Exists(one => which(one.Item));

        internal void Drop(Predicate<T> which) => _waiting.RemoveAll(one => which(one.Item));

        /// <summary>Tries each, oldest first. One that cannot be shown yet is tried again until its time is over; then it is lost.</summary>
        /// <param name="show">False: not yet. One that throws is not tried again.</param>
        /// <param name="enough">Asked after each one that is gone from here: the others wait for the next time.</param>
        internal void Show(float now, Func<T, bool> show, Action<T>? lost = null, Func<bool>? enough = null)
        {
            for (int i = 0; i < _waiting.Count;)
            {
                var one = _waiting[i];
                _waiting.RemoveAt(i);
                if (!show(one.Item))
                {
                    if (now < one.Until)
                    {
                        // Showing it can have dropped others.
                        _waiting.Insert(Math.Min(i, _waiting.Count), one);
                        i++;
                        continue;
                    }
                    lost?.Invoke(one.Item);
                }
                if (enough != null && enough()) return;
            }
        }

        /// <summary>Those whose enemy stands there now, oldest first. They and those that waited too long are no longer kept.</summary>
        /// <returns>To be read only.</returns>
        internal List<T> Take(float now, Func<T, Arrival> arrival)
        {
            List<T>? here = null; // asked in every frame while something waits, and mostly nothing has come
            for (int i = 0; i < _waiting.Count;)
            {
                var one = _waiting[i];
                var state = arrival(one.Item);
                if (state == Arrival.Here) (here ??= new List<T>()).Add(one.Item);
                if (state != Arrival.ToCome || now > one.Until) _waiting.RemoveAt(i);
                else i++;
            }
            return here ?? None;
        }

        internal void Clear() => _waiting.Clear();
    }
}

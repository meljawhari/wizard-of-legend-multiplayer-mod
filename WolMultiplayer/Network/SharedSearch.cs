using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>All of them, whatever they look for.</summary>
    internal abstract class SharedSearch
    {
        private static readonly List<SharedSearch> _all = new List<SharedSearch>(); // each is made once and stays

        protected SharedSearch() => _all.Add(this);

        /// <summary>One of them has just made another: the next look in this frame must see it.</summary>
        internal abstract void Changed();

        /// <summary>A new scene. What was found went with the old one, and as nobody may look for a long time, it would stay in memory until then, with
        /// the room that it is in and the wizards that the room names.</summary>
        internal static void ForgetAll()
        {
            foreach (var one in _all) one.Changed();
        }
    }

    /// <summary>
    /// Looks for all things of a kind in the scene, which is slow, for everything that waits for one of them: at once when
    /// there is something new, else at most every 0.1 s, and only once a frame. Uses no Unity type.
    /// </summary>
    internal sealed class SharedSearch<T> : SharedSearch
    {
        internal const float EverySec = 0.1f;
        private static readonly T[] None = new T[0];

        private readonly Func<T[]> _search;
        private T[]? _found; // in this frame
        private bool _due, _soon;
        private float _next;

        internal SharedSearch(Func<T[]> search) => _search = search;

        /// <summary>Something new waits, or can be found now: the next look does not wait for its turn.</summary>
        internal void Soon() => _soon = true;

#if DEBUG
        /// <summary>For the test: as if it had just looked, so its next turn is as far away as it can be.</summary>
        internal void HasLooked(float now)
        {
            _found = null;
            _due = _soon = false;
            _next = now + EverySec;
        }
#endif

        /// <summary>Before the first look of a frame.</summary>
        internal void Frame(float now)
        {
            _found = null;
            _due = _soon || now >= _next;
        }

        /// <summary>False: Look finds none in this frame, whatever is there.</summary>
        internal bool Looks => _found != null || _due;

        /// <summary>None when it is not time yet.</summary>
        internal T[] Look(float now)
        {
            if (_found != null) return _found;
            if (!_due) return None;
            _soon = false;
            _next = now + EverySec;
            return _found = _search();
        }

        internal override void Changed()
        {
            _found = null;
            _due = true;
        }

        /// <summary>Whatever the time is.</summary>
        internal T[] LookNow() => _found ??= _search();
    }
}

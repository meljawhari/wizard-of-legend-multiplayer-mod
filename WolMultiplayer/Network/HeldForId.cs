using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // News about something that a guest has not got under its id yet. It waits a moment for it.
    internal sealed class HeldForId<T>
    {
        private const float WaitSec = 0.5f;
        private const int Most = 32;
        private readonly List<Held> _held = new List<Held>();

        private struct Held
        {
            public int Id;
            public T News;
            public float Until;
        }

        public void Add(int id, T news, float now)
        {
            if (_held.Count >= Most) _held.RemoveAt(0);
            _held.Add(new Held { Id = id, News = news, Until = now + WaitSec });
        }

        /// <summary>Is there one that waits for this id? Then later news of it waits too, to keep the order.</summary>
        public bool Waits(int id) => _held.Exists(h => h.Id == id);

        /// <summary>Gives each that can be taken now, oldest first, and lets go of those that waited too long. One whose taker throws is gone: it would
        /// throw again every frame.</summary>
        public void Deliver(float now, Func<int, T, bool> take)
        {
            for (int i = 0; i < _held.Count;)
            {
                var one = _held[i];
                _held.RemoveAt(i);
                if (!take(one.Id, one.News) && now < one.Until) _held.Insert(i++, one);
            }
        }

        public void Clear() => _held.Clear();
    }
}

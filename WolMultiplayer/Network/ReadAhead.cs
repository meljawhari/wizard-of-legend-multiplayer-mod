using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Things that take long to read the first time: they are read one after another while nobody plays, and kept. One that has been begun is finished in any case. Uses no Unity type.
    /// </summary>
    internal sealed class ReadAhead<TJob, TThing> where TJob : class where TThing : class
    {
        private readonly Func<string, TJob?> _begin;
        private readonly Func<TJob, bool> _isDone;
        private readonly Func<TJob, TThing?> _read;
        private readonly Queue<string> _names = new Queue<string>();
        private readonly List<TThing> _kept = new List<TThing>(); // or the game would throw them out with a floor
        private TJob? _job;

        internal ReadAhead(Func<string, TJob?> begin, Func<TJob, bool> isDone, Func<TJob, TThing?> read)
        {
            _begin = begin;
            _isDone = isDone;
            _read = read;
        }

        internal int Asked { get; private set; }
        internal int Kept => _kept.Count;
        internal bool IsThrough => Asked > 0 && _job == null && _names.Count == 0;

        internal void Ask(IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                _names.Enqueue(name);
                Asked++;
            }
        }

        /// <summary>Once in each frame. True in the frame in which the last one is there.</summary>
        internal bool Tick(bool nobodyPlays)
        {
            if (_job != null)
            {
                if (!_isDone(_job)) return false;
                if (_read(_job) is TThing thing) _kept.Add(thing);
                _job = null;
                if (_names.Count == 0) return true;
            }
            if (nobodyPlays && _names.Count > 0) _job = _begin(_names.Dequeue());
            return false;
        }
    }
}

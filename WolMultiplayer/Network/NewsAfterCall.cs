using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// News that waits until a call of the game is over. One call may run inside another: the news goes out as the outermost ends. The last guest can drop out in the middle of a call
    /// (the transport has its own thread), so whoever was counted is counted down again, whoever is there by then. Uses no Unity type.
    /// </summary>
    internal sealed class NewsAfterCall<T>
    {
        private readonly List<T> _news = new List<T>();
        private int _calls;

        internal bool Runs => _calls > 0;

        /// <summary>Returns what <see cref="IsDone"/> has to be given: whether this call was counted.</summary>
        internal bool Begins(bool counts)
        {
            if (counts) _calls++;
            return counts;
        }

        internal void Waits(T news) => _news.Add(news);

        /// <summary>Also after an error in the call. With nobody there the news is dropped: who joins is told of everything that is there.</summary>
        internal void IsDone(bool counted, bool someoneThere, Action<T> tell)
        {
            if (!counted || _calls == 0) return; // 0: the session ended in between
            if (--_calls > 0 || _news.Count == 0) return;
            var news = _news.ToArray();
            _news.Clear();
            if (!someoneThere) return;
            foreach (var one in news) tell(one);
        }

        internal void Clear()
        {
            _calls = 0;
            _news.Clear();
        }
    }
}

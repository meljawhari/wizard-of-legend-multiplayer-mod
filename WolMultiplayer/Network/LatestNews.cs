using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The newest news of a stream until the next picture shows it. The ones that a newer one took the place of are kept beside it: they came, and were only never shown. At 15 pictures a second
    /// that is three of four, and a guest took them for lost (package SLOWNEWS3). No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class LatestNews
    {
        internal const int Most = 32; // half a second of them. After longer nobody asks whether one was lost

        private readonly List<byte[]> _passed = new List<byte[]>();
        private byte[]? _newest;

        internal byte[]? Waiting => _newest;

        internal void Came(byte[] news)
        {
            lock (_passed)
            {
                if (_newest != null) _passed.Add(_newest);
                if (_passed.Count > Most) _passed.RemoveAt(0);
                _newest = news;
            }
        }

        /// <param name="passed">Filled anew with those that came before it and were not shown, the oldest first.</param>
        internal byte[]? Take(List<byte[]>? passed = null)
        {
            lock (_passed)
            {
                passed?.Clear();
                passed?.AddRange(_passed);
                var news = _newest;
                _newest = null;
                _passed.Clear();
                return news;
            }
        }

        internal void Clear() => Take();
    }
}

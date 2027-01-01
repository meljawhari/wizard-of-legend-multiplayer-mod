using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What a ball of the basic chaos arcana does once it has shrunk: it goes off again, or ends at a wall. The host says which as soon as his has stopped, 0.35 s before that.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class BallAtWall
    {
        internal const float KeepSec = 5f;

        internal enum Doing { GoesOff, Ends, Waits }

        internal struct Word
        {
            public bool IsFree;
            public float X, Y, At;
        }

        private readonly Dictionary<int, Word> _told = new Dictionary<int, Word>();
        private readonly Dictionary<int, float> _until = new Dictionary<int, float>(); // those that wait

        internal void Clear()
        {
            _told.Clear();
            _until.Clear();
        }

        internal void Hear(int ball, bool isFree, float x, float y, float now)
        {
            List<int>? old = null;
            foreach (var one in _told)
                if (now - one.Value.At > KeepSec) (old ??= new List<int>()).Add(one.Key);
            if (old != null)
                foreach (int one in old)
                {
                    _told.Remove(one);
                    _until.Remove(one);
                }
            _told[ball] = new Word { IsFree = isFree, X = x, Y = y, At = now };
        }

        internal bool TryTold(int ball, out Word word) => _told.TryGetValue(ball, out word);

        /// <summary>
        /// A guest's ball has shrunk. One that has room here goes off at once, and is ended if the host then says otherwise. One that would end here waits for the word:
        /// what has ended cannot go off any more, and the host's could hurt somebody who sees none.
        /// </summary>
        internal Doing Asks(int ball, bool isFreeHere, float now, float patience, float readAt = float.MaxValue, System.Func<float, float>? longer = null)
        {
            if (_told.TryGetValue(ball, out var word)) return word.IsFree ? Doing.GoesOff : Doing.Ends;
            if (isFreeHere) return Doing.GoesOff;
            _until.TryGetValue(ball, out float until);
            bool waits = AwaitWord.IsAwaited(ref until, now, patience, readAt, longer);
            _until[ball] = until;
            return waits ? Doing.Waits : Doing.Ends;
        }
    }
}

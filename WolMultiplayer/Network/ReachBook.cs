using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The questions to the walls that one cast or one thing asks, counted, and the host's answers to them. The host's answer can
    /// be here before this screen asks or after it. Uses no Unity type.
    /// </summary>
    internal sealed class ReachBook<T> where T : class
    {
        /// <summary>After this a count begins anew and what was heard or kept is over.</summary>
        internal const float RemembersSec = 3f;

        private struct Asked { public int Count; public float At; }
        private struct Told { public float Length; public float At; }
        private struct Kept { public T Question; public float At; }

        private readonly Dictionary<int, Asked> _asked = new Dictionary<int, Asked>();
        private readonly Dictionary<long, Told> _told = new Dictionary<long, Told>();
        private readonly Dictionary<long, Kept> _kept = new Dictionary<long, Kept>();

        private static long Key(int seed, byte nth) => (long)(uint)seed << 8 | nth;

        /// <summary>The number of the next question of this cast or thing, from 0 on.</summary>
        internal byte Next(int seed, float now)
        {
            if (!_asked.TryGetValue(seed, out var asked) || now - asked.At > RemembersSec) asked = new Asked();
            byte nth = (byte)asked.Count;
            _asked[seed] = new Asked { Count = asked.Count + 1, At = now };
            return nth;
        }

        /// <summary>What the host has said of this question already.</summary>
        internal bool TryTold(int seed, byte nth, float now, out float length)
        {
            length = 0f;
            long key = Key(seed, nth);
            if (!_told.TryGetValue(key, out var told)) return false;
            _told.Remove(key);
            if (now - told.At > RemembersSec) return false;
            length = told.Length;
            return true;
        }

        /// <summary>This screen has answered by itself: for when the host's answer comes.</summary>
        internal void Keep(int seed, byte nth, T question, float now) => _kept[Key(seed, nth)] = new Kept { Question = question, At = now };

        /// <summary>The host's answer. Returns the question that this screen has answered already, or keeps the answer.</summary>
        internal T? Hear(int seed, byte nth, float length, float now)
        {
            long key = Key(seed, nth);
            if (_kept.TryGetValue(key, out var kept))
            {
                _kept.Remove(key);
                if (now - kept.At <= RemembersSec) return kept.Question;
            }
            _told[key] = new Told { Length = length, At = now };
            return null;
        }

        /// <summary>Drops what is over, so that nothing piles up.</summary>
        internal void Prune(float now)
        {
            Forgetting.Old(_asked, one => one.At, now - RemembersSec);
            Forgetting.Old(_told, one => one.At, now - RemembersSec);
            Forgetting.Old(_kept, one => one.At, now - RemembersSec);
        }

        internal int Count => _asked.Count + _told.Count + _kept.Count;

        internal void Clear()
        {
            _asked.Clear();
            _told.Clear();
            _kept.Clear();
        }
    }
}

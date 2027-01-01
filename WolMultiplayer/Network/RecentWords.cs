using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What was said of a thing by its number, for as long as that thing can still be on its way. The numbers of what enemies make (AttackDice.SeedOf) come from the enemy and one byte that
    /// counts its states: after 256 states they are the same again. An air boss that three wizards struck without a pause went through 97 in 17 s, and the word about a ball of his that had
    /// burst would have made one burst 45 s later. Uses no Unity type.
    /// </summary>
    internal sealed class RecentWords<T>
    {
        /// <summary>In the game's time, which stands still in a pause and is slow in slow motion, as those things do. The longest of them lived for 1.5 s in play, 5.1 s where a test
        /// holds it, and no enemy came round in less than 14.8 s (900 recordings, 2026-12-31).</summary>
        internal const float KeepSec = 6f;

        private struct Word
        {
            public T What;
            public float At;
        }

        private readonly Dictionary<int, Word> _words = new Dictionary<int, Word>();
        private readonly List<int> _old = new List<int>();

        internal int Count => _words.Count;

        internal void Say(int number, T what, float now)
        {
            foreach (var word in _words)
                if (!IsFresh(word.Value, now)) _old.Add(word.Key);
            foreach (int gone in _old) _words.Remove(gone);
            _old.Clear();
            _words[number] = new Word { What = what, At = now };
        }

        internal void Forget(int number) => _words.Remove(number);

        internal bool Has(int number, float now) => TryGet(number, now, out _);

        internal bool TryGet(int number, float now, out T what)
        {
            bool has = _words.TryGetValue(number, out var word) && IsFresh(word, now);
            what = has ? word.What : default!;
            return has;
        }

        internal void Clear()
        {
            _words.Clear();
            _old.Clear();
        }

        private static bool IsFresh(Word word, float now) => now - word.At < KeepSec;
    }
}

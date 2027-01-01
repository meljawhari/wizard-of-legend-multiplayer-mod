using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: what the host said of an arcana that is not on this screen yet: its wizard is still to come, or has not begun (the game gives it its arcana in Player.Start, a frame
    /// after it is made), or wears another loadout. The word is kept until the arcana is there or would be ready, whichever is first. Uses no Unity type.
    /// </summary>
    internal sealed class EarlyRests
    {
        internal struct Word
        {
            public int Wizard;
            public string Arcana;
            public ushort Cast;
            public bool Works;   // a buff that works for so long; else it rests
            public float EndsAt; // in this game's time
        }

        private readonly List<Word> _words = new List<Word>();

        /// <summary>The newest word of an arcana counts.</summary>
        internal void Hold(Word word)
        {
            _words.RemoveAll(one => one.Wizard == word.Wizard && one.Works == word.Works && one.Arcana == word.Arcana);
            _words.Add(word);
        }

        /// <summary>The next one whose arcana is there by now; ask again until false. What is over goes.</summary>
        internal bool Take(Func<Word, bool> isThere, float now, out Word word)
        {
            for (int i = 0; i < _words.Count; i++)
            {
                word = _words[i];
                bool over = word.EndsAt <= now;
                if (!over && !isThere(word)) continue;
                _words.RemoveAt(i--);
                if (!over) return true;
            }
            word = default(Word);
            return false;
        }

        internal void Clear() => _words.Clear();
    }
}

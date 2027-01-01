using System.Collections.Generic;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: which big text stands, by the one mark that the game has for all of them. Uses no game type.
    /// The game takes the mark back for three pictures when a text comes while another one stands. If the other one ended in that very picture there is no such gap: "Round 1" was asked
    /// for as "Ready" ended, its own end was written as that of "Ready", and it got the end of the next round's: 25 to 76 s (soak-versus-4p 2026-12-29_22-02-09, 527.9 s).
    /// And a third one can come within the three pictures: "Round 1" 35 ms after "Ready", which had just ended "You win". The mark is there at once for the third, and nothing shows when the
    /// second takes its turn. It stayed in the queue, and each later one got the end of the one before: "Ready" stood for 74 to 144 s (soak-versus-4p 2026-12-30_15-26-47, 749.4 s).
    /// </summary>
    internal sealed class TitleTurns
    {
        private const int Gap = 3; // pictures

        private struct Waiting
        {
            public string Number;
            public int Looks; // until its turn, the one in the picture in which it was asked for among them; -1: it comes only after a delay
        }

        private readonly List<Waiting> _asked = new List<Waiting>();
        private string _now = "";
        private bool _stood;

        internal void Clear()
        {
            _asked.Clear();
            _now = "";
            _stood = false;
        }

        /// <summary>The game was asked for this one. Gives the one that ended by it, "" = none.</summary>
        /// <param name="stands">The mark, just after that.</param>
        /// <param name="waits">It is to come later: the mark says nothing about it yet.</param>
        internal string Asked(string number, bool stands, bool waits)
        {
            if (!stands || waits)
            {
                _asked.Add(new Waiting { Number = number, Looks = waits ? -1 : Gap + 1 });
                return "";
            }
            string over = _stood ? _now : "";
            _now = number;
            _stood = true;
            return over;
        }

        /// <summary>Once per picture. Gives the one that has ended, "" = none.</summary>
        internal string Look(bool stands)
        {
            string over = _stood && !stands ? _now : "";
            for (int i = 0; i < _asked.Count; i++)
                if (_asked[i].Looks > 0) _asked[i] = new Waiting { Number = _asked[i].Number, Looks = _asked[i].Looks - 1 };
            if (stands && !_stood) _now = Next(_asked.FindIndex(one => one.Looks >= 0));
            else if (stands && _asked.FindIndex(one => one.Looks == 0) is int due && due >= 0)
            {
                over = _now;
                _now = Next(due);
            }
            _stood = stands;
            return over;
        }

        private string Next(int which)
        {
            if (_asked.Count == 0) return "";
            string number = _asked[which < 0 ? 0 : which].Number;
            _asked.RemoveAt(which < 0 ? 0 : which);
            return number;
        }
    }
}

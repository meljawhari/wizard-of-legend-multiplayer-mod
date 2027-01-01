using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: which way the host's phantom rogues struck (RogueTurns). Each strikes twice, 0.1 s apart, and says the way of each strike as it turns.
    /// The rogue of the guest's own wizard is ahead of the host's by the way there, and the word comes the way back: 0.06 to 0.07 s after its own turn even without a delay of the line, and the
    /// slash is to be seen after 0.05 s. So both words were too late for their strikes (arcana-meets-versus-1 2026-12-30_13-14-19). But the rogue stands still between the two and hardly
    /// ever turns, so the way of the first strike does for the second until the second's own word is here.
    /// No Unity types.
    /// </summary>
    internal sealed class RogueWays
    {
        internal const float KeptSec = 1f; // the word can be here before the guest's own is so far
        private const int Most = 32;

        private sealed class Way
        {
            public int Caster, Thing;
            public bool Again, IsTaken, IsLent; // lent: it stood in for the second strike's
            public float X, Y, Until;
        }

        private readonly List<Way> _ways = new List<Way>();

        /// <summary>
        /// Whether that is the record of this strike. The game gives the slash its data for the second strike as the first one is over, a frame BEFORE it turns, and the recording has the strike from
        /// then on. The data that it got as it was made is no strike's, so the first one has no record.
        /// </summary>
        /// <param name="made">When the record was made.</param>
        /// <param name="firstTurn">When the rogue turned for its first strike.</param>
        /// <param name="again">The second strike.</param>
        internal static bool IsItsRecord(float made, float firstTurn, bool again) => again && made > firstTurn;

        internal bool IsEmpty => _ways.Count == 0;

        internal void Clear() => _ways.Clear();

        /// <param name="again">The second strike.</param>
        internal void Hear(int caster, int thing, bool again, float x, float y, float now)
        {
            for (int i = _ways.Count - 1; i >= 0; i--)
                if (now > _ways[i].Until) _ways.RemoveAt(i);
            if (_ways.Count >= Most || x == 0f && y == 0f) return;
            _ways.Add(new Way { Caster = caster, Thing = thing, Again = again, X = x, Y = y, Until = now + KeptSec });
        }

        /// <summary>The way that this strike has to go, said once for each word. False: nothing new is known of it.</summary>
        internal bool TryTake(int caster, int thing, bool again, float now, out float x, out float y)
        {
            Way? own = null, first = null;
            foreach (var way in _ways)
            {
                if (way.Caster != caster || way.Thing != thing || now > way.Until) continue;
                if (way.Again == again) own = way;
                else if (again) first = way;
            }
            x = y = 0f;
            if (own != null)
            {
                if (own.IsTaken) return false;
                own.IsTaken = true;
            }
            else if (first == null || first.IsLent) return false;
            else first.IsLent = true;
            var said = own ?? first!;
            x = said.X;
            y = said.Y;
            return true;
        }
    }
}

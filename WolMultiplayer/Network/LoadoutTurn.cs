using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The loadouts of another player that have arrived, and when the wizard here may put them on: not before it has seen every press that was made without them. A player cast a tornado and swapped it for a
    /// Fireball in the same frame, as a menu that closes with the swap can do. Its loadout is told reliably and its presses are not, and both can come in one frame: whoever put the new one on
    /// at once cast the Fireball with the press of the tornado (moments-1 2026-12-31_01-05-26, 190.8 s).
    /// </summary>
    internal sealed class LoadoutTurn<T>
    {
        private struct One
        {
            public T It;
            public ushort After;
            public int Since;
        }

        private const int Most = 8; // a player cannot swap that often in this time; whoever sends more does not fill the memory

        private readonly List<One> _coming = new List<One>();
        private ushort _seen; // the wizard here has seen all presses up to this input, 0 = none yet

        internal bool Waits => _coming.Count > 0;

        /// <summary>The newest that waits.</summary>
        internal T Newest => _coming[_coming.Count - 1].It;

        /// <summary>One has arrived. after: the last input that its player sent before it, 0 = not said. True: it may be put on now. False: it waits, see Next.</summary>
        internal bool Comes(T it, ushort after, int nowMs)
        {
            if (_coming.Count == 0 && IsSeen(after)) return true;
            _coming.Add(new One { It = it, After = after, Since = nowMs });
            return false;
        }

        /// <summary>Each frame, after the wizard's own update and before it is given its next press.</summary>
        internal void Sees(ushort upTo) => _seen = upTo;

        /// <summary>The next one that may be put on. An input that is lost for good holds it up no longer than a press waits for a loadout.</summary>
        internal bool Next(int nowMs, out T it)
        {
            it = default!;
            if (_coming.Count == 0) return false;
            var one = _coming[0];
            if (!IsSeen(one.After) && _coming.Count <= Most && unchecked(nowMs - one.Since) < PressQueue.LoadoutMs) return false;
            _coming.RemoveAt(0);
            it = one.It;
            return true;
        }

        private bool IsSeen(ushort after) => after == 0 || _seen != 0 && unchecked((short)(_seen - after)) >= 0;
    }
}

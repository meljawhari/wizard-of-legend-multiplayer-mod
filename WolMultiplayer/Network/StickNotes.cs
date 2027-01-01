using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // For the sync recorder of a test build: what each screen knows of every wizard's stick, at each change of direction. The own
    // one when it is sent, the others when their input arrives (on the network's thread, hence the lock).
    internal static class StickNotes
    {
        internal struct Note
        {
            public int Slot;
            public Vector2 Stick;
            public ushort Seq;
        }

        private const int Most = 256; // nobody may be taking them
        private static readonly List<Note> _new = new List<Note>();
        private static readonly Vector2[] _last = new Vector2[4];

        internal static void Heard(int slot, Vector2 stick, ushort seq)
        {
            lock (_new)
            {
                if (slot < 0 || slot >= _last.Length || stick.x == _last[slot].x && stick.y == _last[slot].y) return;
                _last[slot] = stick;
                if (_new.Count < Most) _new.Add(new Note { Slot = slot, Stick = stick, Seq = seq });
            }
        }

        internal static void Clear()
        {
            lock (_new)
            {
                _new.Clear();
                System.Array.Clear(_last, 0, _last.Length);
            }
        }

        internal static void TakeInto(List<Note> notes)
        {
            lock (_new)
            {
                notes.AddRange(_new);
                _new.Clear();
            }
        }
    }
}

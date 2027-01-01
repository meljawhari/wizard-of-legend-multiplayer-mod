using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: walls that ended the host's shots just before their flight would have been over, and which of these shots struck a wall here too. One that was over a moment
    /// before its wall showed neither spark nor sound, so it has to show them now. Uses no Unity type.
    /// </summary>
    internal sealed class WallsAtTheEnd
    {
        internal const float NearTheEndSec = 0.15f; // two long frames, and the few hundredths by which a copy begins elsewhere. With more time left it comes to the wall on every screen
        internal const float WaitSec = 0.5f;        // the copy began up to a tenth of a second after the host's, and a frame can be long
        internal const float RememberSec = 2f;      // the host's word is on its way that long at most
        private const int Most = 64;

        internal struct Wall
        {
            public int Shot;
            public float X, Y, Until;
        }

        private readonly List<KeyValuePair<int, float>> _struck = new List<KeyValuePair<int, float>>(); // shot, until when it is remembered
        private readonly List<Wall> _told = new List<Wall>();

        /// <summary>Whether the host tells of this wall.</summary>
        internal static bool IsTold(float leftSec) => leftSec <= NearTheEndSec;

        internal int Waiting => _told.Count;

        /// <summary>The copy here has come to a wall itself.</summary>
        internal void Struck(int shot, float now)
        {
            _struck.RemoveAll(one => now > one.Value);
            if (_struck.Count == Most) _struck.RemoveAt(0);
            _struck.Add(new KeyValuePair<int, float>(shot, now + RememberSec));
            _told.RemoveAll(wall => wall.Shot == shot);
        }

        internal void Told(int shot, float x, float y, float now)
        {
            if (_struck.Exists(one => one.Key == shot) || _told.Count == Most) return;
            _told.Add(new Wall { Shot = shot, X = x, Y = y, Until = now + WaitSec });
        }

        /// <summary>The next one to show. isOver: the copy here is gone. One that still flies comes to its wall by itself, or is over before it.</summary>
        internal bool TryTake(float now, Func<int, bool> isOver, out Wall wall)
        {
            for (int i = 0; i < _told.Count; i++)
            {
                wall = _told[i];
                bool over = isOver(wall.Shot);
                if (!over && now <= wall.Until) continue;
                _told.RemoveAt(i--);
                if (over) return true;
            }
            wall = default(Wall);
            return false;
        }

        internal void Clear()
        {
            _struck.Clear();
            _told.Clear();
        }
    }
}

using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: shots that burst as they end, whose copy here has met somebody whom the host's flew past. It burst there and was over. The host's burst where its time was up, and that has
    /// to be seen too. The host's word can come before or after the end of the copy. Uses no Unity type.
    /// </summary>
    internal sealed class FarEnds
    {
        internal const float RememberSec = 2f; // the longest of these flights, an upgraded Flak Field's or a hammer's, and the way of the word
        private const int Most = 64;

        private struct Place
        {
            public int Shot;
            public float X, Y, Until;
        }

        private readonly List<Place> _met = new List<Place>(), _told = new List<Place>();

        /// <summary>The copy here is over. True: the host's has ended far from there, at x and y, and bursts there too.</summary>
        /// <param name="metSomebody">Else its time was up as the host's was, a frame of flight away: the same burst.</param>
        internal bool Over(int shot, bool metSomebody, ref float x, ref float y, float now)
        {
            Forget(now);
            int told = _told.FindIndex(one => one.Shot == shot);
            if (told < 0)
            {
                if (metSomebody) Add(_met, shot, x, y, now);
                return false;
            }
            var place = _told[told];
            _told.RemoveAt(told);
            if (!metSomebody || !IsFar(place, x, y)) return false;
            x = place.X;
            y = place.Y;
            return true;
        }

        /// <summary>The host's has ended there, and nobody stopped it. True: it bursts there too, for the copy is over and has burst elsewhere.</summary>
        internal bool Told(int shot, float x, float y, float now)
        {
            Forget(now);
            int met = _met.FindIndex(one => one.Shot == shot);
            if (met < 0)
            {
                Add(_told, shot, x, y, now);
                return false;
            }
            var place = _met[met];
            _met.RemoveAt(met); // once
            return IsFar(place, x, y);
        }

        internal bool Remembers(int shot) => _met.Exists(one => one.Shot == shot);

        internal void Clear()
        {
            _met.Clear();
            _told.Clear();
        }

        private static bool IsFar(Place one, float x, float y) => (one.X - x) * (one.X - x) + (one.Y - y) * (one.Y - y) >= FlightLog.Near * FlightLog.Near;

        private static void Add(List<Place> to, int shot, float x, float y, float now)
        {
            if (to.Count == Most) to.RemoveAt(0);
            to.Add(new Place { Shot = shot, X = x, Y = y, Until = now + RememberSec });
        }

        internal void Forget(float now)
        {
            _met.RemoveAll(one => now > one.Until);
            _told.RemoveAll(one => now > one.Until);
        }
    }
}

using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: finds an enemy that the host does not have any more. The host tells of every enemy it has at least every
    /// EnemyStream.RestTicks ticks, also of one at rest, so one that is missing in many messages is gone, whatever happened to
    /// the news of its end. A last net: that news is reliable and in order, and nothing is known to get past it.
    /// Counted in ticks that arrived, not in seconds: after a pause of the network nobody has been heard of. So the host has to
    /// say something in every tick for a while, see RollCall. Uses no Unity type.
    /// </summary>
    internal sealed class LeftBehind
    {
        internal const int Ticks = 100; // 5 s, twelve turns of an enemy at rest: with a third of all messages lost, one in half a million misses them all
        internal const int LookEvery = 20;

        private readonly Dictionary<int, int> _heard = new Dictionary<int, int>();
        private ushort _last;
        private int _ticks;

        /// <summary>A message of that tick arrived. A tick can have several, and one can come late.</summary>
        /// <returns>True: it is time to look at all enemies.</returns>
        internal bool Message(ushort tick)
        {
            if (_ticks > 0 && (short)(tick - _last) <= 0) return false;
            _last = tick;
            return ++_ticks % LookEvery == 0;
        }

        internal void Heard(int id) => _heard[id] = _ticks;

        /// <summary>Whether the host has not told of it for too long. The first question about it counts as news of it.</summary>
        internal bool IsGone(int id)
        {
            if (_heard.TryGetValue(id, out int at)) return _ticks - at >= Ticks;
            _heard[id] = _ticks;
            return false;
        }

        internal void Forget(int id) => _heard.Remove(id);

        internal void Clear()
        {
            _heard.Clear();
            _ticks = 0;
        }
    }

    /// <summary>
    /// Host: whether a tick with nothing to tell of gets a message all the same, one without any enemy. With no enemy left there
    /// was none at all, and with a few at rest one in eight ticks: a guest that had kept the last enemy of a room kept it for good
    /// (LeftBehind counts the ticks that arrive). Only for a while after the number of enemies has changed.
    /// </summary>
    internal sealed class RollCall
    {
        internal const int Ticks = 3 * LeftBehind.Ticks; // 15 s: LeftBehind has its ticks and its look, also with half of them lost

        private int _had, _more;

        /// <summary>Once every tick.</summary>
        internal bool Speaks(int enemies)
        {
            if (enemies != _had) _more = Ticks;
            _had = enemies;
            if (_more == 0) return false;
            _more--;
            return true;
        }
    }
}

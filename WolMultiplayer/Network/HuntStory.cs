using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Whom a wave of an enemy hunts, from which step on. The host tells only changes. Uses no Unity type.</summary>
    internal sealed class HuntStory
    {
        private readonly List<KeyValuePair<int, byte>> _hunts = new List<KeyValuePair<int, byte>>(); // step, target; in the order told

        /// <summary>Host: the wave goes for this one now. True: guests have to be told.</summary>
        internal bool Goes(int step, byte target)
        {
            if (_hunts.Count > 0 && _hunts[_hunts.Count - 1].Value == target) return false;
            Hear(step, target);
            return true;
        }

        internal void Hear(int step, byte target) => _hunts.Add(new KeyValuePair<int, byte>(step, target));

        /// <summary>Guest: whom the host's wave hunted at this step, as far as is known here. False: nothing told yet.</summary>
        internal bool At(int step, out byte target)
        {
            for (int i = _hunts.Count - 1; i >= 0; i--)
                if (_hunts[i].Key <= step)
                {
                    target = _hunts[i].Value;
                    return true;
                }
            target = ShotTarget.Enemy;
            return false;
        }
    }
}

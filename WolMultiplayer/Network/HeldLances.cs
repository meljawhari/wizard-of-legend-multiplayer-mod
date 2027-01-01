using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: lances of ice that have met one whom they cannot carry, and wait for the host's word whether they break there. A lance gets its snow in the first picture after
    /// it was thrown. One thrown at point-blank breaks before that on the host, so there it never has any; while it waits here its snow does too.
    /// </summary>
    internal sealed class HeldLances
    {
        // The word is as early as the copy is so far, so it is a frame or two behind. A lance that flies on after all has its snow then.
        internal const float LongestSec = 0.15f;

        private readonly List<KeyValuePair<object, float>> _until = new List<KeyValuePair<object, float>>();

        internal void Met(object lance, float now)
        {
            _until.RemoveAll(one => one.Value <= now);
            if (!_until.Exists(one => ReferenceEquals(one.Key, lance))) _until.Add(new KeyValuePair<object, float>(lance, now + LongestSec));
        }

        internal bool Waits(object lance, float now) => _until.Count > 0 && _until.Exists(one => ReferenceEquals(one.Key, lance) && one.Value > now);

        internal void ForgetOld(float now) => _until.RemoveAll(one => one.Value <= now);

        internal void Clear() => _until.Clear();
    }
}

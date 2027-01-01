using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the minions of the wizards. The guest's game summons them itself and the host names each of its own, and
    /// either can come first. The oldest of one kind belongs to the oldest name for it.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class MinionPairs<T> where T : class
    {
        internal const float CreateSec = 1f;  // a cast that this screen missed is made up for sooner (CopiedCast)
        internal const float DropSec = 2f;    // the host's word needs a round trip

        internal const float DeathSec = 0.5f; // see DeathWaits

        internal struct Named
        {
            public int Id, Slot, Health;
            public string Prefab;
            public float X, Y, Since;
            public bool Signature, Upgraded;
        }

        private struct Here
        {
            public T Minion;
            public int Slot;
            public string Prefab;
            public float Since;
        }

        private readonly List<Named> _named = new List<Named>();
        private readonly List<Here> _here = new List<Here>();

        internal bool Any => _named.Count + _here.Count > 0;

        internal void Summoned(T minion, int slot, string prefab, float now) =>
            _here.Add(new Here { Minion = minion, Slot = slot, Prefab = prefab, Since = now });

        internal void Name(Named named) => _named.Add(named);

        /// <summary>The next name together with its minion, or false.</summary>
        internal bool TryPair(out int id, out T? minion)
        {
            for (int i = 0; i < _named.Count; i++)
            {
                var named = _named[i];
                int at = _here.FindIndex(h => h.Slot == named.Slot && h.Prefab == named.Prefab);
                if (at < 0) continue;
                id = named.Id;
                minion = _here[at].Minion;
                _named.RemoveAt(i);
                _here.RemoveAt(at);
                return true;
            }
            id = -1;
            minion = null;
            return false;
        }

        /// <summary>A minion of the host that this screen has not summoned in all that time. It waits for its wizard: for a guest that joins the word is here
        /// behind the loading screen, and the wizards come after that, up to 0.8 s later on a fast computer.</summary>
        internal bool TryMissing(float now, System.Predicate<int> isHere, out Named named)
        {
            int at = _named.FindIndex(n => now - n.Since > CreateSec && isHere(n.Slot));
            named = at < 0 ? new Named() : _named[at];
            if (at >= 0) _named.RemoveAt(at);
            return at >= 0;
        }

        /// <summary>A minion here that the host has not named in all that time, so it has none.</summary>
        internal T? NextUnknown(float now)
        {
            int at = _here.FindIndex(h => now - h.Since > DropSec);
            if (at < 0) return null;
            var minion = _here[at].Minion;
            _here.RemoveAt(at);
            return minion;
        }

        /// <summary>All that are here and that the host has not named.</summary>
        internal void UnnamedInto(List<T> into)
        {
            foreach (var one in _here) into.Add(one.Minion);
        }

        /// <summary>One like this is here and the host has not named it.</summary>
        internal bool Unnamed(System.Predicate<T> which) => _here.Exists(h => which(h.Minion));

        /// <summary>One here that is gone, and that the host never had.</summary>
        internal void Forget(T minion) => _here.RemoveAll(h => ReferenceEquals(h.Minion, minion));

        /// <summary>The host has named it and it is not here yet.</summary>
        internal bool IsAwaited(int id) => _named.Exists(n => n.Id == id);

        /// <summary>
        /// It died on the host before it was here: whether its death still waits for it. A wizard's cast shows here a moment later than on the host, and a minion that was over right
        /// after it had come was gone before its copy came: that one never attacked, and stood there until DropSec. Shorter than CreateSec, or it would be made up for only to die.
        /// </summary>
        internal bool DeathWaits(int id, float waited) => waited < DeathSec && IsAwaited(id);

        /// <summary>It died on the host before it was paired.</summary>
        internal void Forget(int id) => _named.RemoveAll(n => n.Id == id);

        internal void Clear()
        {
            _named.Clear();
            _here.Clear();
        }
    }
}

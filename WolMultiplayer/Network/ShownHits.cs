using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: hits whose sound and spark were shown at once: own ones on other wizards, and all on enemies (HitLooks, by
    // the enemy's id instead of a slot). The host's news of such a hit follows a round trip later and must not show them again. Uses no Unity type.
    internal sealed class ShownHits
    {
        internal const float NewsSec = 1f; // later than this the host did not count the hit

        private struct Shown
        {
            public int Slot;
            public string Skill;
            public float At;
            public bool Flashed;
        }

        private readonly List<Shown> _waiting = new List<Shown>();
        private readonly float _sec;

        internal ShownHits(float sec = NewsSec) => _sec = sec;

        internal int Count => _waiting.Count;

        // seen false: the blow had no sound and no spark here, so the host's news of the next one must still show them. A fire ball that has just met another
        // one goes on for a moment without its damage; on the host it had struck the wizard first (relics-duel-9 2026-12-28_03-55-41, 122.1 s).
        internal void Add(int slot, string skill, float now, bool seen = true, bool flashed = false)
        {
            _waiting.RemoveAll(s => now - s.At > _sec);
            if (!seen) return;
            _waiting.Add(new Shown { Slot = slot, Skill = skill, At = now, Flashed = flashed });
        }

        // True once for each hit that was shown.
        internal bool Take(int slot, string skill, float now) => Take(slot, skill, now, out _);

        private bool Take(int slot, string skill, float now, out Shown found, bool keeps = false) => Take(s => s.Slot == slot && s.Skill == skill, now, out found, keeps);

        private bool Take(System.Predicate<Shown> which, float now, out Shown found, bool keeps = false)
        {
            found = default(Shown);
            int i = _waiting.FindIndex(s => now - s.At <= _sec && which(s));
            if (i < 0) return false;
            found = _waiting[i];
            if (!keeps) _waiting.RemoveAt(i);
            return true;
        }

        // On an enemy. The first tick of burning, shock and the like shows nothing, so it stands for no news of the host's; and a
        // later tick, which does, stands for a tick only and not for a blow.
        /// <param name="flashed">It could colour the body: no armor was in the way here.</param>
        /// <param name="element">Of a blow that showed it, else AnyElement: a shield or a guard sounds the same whatever strikes it.</param>
        internal void AddOnEnemy(int enemy, bool seen, bool fromStatus, float now, bool flashed = true, int element = AnyElement)
        {
            Add(enemy, KindOf(fromStatus, element), now, seen, flashed);
        }

        internal bool TakeOnEnemy(int enemy, bool fromStatus, float now) => TakeOnEnemy(enemy, fromStatus, now, out _);

        // The guest's fire had met an enemy that the host's missed. The host's water struck it 0.3 s later, was taken for that
        // fire, and its splash and its sound were missing (playthrough-hard 2026-12-28_06-41-42, four times).
        internal bool TakeOnEnemy(int enemy, bool fromStatus, float now, out bool flashed, int element = AnyElement) =>
            TakeOnEnemy(enemy, fromStatus, now, out flashed, out _, element);

        /// <summary>Whether TakeOnEnemy would find one. It stays.</summary>
        internal bool HasOnEnemy(int enemy, bool fromStatus, float now, int element) => TakeShown(enemy, fromStatus, now, out _, element, keeps: true);

        /// <param name="otherwise">A shield or a guard took it on one of the two screens and not on the other, so it has not been seen as it was.</param>
        internal bool TakeOnEnemy(int enemy, bool fromStatus, float now, out bool flashed, out bool otherwise, int element)
        {
            bool taken = TakeShown(enemy, fromStatus, now, out var found, element);
            flashed = found.Flashed;
            otherwise = taken && !fromStatus && found.Skill == KindOf(false, AnyElement) != (element == AnyElement);
            return taken;
        }

        private bool TakeShown(int enemy, bool fromStatus, float now, out Shown found, int element, bool keeps = false)
        {
            if (fromStatus || element == AnyElement)
            {
                string kind = KindOf(fromStatus, AnyElement);
                return Take(s => s.Slot == enemy && s.Skill.StartsWith(kind, System.StringComparison.Ordinal), now, out found, keeps);
            }
            return Take(enemy, KindOf(false, element), now, out found, keeps) || Take(enemy, KindOf(false, AnyElement), now, out found, keeps);
        }

        internal const int AnyElement = -1;

        private static string KindOf(bool fromStatus, int element) =>
            fromStatus ? "status" : element == AnyElement ? "blow" : "blow of " + element.ToString(System.Globalization.CultureInfo.InvariantCulture);

        internal void Clear() => _waiting.Clear();
    }
}

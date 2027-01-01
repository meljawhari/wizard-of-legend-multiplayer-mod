using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Takes destroyed things out of the mod's lists while a level goes on. Each list is looked through once a round, and an entry goes at the second look that finds it
    /// destroyed: a late word of the host may still ask for a shot that has just ended (AttackDice.GoneShot). No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class GoneSweep
    {
        internal const float RoundSec = 30f;

        private readonly List<object> _lists = new List<object>();
        private readonly List<Func<int>> _looks = new List<Func<int>>();
        private int _next;
        private float _nextAt;

        internal int LetGo { get; private set; } // in all

        internal void Add<TKey, T>(Dictionary<TKey, T> all, Func<TKey, T, bool> isGone)
        {
            HashSet<TKey> seen = new HashSet<TKey>(all.Comparer), before = new HashSet<TKey>(all.Comparer);
            Add(all, () =>
            {
                List<TKey>? over = null;
                foreach (var one in all)
                    if (!isGone(one.Key, one.Value)) continue;
                    else if (before.Contains(one.Key)) (over ??= new List<TKey>()).Add(one.Key);
                    else seen.Add(one.Key);
                if (over != null) foreach (var key in over) all.Remove(key);
                Turn(ref seen, ref before);
                return over?.Count ?? 0;
            });
        }

        internal void Add<T>(HashSet<T> all, Func<T, bool> isGone)
        {
            HashSet<T> seen = new HashSet<T>(all.Comparer), before = new HashSet<T>(all.Comparer);
            Add(all, () =>
            {
                int gone = all.RemoveWhere(one => IsOver(one, isGone, seen, before));
                Turn(ref seen, ref before);
                return gone;
            });
        }

        internal void Add<T>(List<T> all, Func<T, bool> isGone)
        {
            HashSet<T> seen = new HashSet<T>(), before = new HashSet<T>();
            Add(all, () =>
            {
                int gone = all.RemoveAll(one => IsOver(one, isGone, seen, before));
                Turn(ref seen, ref before);
                return gone;
            });
        }

        /// <summary>Every frame. Looks through one list at most.</summary>
        internal void Step(float now)
        {
            if (_looks.Count == 0 || now < _nextAt) return;
            _nextAt = now + RoundSec / _looks.Count;
            _next %= _looks.Count;
            LetGo += _looks[_next++]();
        }

        /// <summary>The handlers of an event without those of things that are gone.</summary>
        internal static Delegate? Without(Delegate? handlers, Func<object, bool> isGone)
        {
            if (handlers == null) return null;
            // Made anew, and not by Delegate.Remove. The game's Mono notes the way back in every link of the chain that is asked for its list, and the copies that Remove makes keep that note:
            // each handler that stayed held the whole chain as it was before, with the wizards just let go of (memory-rounds 2026-12-30_00-01-32, 4 of 16).
            Delegate? left = null;
            foreach (var one in handlers.GetInvocationList())
                if (one.Target == null || !isGone(one.Target)) left = Delegate.Combine(left, one);
            return left;
        }

        private void Add(object all, Func<int> look)
        {
            if (_lists.Exists(one => ReferenceEquals(one, all))) return; // patched again
            _lists.Add(all);
            _looks.Add(look);
        }

        private static bool IsOver<T>(T one, Func<T, bool> isGone, HashSet<T> seen, HashSet<T> before)
        {
            if (!isGone(one)) return false;
            if (before.Contains(one)) return true;
            seen.Add(one);
            return false;
        }

        private static void Turn<T>(ref HashSet<T> seen, ref HashSet<T> before)
        {
            before.Clear();
            var empty = before;
            before = seen;
            seen = empty;
        }
    }
}

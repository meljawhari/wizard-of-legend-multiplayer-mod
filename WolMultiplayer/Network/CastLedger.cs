using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: what strikes, and by which press of which wizard's arcana it was made, so that it can go when the host refuses that
    /// press. A thing that the host's cast made must never go: in doubt it stays. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class CastLedger<T> where T : class
    {
        internal const float OthersSec = 2f;  // the strikes of a timed cast follow each other sooner than that
        internal const float LateSec = 3f;    // what a refused cast still makes after the refusal
        private const int Prune = 256;

        private sealed class Made
        {
            public int Slot;
            public string Arcana = "";
            public ushort Press;
            public float At;
            public float Shown; // since when it has been at work in this use: one of a pool comes round again within its cast
            public bool Stays;
            public int Number; // which cast since its press, from 1. One after the first goes only if the host cast none of them, or if it is named
            public object? By; // the thing that made it, see MadeBy
            public bool Lent; // see NoteLent
        }

        private struct Refusal
        {
            public int Slot;
            public string Arcana;
            public ushort Press;
            public float Until;
            public bool All; // what every cast of the press had made
            public int Number; // or this one of them
        }

        private readonly Dictionary<T, Made> _made = new Dictionary<T, Made>();
        private readonly List<Refusal> _refused = new List<Refusal>();
        private readonly Dictionary<object, Made> _makers = new Dictionary<object, Made>(); // things that make attacks of their own
        private readonly Func<T, bool> _gone, _active, _pooled;

        private readonly HashSet<object> _read = new HashSet<object>(); // makers whose cast was read off their own attack
        private readonly Func<object, bool>? _makerGone;

        /// <summary>
        /// gone: destroyed. active: it is at work now. pooled: the game hands it out again as a new thing. makerGone: it makes
        /// nothing any more.
        /// </summary>
        internal CastLedger(Func<T, bool> gone, Func<T, bool> active, Func<T, bool> pooled, Func<object, bool>? makerGone = null)
        {
            _makerGone = makerGone;
            _gone = gone;
            _active = active;
            _pooled = pooled;
        }

        /// <summary>
        /// A cast of this arcana gave it its attack. number: which cast since the press, from 1. True: the press has been refused
        /// already, so it goes too. certain: the wizard's own code made it just now, so it is of this press however close an earlier
        /// cast was.
        /// </summary>
        internal bool Note(T it, int slot, string arcana, ushort press, int number, float now, bool certain = false, object? by = null)
        {
            if (_made.TryGetValue(it, out var old))
            {
                // Also one of a pool that comes round again within its cast: it goes if the press was refused (a storm of swords).
                if (old.Slot == slot && old.Arcana == arcana && old.Press == press && _pooled(it))
                {
                    old.Shown = now;
                    old.By = by;
                    if ((certain || old.Number < 0) && !old.Stays && number != 0) old.Number = number; // the next cast from the same held button took it out of the pool again
                }
                if (old.Slot == slot && old.Arcana == arcana && old.Press == press) return !old.Stays && IsRefused(slot, arcana, press, old.Number, now);
                // One that is not of a pool was made for the earlier press, or is a part of its wizard.
                if (!_pooled(it))
                {
                    old.Stays = true;
                    return false;
                }
                _made.Remove(it);
            }
            var made = new Made { Slot = slot, Arcana = arcana, Press = press, At = now, Shown = now, Stays = number == 0, Number = number, By = by };
            foreach (var one in _made)
                if (!certain && one.Value.Slot == slot && one.Value.Arcana == arcana && one.Value.Press != press
                    && (now - one.Value.At < OthersSec || !_gone(one.Key) && _active(one.Key)))
                {
                    made.Stays = true;
                    break;
                }
            if (_made.Count >= Prune) Drop(now);
            _made[it] = made;
            return !made.Stays && IsRefused(slot, arcana, press, made.Number, now);
        }

        /// <summary>
        /// Something else made it under the name of this wizard's arcana, a relic for one. It is of no cast of that arcana, whatever becomes of its presses, also if it is given its name once more.
        /// </summary>
        internal void NoteLent(T it, int slot, float now)
        {
            if (_made.Count >= Prune) Drop(now);
            _made[it] = new Made { Slot = slot, At = now, Shown = now, Stays = true, Lent = true };
        }

        private bool IsRefused(int slot, string arcana, ushort press, int number, float now) =>
            _refused.Exists(r => now <= r.Until && r.Slot == slot && r.Arcana == arcana && r.Press == press && (r.All || r.Number == number));

        /// <summary>This thing is of that cast, and what it makes later is too (NoteBy).</summary>
        internal void Maker(object maker, int slot, string arcana, ushort press, int number, float now, object? by = null)
        {
            _read.Remove(maker);
            _makers[maker] = new Made { Slot = slot, Arcana = arcana, Press = press, At = now, Stays = number == 0, Number = number, By = by };
        }

        /// <summary>The same, read off the maker's own attack.</summary>
        internal void MakerRead(object maker, T own, float now)
        {
            if (!_made.TryGetValue(own, out var made) || made.Lent) return;
            // It can name its own attack anew: that does not say who made it.
            var by = !ReferenceEquals(made.By, maker) ? made.By : _makers.TryGetValue(maker, out var before) ? before.By : null;
            Maker(maker, made.Slot, made.Arcana, made.Press, made.Stays ? 0 : made.Number, now, by);
            _read.Add(maker);
        }

        /// <summary>It makes nothing any more.</summary>
        internal void ForgetMaker(object maker)
        {
            _makers.Remove(maker);
            _read.Remove(maker);
        }

        /// <summary>
        /// One of a pool is something else now, and its attack tells nothing: what was read off it before no longer holds. What
        /// it was given as it was made stays.
        /// </summary>
        internal void ForgetRead(object maker)
        {
            if (_read.Remove(maker)) _makers.Remove(maker);
        }

        /// <summary>
        /// Ends each and empties the list, also those that are added while one ends. One that fails is told and stops neither the
        /// others nor the caller: the caller can be a step of a coroutine of the game, which an exception would stop for good.
        /// </summary>
        internal static void EndAll(List<T> items, Action<T> end, Action<Exception> failed)
        {
            for (int i = 0; i < items.Count; i++)
                try { end(items[i]); }
                catch (Exception e) { failed(e); }
            items.Clear();
        }

        /// <summary>The cast that this maker is of. number: which one with its press, 0 = what it makes stays.</summary>
        internal bool TryMaker(object maker, out int slot, out string arcana, out ushort press, out int number)
        {
            bool found = _makers.TryGetValue(maker, out var made);
            slot = found ? made.Slot : -1;
            arcana = found ? made.Arcana : "";
            press = found ? made.Press : (ushort)0;
            number = !found || made.Stays ? 0 : made.Number;
            return found;
        }

        /// <summary>
        /// A thing that acts by itself made it: it is of that thing's cast, whatever press came since. A maker that is not known
        /// leaves it standing. True: that cast has been refused, so it goes too.
        /// </summary>
        internal bool NoteBy(T it, object maker, float now)
        {
            if (TryMaker(maker, out int slot, out string arcana, out ushort press, out int number))
                return Note(it, slot, arcana, press, number, now, true, maker);
            Forget(it);
            return false;
        }

        /// <summary>It is something else now.</summary>
        internal void Forget(T it) => _made.Remove(it);

#if DEBUG
        /// <summary>What is noted of this arcana, for the log of a refusal.</summary>
        internal string Describe(int slot, string arcana)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var one in _made.Values)
                if (one.Slot == slot && one.Arcana == arcana)
                {
                    string what = "press " + one.Press + (one.Stays ? " stays" : one.Number > 1 ? " cast " + one.Number : "");
                    counts.TryGetValue(what, out int many);
                    counts[what] = many + 1;
                }
            var all = new List<string>();
            foreach (var one in counts) all.Add(one.Key + " x" + one.Value);
            return all.Count == 0 ? "nothing" : string.Join(", ", all.ToArray());
        }
#endif

        /// <summary>The host's wizard did not cast with this press: what goes. later: none of its casts; otherwise the one of this number only.</summary>
        internal List<T> Refuse(int slot, string arcana, ushort press, float now, bool later = false, int number = 1)
        {
            _refused.RemoveAll(r => now > r.Until);
            _refused.Add(new Refusal { Slot = slot, Arcana = arcana, Press = press, Until = now + LateSec, All = later, Number = number });
            var goes = new List<T>();
            foreach (var one in _made)
                if (!one.Value.Stays && (later || one.Value.Number == number) && one.Value.Slot == slot && one.Value.Arcana == arcana && one.Value.Press == press) goes.Add(one.Key);
            return goes;
        }

        /// <summary>
        /// A cast begins under the name of one that never was (PressCasts). What is noted of that one, and what was refused, keeps a number that no cast has: its maker can still make something,
        /// and that goes. What the new cast makes stays.
        /// </summary>
        internal void NamedAgain(int slot, string arcana, ushort press, int number)
        {
            foreach (var made in new List<Made>(_made.Values))
                if (made.Slot == slot && made.Arcana == arcana && made.Press == press && made.Number == number) made.Number = -number;
            foreach (var made in new List<Made>(_makers.Values))
                if (made.Slot == slot && made.Arcana == arcana && made.Press == press && made.Number == number) made.Number = -number;
            for (int i = 0; i < _refused.Count; i++)
            {
                var one = _refused[i];
                if (one.All || one.Slot != slot || one.Arcana != arcana || one.Press != press || one.Number != number) continue;
                one.Number = -number;
                _refused[i] = one;
            }
        }

        /// <summary>
        /// The host's wizard never made this thing, though it did cast: what it had made here by now, and what that had made in turn. since: one of
        /// a pool has been this thing since then, and what it made before is another's.
        /// </summary>
        internal List<T> MadeBy(object root, float since = float.MinValue)
        {
            var goes = new List<T>();
            foreach (var one in _made)
                if (!one.Value.Stays && one.Value.Shown >= since && ComesFrom(one.Value.By, root)) goes.Add(one.Key);
            return goes;
        }

        /// <summary>This maker is root, or was made by it, or by what it had made.</summary>
        internal bool ComesFrom(object? maker, object root)
        {
            for (int far = 0; maker != null && far < 8; far++) // 8: none is as deep, and two of a pool could name each other
            {
                if (ReferenceEquals(maker, root)) return true;
                maker = _makers.TryGetValue(maker, out var made) ? made.By : null;
            }
            return false;
        }

        /// <summary>For what a thing that this one makes belongs to, though it is given no name. number: as in TryMaker.</summary>
        internal bool TryCast(T it, out int slot, out string arcana, out ushort press, out int number)
        {
            bool found = _made.TryGetValue(it, out var made) && !made.Lent;
            slot = found ? made.Slot : -1;
            arcana = found ? made.Arcana : "";
            press = found ? made.Press : (ushort)0;
            number = !found || made.Stays ? 0 : made.Number;
            return found;
        }

        /// <summary>The host's cast has this one too, though the rest of the cast is refused.</summary>
        internal void Keep(T it)
        {
            if (_made.TryGetValue(it, out var made)) made.Stays = true;
        }

        /// <summary>One that goes: whose it is, and since when it has been shown. Whether a later cast's goes too was decided before (Refuse, Note).</summary>
        internal bool TryGet(T it, out int slot, out string arcana, out float at)
        {
            bool found = _made.TryGetValue(it, out var made) && !made.Stays;
            slot = found ? made.Slot : -1;
            arcana = found ? made.Arcana : "";
            at = found ? made.Shown : 0f;
            return found;
        }

        internal void Clear()
        {
            _made.Clear();
            _refused.Clear();
            _makers.Clear();
            _read.Clear();
        }

        internal void ForgetGone(float now) => Drop(now);

        private void Drop(float now)
        {
            var gone = new List<T>();
            foreach (var one in _made)
                if (_gone(one.Key) || now - one.Value.At > OthersSec && !_active(one.Key)) gone.Add(one.Key);
            foreach (var it in gone) _made.Remove(it);
            if (_makerGone == null) return;
            var done = new List<object>();
            foreach (var maker in _makers.Keys)
                if (_makerGone(maker)) done.Add(maker);
            foreach (var maker in done)
            {
                _makers.Remove(maker);
                _read.Remove(maker);
            }
        }
    }
}

using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Shots whose flight ended on this screen without having met anybody (LateBursts.cs). The host's word that one met somebody
    /// in the last frames of its flight can be here only after that. Uses no Unity type.
    /// </summary>
    internal sealed class SpentShots<T> where T : class
    {
        private const int Most = 32; // three casts of the most balls

        private struct One
        {
            public int Caster, Thing, Mark;
            public float X, Y, WayX, WayY, At;
            public T What;
        }

        private readonly List<One> _all = new List<One>();

        internal int Count => _all.Count;

        /// <param name="caster">Whose, and of which kind.</param>
        /// <param name="wayX">Which way it flew, of length 1.</param>
        /// <param name="thing">Its number, if it has one: see Closest.Between.</param>
        /// <param name="mark">A number that picks it when the word has the same, and says nothing otherwise: see ArcanaMeets.SeedNumber.</param>
        internal void Add(int caster, float x, float y, float wayX, float wayY, float now, T what, int thing = 0, int mark = 0)
        {
            if (_all.Count >= Most) _all.RemoveAt(0);
            _all.Add(new One { Caster = caster, X = x, Y = y, WayX = wayX, WayY = wayY, At = now, What = what, Thing = thing, Mark = mark });
        }

        /// <summary>The one that flew closest past this place, once each. Null: none did, or too long ago.</summary>
        internal T? Take(int caster, float x, float y, float reach, float now, float longestAgo, int thing = 0)
        {
            int best = Find(caster, x, y, reach, now, longestAgo, thing);
            if (best < 0) return null;
            var found = _all[best].What;
            _all.RemoveAt(best);
            return found;
        }

        /// <summary>Whether Take would find one. It stays.</summary>
        internal bool Has(int caster, float x, float y, float reach, float now, float longestAgo, int thing = 0) =>
            Find(caster, x, y, reach, now, longestAgo, thing) >= 0;

        /// <summary>Whether the very one with this number is here. It stays.</summary>
        internal bool HasMark(int caster, float now, float longestAgo, int mark)
        {
            foreach (var one in _all)
                if (one.Caster == caster && now - one.At <= longestAgo && Closest.Same(one.Mark, mark)) return true;
            return false;
        }

        private int Find(int caster, float x, float y, float reach, float now, float longestAgo, int thing)
        {
            return Find(caster, x, y, reach, now, longestAgo, thing, out _);
        }

        /// <summary>How far beside this place the one flew that Take would find. float.MaxValue: there is none.</summary>
        internal float Nearest(int caster, float x, float y, float reach, float now, float longestAgo, int thing = 0) =>
            Find(caster, x, y, reach, now, longestAgo, thing, out double away) < 0 ? float.MaxValue : (float)System.Math.Sqrt(System.Math.Max(0, away));

        private int Find(int caster, float x, float y, float reach, float now, float longestAgo, int thing, out double least)
        {
            int best = -1;
            least = reach * reach;
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                var one = _all[i];
                if (one.Caster != caster || now - one.At > longestAgo) continue;
                float dx = x - one.X, dy = y - one.Y, ahead = dx * one.WayX + dy * one.WayY;
                if (ahead < 0f) // it came past there: how far beside it
                {
                    dx -= one.WayX * ahead;
                    dy -= one.WayY * ahead;
                }
                double away = Closest.Same(one.Mark, thing) ? -1.0 : Closest.Between(one.Thing, thing, dx * dx + dy * dy);
                if (away >= least) continue;
                least = away;
                best = i;
            }
            return best;
        }

        /// <summary>How many of this caster's have ended a moment ago.</summary>
        internal int CountOf(int caster, float now, float longestAgo)
        {
            int count = 0;
            foreach (var one in _all)
                if (one.Caster == caster && now - one.At <= longestAgo) count++;
            return count;
        }

        internal bool Has(int caster)
        {
            foreach (var one in _all)
                if (one.Caster == caster) return true;
            return false;
        }

        /// <summary>Without those that ended before. Each keeps its wizard in memory with all it has, and the next one that comes may be a round away.</summary>
        internal void ForgetOld(float before) => _all.RemoveAll(one => one.At < before);

        internal void Clear() => _all.Clear();
    }
}

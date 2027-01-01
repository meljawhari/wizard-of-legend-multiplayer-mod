using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whom an arcana of the host's found in reach as it looked: Tele Strike before each strike, the signature of Ice Wave and Vine Pull Dash and Grasping Earth once. The host tells
    /// them one by one, in the order in which they are taken, or that there was nobody (Kind Strike, Wave, Vine, Rock of ShotTarget). See InReach.cs. Uses no Unity type.
    /// </summary>
    internal sealed class ReachWords
    {
        internal const int Unnumbered = -1;      // somebody without a number of the mod's
        internal const ushort NoNumber = 0xFF00; // and above, + the way to it (Heading): no enemy has such an id (EnemyStateSync.IdLimit)
        internal const int MostWaves = 6, WavesOfNobody = 3; // of the signature of Ice Wave
        internal const int MostVines = 8, FewestVines = 5;   // of Vine Pull Dash: the first at those in reach, the others at nobody

        internal const int MostRocks = 48;                   // Grasping Earth has no limit; a room never holds so many

        private const float WordSec = 2f; // the word about the cast of a guest's copy can be here before the copy casts
        private const int MostWaiting = 4 * MostRocks;

        private readonly EarlyNews<ShotTarget> _words = new EarlyNews<ShotTarget>(WordSec, MostWaiting);

        internal static int Most(byte kind) => kind == ShotTarget.Strike ? 1 : kind == ShotTarget.Wave ? MostWaves : kind == ShotTarget.Rock ? MostRocks : MostVines;

        /// <summary>What the host says about one look. For a strike index says which look of the cast it was; of the others there is one, and it says which of them.</summary>
        /// <param name="keys">As KeyOf.</param>
        /// <param name="ways">To each of them, for one without a number: there can be many, as the eight boulders of a shield.</param>
        internal static List<ShotTarget> Tell(byte kind, byte caster, ushort cast, int look, IList<int> keys, IList<byte>? ways = null)
        {
            int count = Math.Min(keys.Count, Most(kind));
            var words = new List<ShotTarget>();
            for (int i = 0; i < Math.Max(1, count); i++)
            {
                var word = new ShotTarget { Kind = kind, Caster = caster, Cast = cast, Index = unchecked((byte)(kind == ShotTarget.Strike ? look : i)), Round = (byte)count, Target = ShotTarget.Nobody };
                if (count > 0)
                {
                    bool wizard = keys[i] >= 0 && keys[i] < Slots;
                    word.Target = wizard ? (byte)keys[i] : ShotTarget.Enemy;
                    word.EnemyId = wizard ? (ushort)0 : keys[i] == Unnumbered ? (ushort)(NoNumber + (ways == null ? 0 : ways[i])) : (ushort)(keys[i] - Slots);
                }
                words.Add(word);
            }
            return words;
        }

        private const int Slots = 4;

        /// <summary>One number for a wizard or an enemy.</summary>
        internal static int KeyOf(int slot, int enemyId) => slot >= 0 ? slot : enemyId >= 0 && enemyId < NoNumber ? Slots + enemyId : Unnumbered;

        internal static int KeyOf(ShotTarget word) => word.Target == ShotTarget.Enemy ? KeyOf(-1, word.EnemyId >= NoNumber ? -1 : word.EnemyId) : word.Target;

        /// <summary>Which way one without a number is from the caster. 0: not told.</summary>
        internal static byte WayOf(ShotTarget word) => word.EnemyId >= NoNumber ? (byte)word.EnemyId : (byte)0;

        internal void Hear(ShotTarget word, float now) => _words.AddForgettingOldest(word, now);

        /// <summary>All that the host said about this look, in its order; empty = there was nobody. Null: its word is not here, or not all of it. It is no longer kept.</summary>
        internal List<ShotTarget>? Take(byte kind, byte caster, ushort cast, int look, float now)
        {
            if (!Has(kind, caster, cast, look)) return null;
            var all = new List<ShotTarget>();
            while (_words.TryTake(now, word => IsAbout(word, kind, caster, cast, look), out var next)) all.Add(next);
            if (all.Count == 0) return null; // too old
            if (all.Exists(word => word.Target == ShotTarget.Nobody)) all.Clear();
            all.Sort((a, b) => a.Index.CompareTo(b.Index));
            return all;
        }

        internal bool Has(byte kind, byte caster, ushort cast, int look)
        {
            int here = 0, count = 0;
            _words.Has(word =>
            {
                if (!IsAbout(word, kind, caster, cast, look)) return false;
                here++;
                count = Math.Max(1, (int)word.Round);
                return false; // all are to be seen
            });
            return here > 0 && here >= count;
        }

        internal void Clear() => _words.Clear();

        private static bool IsAbout(ShotTarget word, byte kind, byte caster, ushort cast, int look) =>
            word.Kind == kind && word.Caster == caster && word.Cast == cast && (kind != ShotTarget.Strike || word.Index == unchecked((byte)look));

        /// <summary>How many waves come up when so many were in reach.</summary>
        internal static int Waves(int inReach) => inReach == 0 ? WavesOfNobody : Math.Min(inReach, MostWaves);

        internal static int Vines(int inReach) => Math.Max(FewestVines, Math.Min(inReach, MostVines));

        /// <summary>
        /// Which of the waves that came up here is which of the host's: for each of the told ones the place of one here, or -1 if one has to be made. Whoever has one keeps it. With turn
        /// one that was for somebody else turns to who has none, else it has to go out: a rock goes straight at whom it came up for. If one screen found nobody at all none
        /// stays, for then they come up in a ring, each its own way.
        /// </summary>
        internal static int[] Match(IList<int> here, IList<int> told, bool foundHere, bool turn)
        {
            var match = new int[told.Count];
            var free = new List<int>();
            for (int i = 0; i < here.Count; i++) free.Add(i);
            for (int i = 0; i < match.Length; i++)
            {
                match[i] = -1;
                int own = foundHere ? free.FindIndex(one => here[one] == told[i]) : -1;
                if (own < 0) continue;
                match[i] = free[own];
                free.RemoveAt(own);
            }
            for (int i = 0; foundHere && turn && i < match.Length && free.Count > 0; i++)
            {
                if (match[i] >= 0) continue;
                match[i] = free[0];
                free.RemoveAt(0);
            }
            return match;
        }

        /// <summary>A guest's Tele Strike that finds nobody waits for the host's word if somebody is so close to the edge of the reach that the host may have found them.</summary>
        internal static bool WaitsForWord(bool anyHere, bool anyNearTheEdge, bool wordIsHere) => !anyHere && anyNearTheEdge && !wordIsHere;
    }
}

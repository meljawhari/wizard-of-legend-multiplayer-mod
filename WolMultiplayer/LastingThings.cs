using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // What somebody made and what lives by a clock of its own: a Whirling Axe, an open Void Shift, wards, traps, fields, decoys. After a frame so long that a game did not
    // count all of it (LostTimeSync), such a thing went sooner or later than the host's, and if the cooldown of its arcana begins only then, that did too.
    // What strikes is found by itself (StandingThings). What does not is named here. coverage/clocks.tsv has every other kind of the game with a clock, each with its reason.
    [ModFeature]
    internal static class LastingThings
    {
        private const float LeastSec = 1f; // what lives for less is over before the word of a standstill is here

        private static readonly FieldInfo[] Harmless =
        {
            AccessTools.Field(typeof(Seeker), "durationStopwatch"), // it ends by the host's word; this is for its own look at the time
            AccessTools.Field(typeof(BasicMinion), "durationStopwatchID"), // the same: the bar over it
            AccessTools.Field(typeof(Snowman), "lifeTimeStopwatchID"),
            AccessTools.Field(typeof(IceDecoy), "durationStopwatchID"),
            AccessTools.Field(typeof(DecoyDash), "durationStopwatchID"),
            AccessTools.Field(typeof(DecoyDash), "lifeStopwatchID"),
            AccessTools.Field(typeof(Shark), "durationStopwatch"),
            AccessTools.Field(typeof(IceBarrier), "destroyStopwatch"),
            AccessTools.Field(typeof(SnowTrail), "destroyStopwatchID"),
            AccessTools.Field(typeof(MeteorRainCloud), "rainStopwatchID"),
            AccessTools.Field(typeof(Wave), "destroyStopwatchID"), // begun once all of it is there: walls of fire 3 s, of water 3.5 s, vines 3.75 s
            AccessTools.Field(typeof(TimedSelfDestruction), "lifeTimeStopwatchID"),
        };

        // Of these the second clock begins as the first is over. A warning, and then what it warned of.
        private static readonly Pair[] Pairs =
        {
            new Pair(typeof(ShockBox), "moveStopwatchID", "moveTime", "delayStopwatchID"), // four of them, one in the other: the posts go out, and after a pause the box strikes
            new Pair(typeof(FirePillar), "delayStopwatchID", "delay", "durationStopwatchID"),
            new Pair(typeof(EarthPillar), "spawnStopwatchID", "spawnDelay", "destroyStopwatchID"),
            new Pair(typeof(ChaosSwordSummon), "delayStopwatchID", "delayTime", "atkStopwatchID"),
        };

        internal sealed class Pair
        {
            internal readonly Type Kind;
            private readonly FieldInfo _first, _lasts, _second;

            internal Pair(Type kind, string first, string lasts, string second)
            {
                Kind = kind;
                _first = FieldOf(kind, first);
                _lasts = FieldOf(kind, lasts);
                _second = FieldOf(kind, second);
            }

            private static FieldInfo FieldOf(Type kind, string name) => AccessTools.Field(kind, name) ?? throw new MissingFieldException(kind.Name, name);

            private static ChaosTimeValues? Running(FieldInfo field, object thing) =>
                StandingThings.IdOf(field, thing) is int id && id != 0 && ChaosStopwatch.entries.TryGetValue(id, out var clock) ? clock : null;

            internal ChaosTimeValues? First(object thing) => Running(_first, thing);
            internal ChaosTimeValues? Second(object thing) => Running(_second, thing);
            internal float FirstLasts(object thing) => (float)_lasts.GetValue(thing);
            internal IEnumerable<int> Ids(object thing) => new[] { StandingThings.IdOf(_first, thing), StandingThings.IdOf(_second, thing) };
        }

        internal static Pair? PairOf(MonoBehaviour thing)
        {
            foreach (var pair in Pairs)
                if (pair.Kind.IsInstanceOfType(thing)) return pair;
            return null;
        }

        internal struct Lasting
        {
            public MonoBehaviour Thing;
            public List<ChaosTimeValues> Clocks;
        }

        /// <summary>
        /// All scripts of the scene. The engine goes through everything for it, whatever kind is asked for: 5 to 10 ms with 900 scripts. After a long frame the mod asked twice, for enemies and
        /// for this, then asked each script for all that can have a clock, and looked at a hundred kinds for the first time: 28 to 48 ms after a frame that was too long already (stood-clocks
        /// 2026-12-31_01-33-22), more in large rooms. So the list is made once, and what a kind can have is known.
        /// </summary>
        internal static MonoBehaviour[] Scripts()
        {
            var all = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            StageParts.Done("list of " + all.Length);
            return all;
        }

        private static readonly Dictionary<Type, bool> _canLast = new Dictionary<Type, bool>();

        /// <summary>Has this kind been looked at?</summary>
        internal static bool Knows(Type kind) => _canLast.ContainsKey(kind);

        /// <summary>Things of this kind can have a clock that Clocks tells of.</summary>
        internal static bool CanLast(Type kind)
        {
            if (!_canLast.TryGetValue(kind, out bool can))
            {
                StageParts.NewKind();
                _canLast[kind] = can = typeof(ShockBox).IsAssignableFrom(kind) || Harmless.Any(f => f.DeclaringType!.IsAssignableFrom(kind)) || StandingThings.HasClocks(kind);
            }
            return can;
        }

        // To look at a kind for the first time takes longer than all the rest. That is done while the game starts, not in the first long frame of a fight.
        private static void Patch(Harmony h)
        {
            foreach (var kind in AccessTools.GetTypesFromAssembly(typeof(Player).Assembly))
                if (kind != null && !kind.IsAbstract && !kind.ContainsGenericParameters && typeof(MonoBehaviour).IsAssignableFrom(kind)) CanLast(kind);
        }

        /// <summary>For each thing the clocks that run and that no thing before it has: the two ends of a Void Shift share one.</summary>
        internal static IEnumerable<Lasting> Clocks(MonoBehaviour[] all)
        {
            var had = new HashSet<int>();
            foreach (var thing in all)
            {
                if (!CanLast(thing.GetType()) || thing == null) continue;
                var running = new List<ChaosTimeValues>();
                foreach (int id in Ids(thing))
                    if (id != 0 && ChaosStopwatch.entries.TryGetValue(id, out var entry) && had.Add(id)) running.Add(entry);
                if (running.Any(clock => clock.useInterval || clock.timeVal >= LeastSec) || running.Count > 0 && thing is ShockBox) yield return new Lasting { Thing = thing, Clocks = running }; // its two together last longer
            }
        }

        private static IEnumerable<int> Ids(MonoBehaviour thing)
        {
            foreach (var field in Harmless)
                if (field.DeclaringType!.IsInstanceOfType(thing)) yield return StandingThings.IdOf(field, thing);
            if (thing is ShockBox) // strikes through its boss, so StandingThings does not find it
                foreach (int id in PairOf(thing)!.Ids(thing)) yield return id;
            foreach (int id in StandingThings.ClocksOf(thing)) yield return id;
        }

        private const int OrbitalTicks = 12; // VortexOrbital.Start: they circle for so many of its intervals, 3 s
        private static readonly AccessTools.FieldRef<VortexOrbital, bool> UseOrbit = AccessTools.FieldRefAccess<VortexOrbital, bool>("useOrbit");
        private static readonly FieldInfo OrbitalClock = AccessTools.Field(typeof(VortexOrbital), "atkStopwatchID"), ShiftClock = AccessTools.Field(typeof(VoidShift), "openStopwatchID"),
            Orbitals = AccessTools.Field(typeof(Player.UseVortexOrbital), "voArray"), OrbitalSec = AccessTools.Field(typeof(VortexOrbital), "atkInterval"),
            OrbitalsGone = AccessTools.Field(typeof(Player.UseVortexOrbital), "skillReady");
        private static readonly MethodInfo Shift = AccessTools.PropertyGetter(typeof(Player.UseVoidShift), "ActiveVS");
        private static readonly MethodInfo ShiftIsOpen = AccessTools.PropertyGetter(typeof(Player.UseVoidShift), "DetonateAvailable");

        internal static bool Circles(VortexOrbital orbital) => UseOrbit(orbital);

        /// <summary>How long this clock has run, if it can be told: one that ticks does not know with how many ticks it began.</summary>
        internal static float? Ran(ChaosTimeValues clock)
        {
            float next = clock.endTime - StandingThings.Now();
            if (!clock.useInterval) return clock.timeVal - next;
            bool orbitals = Mathf.Approximately(clock.intervalTime, (float)OrbitalSec.GetValue(null)) && clock.intervalsRemaining <= OrbitalTicks
                && UnityEngine.Object.FindObjectsOfType<VortexOrbital>().Any(o => Circles(o) && ChaosStopwatch.entries.TryGetValue(StandingThings.IdOf(OrbitalClock, o), out var its) && its == clock);
            return orbitals ? OrbitalTicks * clock.intervalTime - Left(clock) : (float?)null;
        }

        private static float Left(ChaosTimeValues clock) => clock.endTime - StandingThings.Now() + (clock.useInterval ? clock.intervalTime * Math.Max(0, clock.intervalsRemaining - 1) : 0f);

        /// <summary>The cooldown of this arcana begins only as what it made is gone, and that is still to come: in how many seconds. Null = nothing of the kind. Seekers go by the host's word.</summary>
        internal static float? CooldownComesIn(Player.SkillState arcana)
        {
            var ids = new List<int>();
            if (arcana is Player.UseWhirlingAxe) ids.AddRange(OldAxes.Clocks(arcana).Take(1)); // the first of them
            else if (arcana is Player.UseVoidShift && (bool)ShiftIsOpen.Invoke(arcana, null)) ids.Add(StandingThings.IdOf(ShiftClock, Shift.Invoke(arcana, null)));
            else if (arcana is Player.UseVortexOrbital && !(bool)OrbitalsGone.GetValue(arcana))
                ids.AddRange(((VortexOrbital[])Orbitals.GetValue(arcana)).Where(o => o != null && Circles(o)).Select(o => StandingThings.IdOf(OrbitalClock, o)).DefaultIfEmpty(0));
            if (ids.Count == 0) return null;
            return ids.Max(id => ChaosStopwatch.entries.TryGetValue(id, out var clock) ? Math.Max(0f, Left(clock)) : 0f);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A lancer leaps at about 20 units a second and strikes the ground as it comes down. A guest sees its body where the host's was a
    // tenth of a second ago, so the lance, the fire or the ice came up to two units short of where they hurt. They stay where
    // they were made, so they are made where the host's lancer was at that moment of its leap (Network/LeapPlace.cs). The body is
    // back where it was shown before the picture is drawn. The same when a blow ends the leap: the game lets the lancer land
    // and strike then too. Also for the landings of the super lancer, the earth boss and the fire boss, whose waves begin there.
    // The blast at the end of an earth rogue's burrow comes up at its body too: GroundAims.
    // A super coffin does not need it: it waits above its place for a while before it comes down.
    [ModFeature]
    internal static class LeapStrike
    {
        private const string Strike = "CreateLanceStrike"; // when it begins to fall
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Start = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Goal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, float> Done = AccessTools.FieldRefAccess<ThrownItem, float>("percentComplete");
        private static readonly AccessTools.FieldRef<ThrownItem, float> FlightSec = AccessTools.FieldRefAccess<ThrownItem, float>("calcFlightTime");

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var leap = typeof(Lancer.LancerLeapAttackState);
            var leaps = new List<Type>();
            yield return () => leaps.AddRange(AccessTools.GetTypesFromAssembly(leap.Assembly).Where(t => leap.IsAssignableFrom(t)));
            const int Parts = 4;
            for (int i = 0; i < Parts; i++)
            {
                int part = i;
                yield return () =>
                {
                    for (int n = part; n < leaps.Count; n += Parts)
                    {
                        At(h, leaps[n], Strike, nameof(BeforeStrike));
                        At(h, leaps[n], "OnLanding", nameof(BeforeLanding));
                    }
                };
            }
            yield return () =>
            {
                foreach (var attack in new[] { typeof(SuperLancer.SuperLancerRainLanceState), typeof(EarthBoss.EarthBossLeapAttackState), typeof(FireBoss.FireBossHeelDropState) })
                    At(h, attack, "OnLanding", nameof(BeforeLanding));
            };
        }

        private static void At(Harmony h, System.Type attack, string moment, string before)
        {
            if (AccessTools.DeclaredMethod(attack, moment) is System.Reflection.MethodInfo method)
                h.Patch(method, prefix: new HarmonyMethod(typeof(LeapStrike), before), finalizer: new HarmonyMethod(typeof(LeapStrike), nameof(After)));
        }

        // The body moves a step after the clock, and the fall is noticed up to a step late: half a step in the middle.
        private static void BeforeStrike(Enemy.SkillState __instance, out Vector3? __state) =>
            __state = ToHostsPlace(__instance.parent, (leap, _) => leap.isFallingThreshold, 0.5f * Time.fixedDeltaTime, false);

        private static void BeforeLanding(Enemy.SkillState __instance, out Vector3? __state) =>
            __state = ThrowOf(__instance.parent) is ThrownItem { throwComplete: true }
                ? ToHostsPlace(__instance.parent, (_, __) => 1f, 0f, false)
                : ToHostsPlace(__instance.parent, (leap, copy) => LeapPlace.ShareAtEnd(Done(leap), copy.HostRanLonger, FlightSec(leap)), Time.fixedDeltaTime, true);

        // Returns where the body was, null = it was not moved.
        private static Vector3? ToHostsPlace(Enemy enemy, System.Func<ThrownItem, EnemyNetId, float> share, float bodyLateSec, bool cut)
        {
            if (!(EnemyStateSync.PuppetOf(enemy) is EnemyNetId copy) || !(ThrowOf(enemy) is ThrownItem leap)) return null;
            var shown = enemy.transform.position;
            var at = LeapPlace.At(Start(leap), Goal(leap), share(leap, copy), bodyLateSec, FlightSec(leap), EnemyStateSync.ToldPlace(copy), cut);
            enemy.transform.position = new Vector3(at.x, at.y, shown.z);
            return shown;
        }

        /// <summary>
        /// Guest: the host's lay where the copy set off, so its body goes back there. The game would let it fly on to a goal that the host's never had.
        /// </summary>
        internal static bool StaysAtItsStart(ThrownItem leap, Vector2 place)
        {
            if (!LeapPlace.HadNotSetOff(Start(leap), place)) return false;
            Goal(leap) = place;
            return true;
        }

        internal static bool IsInTheAir(Entity entity) => entity.GetComponent<ThrownItem>() is ThrownItem { throwInitiated: true, throwComplete: false };

        /// <summary>Guest: where the leap has the body by now. The body of a copy goes by the host's places (EnemySync, LeapPrefix), so the game does not work this out for it.</summary>
        internal static Vector2 PlaceOf(ThrownItem leap) => Vector2.Lerp(Start(leap), Goal(leap), AxeLanding.Share(leap));

        // All of them take it that way.
        private static ThrownItem? ThrowOf(Enemy enemy) => enemy.GetComponent<ThrownItem>();

        // One of them can call the other's: each puts back what it found.
        private static void After(Enemy.SkillState __instance, Vector3? __state)
        {
            if (__state != null) __instance.parent.transform.position = __state.Value;
        }
    }
}

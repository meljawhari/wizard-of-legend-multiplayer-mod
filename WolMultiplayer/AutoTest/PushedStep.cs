#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps pushed-* of helpers, on both screens: from where the minions of a wizard strike. On the host each is carried aside right before the update in which it does, as by the lance of a frost
    // lancer: until package CHAOSCHARGE2 that was in the middle of it, and the splash of a water minion stayed behind on the host alone (helpers-4 2026-12-29_19-30-09, 96.2 s). A guest's copy winds up by its own clock and follows a little later. Those of water and lightning
    // are ahead here, so they have to wait for the host's word: without MinionStrikes.MayGo (true) they strike 3 units beside. A fire minion strikes as its attack begins.
    // For cut-short-*: nothing is carried, and the host ends the wind minions in the step in which the last spin begins, before its next Update. The end hides no spin from a guest.
    // Without the row of WindMinionAttackState in AttackBeats.InFixedUpdate the guest has one spin fewer.
    // Without MinionStrikes.WindMayGo pushed-UseWindMinion-* fails: the spin begins where the guest's copy stands.
    internal static class PushedStep
    {
        internal const int Least = 2;
        private const float Near = 0.3f;
        private static readonly Vector2 Aside = new Vector2(0f, 3f);
        private static readonly List<Vector2> _from = new List<Vector2>();
        private const float AheadSec = 0.1f; // more than a guest's copy begins its attack later
        private static bool _on, _patched;

        /// <summary>Host: for the step cut-short.</summary>
        internal static bool CutsShort;

        internal static int Count => _from.Count;

        internal static void Arm(bool on)
        {
            _from.Clear();
            _on = on;
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.pushed");
            void Before(Type state, string prefix) => harmony.Patch(AccessTools.DeclaredMethod(state, "Update"),
                prefix: new HarmonyMethod(typeof(PushedStep), prefix) { priority = Priority.First });
            void After(Type state, string method, string postfix) => harmony.Patch(AccessTools.DeclaredMethod(state, method),
                postfix: new HarmonyMethod(typeof(PushedStep), postfix) { priority = Priority.Last });
            Before(typeof(LightningMinion.LightningMinionAttackState), nameof(BoltIsCarried));
            Before(typeof(WaterMinion.WaterMinionAttackState), nameof(WaterIsCarried));
            Before(typeof(FireMinion.FireMinionAttackState), nameof(FireIsCarried));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindMinion.WindMinionAttackState), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(PushedStep), nameof(SpinIsCarried)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(PushedStep), nameof(SpinBegins)));
            After(typeof(LightningMinion.LightningMinionAttackState), "FireLightningStream", nameof(BoltBegins));
            After(typeof(WaterMinion.WaterMinionAttackState), "ShootProjectiles", nameof(WaterBegins));
            After(typeof(FireMinion.FireMinionAttackState), "FireProjectile", nameof(FireBegins));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningMinion.LightningMinionAttackState), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(PushedStep), nameof(BoltHasCome)), postfix: new HarmonyMethod(typeof(PushedStep), nameof(BoltIsAhead)));
            After(typeof(WaterMinion.WaterMinionAttackState), "OnEnter", nameof(WaterIsAhead));
        }

        private static readonly AccessTools.FieldRef<LightningMinion, float> BoltWindsUp = AccessTools.FieldRefAccess<LightningMinion, float>("atkWindTime");
        private static readonly AccessTools.FieldRef<WaterMinion, float> WaterWindsUp = AccessTools.FieldRefAccess<WaterMinion, float>("atkWindTime");

        // It winds up as soon as it has walked up to its target.
        private static void BoltHasCome(bool ___moveCompleted, out bool __state) => __state = ___moveCompleted;

        private static void BoltIsAhead(LightningMinion ___parent, bool ___moveCompleted, bool __state, ref int ___delayStopwatchID)
        {
            if (___moveCompleted && !__state) IsAhead(___parent, BoltWindsUp(___parent), ref ___delayStopwatchID);
        }

        private static void WaterIsAhead(WaterMinion ___parent, ref int ___delayStopwatchID) => IsAhead(___parent, WaterWindsUp(___parent), ref ___delayStopwatchID);

        private static void IsAhead(BasicMinion minion, float windsUpSec, ref int clock)
        {
            if (!_on || NetManager.IsHost || minion.isEnemy) return;
            Diagnostics.SyncRecorder.StepApart("the guest's minion winds up faster");
            ChaosStopwatch.Stop(clock);
            clock = ChaosStopwatch.Begin(Mathf.Max(0f, windsUpSec - AheadSec), false, 0f, 0, 0);
        }

        private static void BoltIsCarried(LightningMinion.LightningMinionAttackState __instance, LightningMinion ___parent) => IsCarried(___parent, MinionStrikes.IsDue(__instance, ___parent));
        private static void WaterIsCarried(WaterMinion.WaterMinionAttackState __instance, WaterMinion ___parent) => IsCarried(___parent, MinionStrikes.IsDue(__instance, ___parent));
        private static void FireIsCarried(FireMinion ___parent, bool ___attackCompleted) => IsCarried(___parent, !___attackCompleted);

        private static void IsCarried(BasicMinion minion, bool strikesNow)
        {
            if (!strikesNow || !_on || !NetManager.IsHost || minion.isEnemy) return;
            Diagnostics.SyncRecorder.StepApart("the minion is pushed aside as it strikes");
            BodyMoves.By(minion.transform, minion.rigidbody2D, Aside);
        }

        // A wind minion spins from where it stands, and what it shows there is no thing of its own: its own place counts, which MinionStrikes takes back only after this.
        private static void SpinIsCarried(WindMinion ___parent, bool ___windupComplete, int ___windupStopwatchID, out bool __state)
        {
            __state = ___windupComplete;
            if (!_on || CutsShort || !NetManager.IsHost || ___parent.isEnemy || ___windupComplete || !ChaosStopwatch.Check(___windupStopwatchID)) return;
            Diagnostics.SyncRecorder.StepApart("the minion is pushed aside as it strikes");
            BodyMoves.By(___parent.transform, ___parent.rigidbody2D, Aside);
        }

        private static void SpinBegins(WindMinion ___parent, bool ___windupComplete, bool __state)
        {
            if (!_on || ___parent.isEnemy || !___windupComplete || __state) return;
            _from.Add(___parent.transform.position);
            if (!CutsShort || !NetManager.IsHost || _from.Count < Least) return;
            // As a new cast does: all of that wizard's. Both of a cast can spin in one step. Only the second was ended then, and the first spun once more a second later, just as the step took the
            // guest's answer (helpers-1 2026-12-30_08-36-42, 35.62 s: 3 on the host, 2 on the guest, which had the third too, 4 ms after it was asked for the last time).
            foreach (var one in SceneThings.All<WindMinion>().Where(minion => !minion.isEnemy).ToList()) one.DestroyMinion();
        }

        private static void BoltBegins(BasicMinion ___parent, LightningStream ___currentLS) => Note(___parent, ___currentLS);
        private static void WaterBegins(BasicMinion ___parent, WaterMinionProjectile ___currentWP) => Note(___parent, ___currentWP);
        private static void FireBegins(BasicMinion ___parent, Projectile ___currentProj) => Note(___parent, ___currentProj);

        private static void Note(BasicMinion minion, Component made)
        {
            if (_on && !minion.isEnemy && made != null) _from.Add(made.transform.position);
        }

        internal static string Text() => string.Join(" ", _from.Select(at => at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        /// <summary>null, or what is wrong. Two minions can strike in one frame, so each is compared with the nearest.</summary>
        internal static string? Wrong(string guest)
        {
            var there = guest.Split(' ').Select(one => one.Split(',')).Where(one => one.Length == 2)
                .Select(one => new Vector2(float.Parse(one[0], CultureInfo.InvariantCulture), float.Parse(one[1], CultureInfo.InvariantCulture))).ToList();
            if (_from.Count < Least) return $"only {_from.Count} strikes on the host's screen";
            if (there.Count != _from.Count) return $"{_from.Count} strikes on the host's screen, {there.Count} on the guest's";
            float most = _from.Max(at => there.Min(one => Vector2.Distance(at, one)));
            return most <= Near ? null : $"up to {most:F2} units apart: {Text()} on the host, {guest} on the guest";
        }
    }
}
#endif

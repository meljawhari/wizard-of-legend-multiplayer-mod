using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game has 18 great meteors and hands them out in turn. The great storm of one wizard alone uses 19 within two seconds, and with two storms at once each is used again long before it is
    // down. A meteor that is handed out while it falls bursts at the new place, or not at all: whether that happens hangs on how many pictures a tenth of a second takes, so on one screen it
    // did and on the other not (wall-places 2026-12-29_19-06-18, 28.7 s: a burst 5 units aside on the guest; the host had 0.12 s to spare). On the host its damage was lost.
    // In a session the pool gets one more whenever the next one is still falling. The fire boss and the falling meteors of a random disaster use the same pool.
    [ModFeature]
    internal static class MeteorPool
    {
        private const string Name = "MeteorStrikePool";
        private const int Most = 150;          // four wizards at once need about 80
        private const float FallsAtMostSec = 5f; // one whose picture stands still would never be free
        private const float StrikesSec = 0.25f;  // after the burst: its damage

        private static readonly Dictionary<MeteorStrike, float> _busyUntil = new Dictionary<MeteorStrike, float>();
        private static readonly Type Pool = typeof(GenericPool<MeteorStrike>);
        private static FieldInfo Of(string name) => AccessTools.Field(Pool, name) ?? throw new MissingFieldException(Pool.Name, name);
        private static readonly FieldInfo Items = Of("items"), Last = Of("itemIndex"), Count = Of("itemCount"), Parent = Of("poolObj");

#if DEBUG
        internal static int Burst, Lost; // came down, and handed out again before that: for wall-places
#endif

        private static void Patch(Harmony h)
        {
            var transpiler = new HarmonyMethod(typeof(MeteorPool), nameof(TakesHere));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonMeteorStrikeState), "CreateMeteorStrike"), transpiler: transpiler);
            h.Patch(Steps(typeof(FireBoss.FireBossHeelDropState), "<MeteorRain>"), transpiler: transpiler);
            h.Patch(Steps(typeof(RandomDisasters), "<SpawnMeteor>"), transpiler: transpiler);
            h.Patch(AccessTools.DeclaredMethod(typeof(MeteorStrike), "Initialize"), postfix: new HarmonyMethod(typeof(MeteorPool), nameof(Falls)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MeteorStrike), "Explode"), postfix: new HarmonyMethod(typeof(MeteorPool), nameof(Bursts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MeteorStrike), "Reset"), postfix: new HarmonyMethod(typeof(MeteorPool), nameof(IsFree)));
            GoneThings.Sweep(_busyUntil, (meteor, _) => meteor == null);
        }

        private static MethodInfo Steps(Type of, string name) =>
            AccessTools.DeclaredMethod(of.GetNestedTypes(AccessTools.all).First(t => t.Name.StartsWith(name, StringComparison.Ordinal)), "MoveNext");

        private static void OnSessionEnd() => _busyUntil.Clear();

        private static IEnumerable<CodeInstruction> TakesHere(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            int takes = 0;
            foreach (var instruction in code)
            {
                if (instruction.operand is MethodInfo called && called.DeclaringType == typeof(PoolManager) && called.Name == "GetPoolItem" && called.IsGenericMethod
                    && called.GetGenericArguments()[0] == typeof(MeteorStrike) && called.GetParameters().Length == 0)
                {
                    instruction.operand = AccessTools.Method(typeof(MeteorPool), nameof(Next));
                    takes++;
                }
                yield return instruction;
            }
            if (takes == 0) throw new InvalidOperationException($"{original.DeclaringType!.Name}.{original.Name} takes no meteor");
        }

        private static MeteorStrike Next()
        {
            if (NetManager.SessionActive) MakeRoom();
            return PoolManager.GetPoolItem<MeteorStrike>();
        }

        private static bool IsBusy(MeteorStrike meteor) =>
            meteor != null && meteor.gameObject.activeInHierarchy && _busyUntil.TryGetValue(meteor, out float until) && Time.time < until;

        private static void MakeRoom()
        {
            var pool = PoolManager.pools.GetValue<GenericPool<MeteorStrike>>(Name);
            var items = (MeteorStrike[])Items.GetValue(pool);
            int last = (int)Last.GetValue(pool);
            if (items.Length >= Most || !IsBusy(items[PoolRoom.NextOf(last, items.Length)])) return;
            // As the pool makes its own: it wakes and puts itself away.
            var one = UnityEngine.Object.Instantiate(MeteorStrike.Prefab, new Vector3(-200f, 0f, 0f), Quaternion.identity, ((GameObject)Parent.GetValue(pool)).transform)
                .GetComponentInChildren<MeteorStrike>(true);
            Put(pool, PoolRoom.With(items, last, one));
            ThrottledLog.Info("meteor-pool", $"[MeteorPool] every meteor is still falling: {items.Length + 1} now");
        }

        private static void Put(GenericPool<MeteorStrike> pool, MeteorStrike[] items)
        {
            Items.SetValue(pool, items);
            Count.SetValue(pool, items.Length);
        }

        private static void Falls(MeteorStrike __instance)
        {
            if (!NetManager.SessionActive) return;
#if DEBUG
            if (_busyUntil.TryGetValue(__instance, out float until) && until - Time.time > StrikesSec) Lost++;
#endif
            _busyUntil[__instance] = Time.time + FallsAtMostSec;
        }

        private static void Bursts(MeteorStrike __instance)
        {
            if (!NetManager.SessionActive) return;
#if DEBUG
            Burst++;
#endif
            _busyUntil[__instance] = Time.time + StrikesSec;
        }

        private static void IsFree(MeteorStrike __instance) => _busyUntil.Remove(__instance);

#if DEBUG
        /// <summary>For wall-places: so few that every storm needs one that still falls, and not only one of six.</summary>
        internal static void LeaveOnly(int few)
        {
            var pool = PoolManager.pools.GetValue<GenericPool<MeteorStrike>>(Name);
            Last.SetValue(pool, 0);
            Put(pool, ((MeteorStrike[])Items.GetValue(pool)).Take(few).ToArray());
        }
#endif
    }
}

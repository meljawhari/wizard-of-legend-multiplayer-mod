using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Whether somebody evades a blow is a roll of the dice in Attack.ExecuteAttack, and one that is evaded touched nobody: the shot flies on. Each screen rolled for itself. So a guest's
    // own Thunder Orb burst at a wizard with a chance of 10 %, and the host's flew through him and burst behind (soak-versus-4p 2026-12-30_15-26-47, 277.6, 1161.4 and 1344.9 s).
    // Now the number that the game compares with the target's chance is the same on every screen: it hangs on the blow, on its target, and on how often that blow has struck there
    // (EvadeRolls). The chance itself stays the game's, with all relics. What a blow does is the host's word as before, and so is the "evade" over the target (EvadePushSync).
    //
    // The blow is known by what every screen has: the number of the shot or thing that strikes (AttackDice), else that of the cast, for an enemy its id and the number of its state.
    // Without any of them the game's own number counts.
    // Not the second roll there, whether the blow is critical: the touch counts before it, and how heavy a blow is comes with the host's number (HitNumbers), as does the "evade" of a relic
    // that evades critical blows alone.
    //
    // So a guest need not wait for the host to say whether somebody was hit: a strike that the shared number let through shows at once (Decided). Before, every hit on an enemy or a
    // wizard that may evade showed about 0.17 s late there: the word's way, and the time that HitLooks holds one back for a copy still to come. It still waits where this screen's
    // own dice counted, and at somebody who evades critical blows alone.
    [ModFeature]
    internal static class EvadeDice
    {
        private static readonly AccessTools.FieldRef<Attack, Health> TargetOf = AccessTools.FieldRefAccess<Attack, Health>("targetHealth");
        private static readonly AccessTools.FieldRef<Attack, AttackInfo> InfoOf = AccessTools.FieldRefAccess<Attack, AttackInfo>("onHitAtkInfo");
        private static readonly EvadeRolls _rolls = new EvadeRolls();

        // The strike that goes on right now and that the shared number let through. The game makes a new AttackInfo for each and hands the same one to Health.TakeDamage.
        private static AttackInfo? _decided;

        /// <summary>Guest: the host's dice said the same of this very strike, so whether it hits is known here.</summary>
        internal static bool Decided(AttackInfo? strike, Health target) => strike != null && ReferenceEquals(strike, _decided) && !target.evadeCrit;

#if DEBUG
        /// <summary>For evade-dice: what this screen's own dice say of everybody who may evade. Where the shared number counts, it changes nothing.</summary>
        internal static float? OwnDice;
#endif

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Attack), "ExecuteAttack"), prefix: new HarmonyMethod(typeof(EvadeDice), nameof(StrikeBegins)),
                finalizer: new HarmonyMethod(typeof(EvadeDice), nameof(StrikeEnds)), transpiler: new HarmonyMethod(typeof(EvadeDice), nameof(SharedNumbers)));

        // One strike can set off another within it: the burst of an orb.
        private static void StrikeBegins(out AttackInfo? __state)
        {
            __state = _decided;
            if (NetManager.IsConnected) _decided = null;
        }

        private static void StrikeEnds(AttackInfo? __state)
        {
            if (NetManager.IsConnected) _decided = __state;
        }

        private static void OnSceneLoaded(string scene) => _rolls.Forget();
        private static void OnSessionEnd()
        {
            _rolls.Forget();
            _decided = null;
#if DEBUG
            OwnDice = null;
#endif
        }

        private static IEnumerable<CodeInstruction> SharedNumbers(IEnumerable<CodeInstruction> code)
        {
            var value = AccessTools.PropertyGetter(typeof(Random), "value");
            bool found = false;
            foreach (var line in code)
            {
                yield return line;
                if (found || !line.Calls(value)) continue; // the first of the two
                found = true;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EvadeDice), nameof(Number)));
            }
            if (!found) throw new InvalidOperationException("Attack.ExecuteAttack rolls no dice");
        }

        // The game's own number comes in, so its generator goes on as ever.
        private static float Number(float own, Attack attack)
        {
            var target = TargetOf(attack);
            if (target.evadeStat.CurrentValue <= 0f) return own;
#if DEBUG
            if (OwnDice.HasValue) own = OwnDice.Value;
#endif
            if (!NetManager.SessionActive || target.entityScript == null) return own;
            int blow = BlowOf(attack, InfoOf(attack));
            if (blow == 0)
            {
                ThrottledLog.Info("evade-dice", $"[EvadeDice] {InfoOf(attack).skillID} has no number: own dice decide whether {target.name} evades");
                return own;
            }
            _decided = InfoOf(attack);
            return _rolls.Next(blow, AttackDice.NumberOf(target.entityScript.gameObject));
        }

        private static int BlowOf(Attack attack, AttackInfo info)
        {
            for (var at = attack.transform; at != null; at = at.parent)
                foreach (var part in at.GetComponents<MonoBehaviour>())
                {
                    if (part == null || part is Entity) continue;
                    int seed = AttackDice.SeedOf(part);
                    if (seed != 0) return seed;
                }
            var by = info.entity;
            if (by is Player wizard)
            {
                var cast = wizard.assignedSkills.FirstOrDefault(s => s != null && s.skillID == info.skillID) ?? wizard.fsm.currentState as Player.SkillState;
                return cast != null ? AttackDice.SeedOfCast(cast) : 0;
            }
            return by != null && by.fsm != null && EnemyStateSync.StateNumber(by.fsm, out int id, out byte seq) ? AttackRolls.OfEnemy(id, seq, info.skillID ?? "").Seed : 0;
        }
    }
}

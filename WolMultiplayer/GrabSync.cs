using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Attacks that drag, carry, hold or move whom they touch write directly into the other's body, and
    // every screen decided by itself whom they touch. For wizards only the host's writes count now: a
    // guest leaves them out, and while they go on the host marks the wizard as held in PlayerState. The
    // guest it belongs to then follows the host's position (OwnActionPrediction.Follow); all other
    // screens do that for this wizard anyway, and so do guests for enemies.
    // There is no message for the end. A wizard is held while something moves it, so it is free again
    // when the attack ends, its owner dies or a player leaves.
    // Not here: hits with their knockback, freeze and root (WizardHitSync), the push of dragon breath and
    // tornado kick (EvadePushSync), and gravity fields, in which the wizard can still
    // walk (predicted like walking); the speed that they leave is the host's (PullEnds).
    [ModFeature]
    internal static class GrabSync
    {
        // Every method of the game that moves somebody else's body. Those that also move something of
        // their own are fine: only wizards are looked at, and none of these moves its own.
        private static readonly string[] Movers =
        {
            "IceLance:Update", "IceLance:HandleWallCollision", "IceLance:ResetProjectile",
            "VacuumShot:FixedUpdate", "WindLance:Update", "BlazingComboProjectile:FixedUpdate",
            "MortalCoilProjectile:Update", "VoidShift:OnTargetHit", "VineTrap:MoveRootedEntity",
            "TornadoKick:LateUpdate", "GraspingEarth:ApplyAtkInfo", "GraspingEarth:Reset", "GraspingEarth:LateUpdate",
            "Player+WaterDash:FixedUpdate", "Player+UseBlazingBlitz:MoveTargetEntity",
            "Player+UseHeroicLeap:MoveTargetEntity", "Player+UseHeroicLeap:FinalHitEnemy", "Player+UseHeroicLeap:OnExit"
        };

        // Game time after the last write. Long enough that a single one is not lost with a packet.
        private const float HoldSec = 0.1f;
        private const float LogEverySec = 1f;
        private const float RestSpeed = 0.5f;

        private static readonly float[] _heldUntil = new float[NetManager.MaxSlots]; // game time
        private static readonly float[] _nextLog = new float[NetManager.MaxSlots];   // unscaled time

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            Pump.Add(299, "held wizards", () => HoldUntilAtRest()); // "player stream" is 300

        // Host: let go while still stunned, the wizard glides on. Its player cannot act yet, and on the
        // own screen there is nothing that would move it, so it follows until it is at rest.
        private static void HoldUntilAtRest()
        {
            var wizards = GameController.playerScripts;
            if (!NetManager.IsConnected || !NetManager.IsHost || wizards == null) return;
            for (int slot = 0; slot < wizards.Length; slot++)
            {
                var wizard = wizards[slot];
                if (!IsHeld(slot) || wizard == null || !PlayerStateSync.IsStunned(wizard)) continue;
                var body = wizard.GetComponent<Rigidbody2D>();
                if (body != null && body.velocity.magnitude > RestSpeed) _heldUntil[slot] = Time.time + HoldSec;
            }
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (string mover in Movers)
            {
                string one = mover;
                yield return () => PatchMover(h, one);
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(VacuumShot), nameof(VacuumShot.FixedUpdate)), prefix: new HarmonyMethod(typeof(GrabSync), nameof(HoldsOn)));
        }

        private static void PatchMover(Harmony h, string mover)
        {
            string[] name = mover.Split(':');
            // Not TypeByName: it looks through every type there is, each time.
            var type = typeof(Player).Assembly.GetType(name[0]);
            var method = type == null ? null : AccessTools.DeclaredMethod(type, name[1]);
            if (method == null) throw new MissingMethodException(name[0], name[1]);
            h.Patch(method, transpiler: new HarmonyMethod(typeof(GrabSync), nameof(AskFirst)));
        }

        // Whom a vacuum shot pulls follows the host here, a little behind the shot. More than 2 units behind he counted as lost, and at the
        // wall the shot burst like one that has met nobody (spells-air 2026-12-27_21-52-33, 370.4 s). It decides nothing else on a guest.
        private const float PullsFrom = 2f; // the game's inRangeDist, the same for all
        private static void HoldsOn(float ___moveSpeedUpperBound, ref float ___inRangeDist) =>
            ___inRangeDist = IsGuest ? GrabFollow.Reach(PullsFrom, ___moveSpeedUpperBound, NetManager.LastRttMs) : PullsFrom;

        private static void OnSessionEnd()
        {
            Array.Clear(_heldUntil, 0, _heldUntil.Length);
            Array.Clear(_nextLog, 0, _nextLog.Length);
        }

        /// <summary>Host: something moves or holds this wizard right now.</summary>
        internal static bool IsHeld(int slot) => slot < _heldUntil.Length && Time.time < _heldUntil[slot];

        private static IEnumerable<CodeInstruction> AskFirst(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var own = new Dictionary<MethodInfo, string>
            {
                { AccessTools.PropertySetter(typeof(Rigidbody2D), "velocity"), nameof(SetVelocity) },
                { AccessTools.Method(typeof(Rigidbody2D), "MovePosition"), nameof(MovePosition) },
                { AccessTools.PropertySetter(typeof(Transform), "position"), nameof(SetPosition) },
                { AccessTools.Method(typeof(RootDotEffect), nameof(RootDotEffect.ToggleMovementMods)), nameof(ToggleMovement) }
            };
            var code = new List<CodeInstruction>();
            int changed = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo called && own.TryGetValue(called, out string replacement))
                {
                    var by = new CodeInstruction(OpCodes.Ldstr, original.DeclaringType.Name);
                    by.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    code.Add(by);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(GrabSync), replacement);
                    changed++;
                }
                code.Add(instruction);
            }
            if (changed == 0) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} moves nobody");
            return code;
        }

        private static void SetVelocity(Rigidbody2D body, Vector2 velocity, string by)
        {
            if (Allowed(body.GetComponent<Player>(), by)) body.velocity = velocity;
        }

        private static void MovePosition(Rigidbody2D body, Vector2 position, string by)
        {
            if (Allowed(body.GetComponent<Player>(), by)) body.MovePosition(position);
        }

        private static void SetPosition(Transform moved, Vector3 position, string by)
        {
            if (Allowed(moved.GetComponent<Player>(), by)) moved.position = position;
        }

        // Grasping earth: the target cannot walk or be pushed away. The hold itself is a SetPosition.
        private static void ToggleMovement(Entity target, bool on, bool movement, bool knockback, string id, string by)
        {
            if (!IsGuest || !(target is Player)) RootDotEffect.ToggleMovementMods(target, on, movement, knockback, id);
        }

#if DEBUG
        internal static int RefusedHere; // for grabs: how often something would have moved a wizard on a guest
#endif

        private static bool Allowed(Player? wizard, string by)
        {
            if (wizard == null) return true;
#if DEBUG
            if (IsGuest) RefusedHere++;
#endif
            if (IsGuest) return false;
            int slot = wizard.playerID;
            if (!NetManager.IsHost || slot < 0 || slot >= _heldUntil.Length) return true;
            if (!IsHeld(slot) && Time.unscaledTime >= _nextLog[slot])
            {
                _nextLog[slot] = Time.unscaledTime + LogEverySec;
                Plugin.Log.LogInfo($"[Grab] P{slot + 1} is moved or held by {by}");
            }
            _heldUntil[slot] = Time.time + HoldSec;
            return true;
        }
    }
}

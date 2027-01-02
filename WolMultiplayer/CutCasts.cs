using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A signature or a dash cuts a cast short. Pressed just after a fireball had gone off on the player's own screen, it came to the host's wizard a frame
    // before the host's fireball did, so that one never went off: its player saw it hit for 50, and nothing was hurt
    // (moments 2026-12-28_12-33-32, 631.4 s). Now the press says that the cast before it had done its work (InputState.Casts, as for the shots of a volley, see
    // VolleyShots), and another screen whose wizard is still in that cast lets it do so at once. The press waits one frame for it.
    // The other way round: an Ion Spike had a frame left when its player's signature cut it, 68 ms after it began. The host's wizard was cut after 81 ms and had
    // struck after 65, for real, and no other screen showed it (moments-random 2026-12-29_16-41-53, 193.3 s). What the host has done cannot be taken back, so a
    // cast that is about to strike does so on the player's own screen before it is cut, and the press says it. So does a swing of a basic arcana, and one that was held and
    // let go: it goes off a frame after the button is up.
    // Flame Punch, Earth Rebound and Vine Jump wait for their picture in an Update of their own, which does not call the common one, and Flame Swirl goes by a clock that is due in
    // its first Update: only a signature pressed in the frame after it comes before that. They count too (tools/PatchCheck/OwnUpdates.cs fails for one that is forgotten).
    [ModFeature]
    internal static class CutCasts
    {
        private static int _cutFrame = -1; // of the own wizard
        private static bool _cutActed;

        private static readonly EarlyWork _early = new EarlyWork();
        private static Player.SkillState? _waited; // the own cast that the game has asked whether its picture is far enough

        // What each has made says whether it has struck: the game says skillExecuted of the last two only when the rock or the vine has done its part, and of a Flame Punch after its last blow.
        private static readonly Dictionary<Type, FieldInfo> OwnUpdates = new Dictionary<Type, FieldInfo>
        {
            { typeof(Player.UseFlamePunch), Made(typeof(Player.UseFlamePunch), "hitCounter") },
            { typeof(Player.UseEarthRebound), Made(typeof(Player.UseEarthRebound), "comboCounter") },
            { typeof(Player.UseVineJump), Made(typeof(Player.UseVineJump), "atkStarted") },
        };

        private static FieldInfo Made(Type state, string field) => AccessTools.Field(state, field) ?? throw new MissingFieldException(state.Name, field);

        private static bool HasActed(Player.SkillState cast) =>
            SwingWays.HasActed(cast) || OwnUpdates.TryGetValue(cast.GetType(), out var made) && Convert.ToInt32(made.GetValue(cast)) > 0;

        private static void Patch(Harmony h)
        {
            foreach (var kind in OwnUpdates.Keys)
                h.Patch(AccessTools.DeclaredMethod(kind, "Update"), prefix: new HarmonyMethod(typeof(CutCasts), nameof(MayWait)), postfix: new HarmonyMethod(typeof(CutCasts), nameof(Waits)));
            // First: what the cast does here still counts as a step of it, which the press names (StepShots.Ends closes the count).
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "OnExit"), prefix: new HarmonyMethod(typeof(CutCasts), nameof(Ends)) { priority = Priority.First });
            foreach (var kind in new[] { typeof(Player.SkillState), typeof(Player.MeleeAttackState), typeof(Player.NegMeleeState) }) // a swing does not come through the first
                h.Patch(AccessTools.DeclaredMethod(kind, "Update"), postfix: new HarmonyMethod(typeof(CutCasts), nameof(Waits)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "BaseOnEnter"), postfix: new HarmonyMethod(typeof(CutCasts), nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "Update"), prefix: new HarmonyMethod(typeof(CutCasts), nameof(MayWait)));
            // 23 arcana ask in ExecuteSkill whether the player wants to dash out (SkillState.CancelToDash), and here the player does.
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "TransitionToSkill"), prefix: new HarmonyMethod(typeof(CutCasts), nameof(MayLeave)));
        }

        private static void OnSessionEnd()
        {
            _cutFrame = -1;
            _waited = null;
            System.Array.Clear(_begunIn, 0, _begunIn.Length);
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_waited != null && _waited.parent == null) _waited = null;
        }

        /// <summary>The own cast is being cut now, and what it was about to do is done before that. Nobody shall hear that it went on.</summary>
        internal static bool IsCutting => _early.Runs;

        private static bool Counts(Player.SkillState cast) => !(cast is Player.ProjectileChainAttackState) && !(cast is Player.BaseDashState);

        private static void Ends(Player.SkillState __instance)
        {
            if (_early.Runs || !NetManager.SessionActive || __instance.parent == null || __instance.parent.playerID != NetManager.OwnSlot || !Counts(__instance)) return;
            if (IsAboutToStrike(__instance))
            {
                _waited = null;
                _early.Do(() => Strike(__instance));
                ThrottledLog.Info("cut-early", $"[InputRelay] own {__instance.skillID} was about to do its work when the next cast cut it: done before that");
            }
            _waited = null;
            _cutFrame = Time.frameCount;
            _cutActed = HasActed(__instance);
        }

        private static bool MayLeave(Player __instance, ref bool __result)
        {
            if (!_early.Runs || __instance.playerID != NetManager.OwnSlot) return true;
            __result = false;
            return false;
        }

        private static void Waits(Player.SkillState __instance)
        {
            if (NetManager.IsConnected && __instance.parent != null && __instance.parent.playerID == NetManager.OwnSlot) _waited = __instance;
        }

        private static readonly int[] _begunIn = new int[NetManager.MaxSlots]; // the frame

        // Whether a cast has done its work is asked of the game's own word for it (skillExecuted), and that is taken back as the next one begins, but by SkillState.OnEnter, which these three do not
        // call. From the second one of a wizard on they had "acted" from their first picture, and a Flame Swirl that was cut in it was made up for on no screen.
        // tools/PatchCheck (SaidBefore.cs) finds them in the game's code.
        private static bool KeepsItsWord(Player.SkillState cast) => cast is Player.UseFlameSwirl || cast is Player.TeleStrikeState || cast is Player.UsePentaVortex;

        private static void Begins(Player.SkillState __instance)
        {
            if (KeepsItsWord(__instance)) __instance.skillExecuted = false;
            if (!NetManager.SessionActive) return; // nobody asks for it alone, and it would lie there as the next session begins
            int slot = __instance.parent != null ? __instance.parent.playerID : -1;
            if (slot >= 0 && slot < _begunIn.Length) _begunIn[slot] = Time.frameCount;
        }

        // As a swing of a basic arcana (SwingWays.IsOverdue): the host's game had stood still for 0.6 s, and a guest's twister was due in that time. The next blow came before it, and
        // what the guest had seen it hit was for nothing (soak-versus-4p 2026-12-29_22-02-09, 1017.0 s). A volley has a clock of its own, and what is held waits for its button.
        // In the frame in which it began the animator still has the picture before.
        private static bool MayWait(Player.SkillState __instance)
        {
            if (!NetManager.SessionActive || Time.deltaTime <= ChargeRule.LongFrameSec || HasActed(__instance) || __instance.isHoldSkill || !Counts(__instance)) return true;
            var wizard = __instance.parent;
            int slot = wizard != null ? wizard.playerID : -1;
            if (slot < 0 || slot >= _begunIn.Length || slot == NetManager.OwnSlot || _begunIn[slot] == Time.frameCount) return true;
            var picture = wizard!.anim.GetCurrentAnimatorStateInfo(0);
            if (!ChargeRule.IsOverdue(picture.normalizedTime, __instance.animExecTime, picture.length, wizard.anim.speed, Time.deltaTime)) return true;
            __instance.ExecuteSkill();
            return false; // it ends in the next frame at the earliest, as always
        }

        private static void Strike(Player.SkillState cast)
        {
            if (cast is Player.MeleeAttackState swing) SwingWays.StrikeNow(swing);
            else if (cast is Player.UseFlameSwirl swirl) LateStrikes.FirstSwirl(swirl);
            else cast.ExecuteSkill();
        }

        // Only a cast that waits for its picture alone or was let go (the game's own Update), and only if the next cast cuts it: a blow or a fall is the host's to say.
        // In the frame in which it begins the animator still has the picture before.
        private static bool IsAboutToStrike(Player.SkillState cast)
        {
            if (HasActed(cast) || !(cast.fsm.nextState is Player.SkillState)) return false;
            if (cast is Player.UseFlameSwirl) return true; // due since it began
            if (!ReferenceEquals(_waited, cast)) return false;
            bool swings = cast is Player.MeleeAttackState, held = swings ? cast is Player.NegMeleeState charged && !charged.useBaseMAS : cast.isHoldSkill;
            if (held && !cast.holdReleased) return false; // still in the hand
            if (held && !swings) return true;             // its picture has nothing to say any more
            var anim = cast.parent.anim;
            var picture = anim.GetCurrentAnimatorStateInfo(0);
            return VolleyCount.IsAboutTo(picture.normalizedTime, cast.animExecTime, picture.length, anim.speed);
        }

        private static Player.SkillState? RunningOf(int slot)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot >= 0 && slot < players.Length ? players[slot] : null;
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && Counts(cast) ? cast : null;
        }

        /// <summary>Own wizard: the cast that the press of this frame has cut short had done its work.</summary>
        internal static bool HadActed() => _cutFrame == Time.frameCount && _cutActed;

        /// <summary>The cast of another player's wizard that has still to do its work here, null = none. Of a held basic arcana only the swing that its player's
        /// own screen has named: it may be one ahead there.</summary>
        internal static Player.SkillState? Owes(int slot) =>
            slot != NetManager.OwnSlot && RunningOf(slot) is Player.SkillState cast && !HasActed(cast)
            && (!(cast is Player.MeleeAttackState swing) || SwingWays.IsNewest(slot, swing)) ? cast : null;

        internal static void ActNow(int slot)
        {
            if (!(Owes(slot) is Player.SkillState cast)) return;
            FinishCopy(cast);
            ThrottledLog.Info("cut-owed", $"[InputRelay] slot {slot}: {cast.skillID} had done its work on its player's own screen before the next cast; " + (HasActed(cast) ? "done here too" : "could not be made to do it here"));
        }

        // Shield Charge and four others (LateStrikes.MakeReady) come to their strike in several calls of ExecuteSkill, each when the clock or the picture of the one before is over. One call more only began the last clock of a Shield Charge, and the signature
        // that waited for it cut the shield: no other screen had the burst that struck on the host (moments-3 2027-01-01_21-45-25, 224.7 s). The news of a blow had it right (WizardHitSync.DoItsWork).
        // Not for those in OwnUpdates: they count as having acted from their first step on, and that one is all that the press says. tools/PatchCheck/InOneCall.cs finds others that need more than one call.
        private static void FinishCopy(Player.SkillState cast)
        {
            bool isBroughtThere = !(cast is Player.MeleeAttackState) && !OwnUpdates.ContainsKey(cast.GetType());
#if DEBUG
            LateStrikes.Owing = isBroughtThere; // landing-cut holds the copy until then
#endif
            if (isBroughtThere) LateStrikes.MakeReady(cast);
            if (!HasActed(cast)) Strike(cast);
#if DEBUG
            LateStrikes.Owing = false;
#endif
        }
    }
}

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the slow motion of a signature that the host did not allow ends at the host's word (it went on for up to 0.87 s).
    // Every screen: a slow motion that begins while another one runs is a whole one. The game sets its clock anew and leaves the coroutines of the first at work: two of them
    // counted the same time down. Two signatures 34 ms apart slowed the host for 0.71 s and the guest for 0.98 s, one alone does for 0.88 s, and the guest's lunge
    // came 0.25 s later to a knight that the host's had already pushed on (spells-water 2026-12-29_03-33-29, 170.9 s).
    [ModFeature]
    internal static class SignatureSlowMo
    {
        private static readonly FreezeOwner _owner = new FreezeOwner();
        private static int _casting = -1; // the wizard whose signature is being set off
        private static bool _inFreeze;
        private static FieldInfo _pc = null!;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "HandleOverdrive"),
                prefix: Own(nameof(SignatureBegins)), finalizer: Own(nameof(SignatureEnds)));
            var freeze = AccessTools.Inner(typeof(TimeScaleController), "<FreezeEaseOut>c__Iterator1")
                ?? throw new MissingMethodException("TimeScaleController", "FreezeEaseOut");
            _pc = AccessTools.Field(freeze, "$PC");
            h.Patch(AccessTools.DeclaredMethod(freeze, "MoveNext"), prefix: Own(nameof(FreezeSteps)), finalizer: Own(nameof(FreezeStepped)));
            h.Patch(AccessTools.DeclaredMethod(typeof(TimeScaleController), "StandardFreezeIntoEaseOutTimeScale"), prefix: Own(nameof(FreezeBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(TimeScaleController), "SetTimeScaleDelayOverRealTime"), prefix: Own(nameof(SlowMotionSet)));
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SignatureSlowMo), name);

        private static void SignatureBegins(Player __instance) => _casting = __instance.playerID;
        private static void SignatureEnds() => _casting = -1;

        // What it runs are only the freeze and the delay. The game's next line sets the clock back.
        private static void FreezeBegins()
        {
            if (!NetManager.IsConnected) return;
            WizardFlights.SignatureBegins(_casting);
            var controller = Instance.GetValue(null) as TimeScaleController;
            if (controller != null) controller.StopAllCoroutines();
        }

        // The first step runs inside the call that starts it.
        private static void FreezeSteps(object __instance)
        {
            _inFreeze = true;
            if (!NetManager.IsConnected || NetManager.IsHost || (int)_pc.GetValue(__instance) != 0) return;
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && _casting >= 0 && _casting < wizards.Length ? wizards[_casting] : null;
            var signature = wizard != null ? wizard.GetSignatureSkill() : null;
            int skill = signature == null ? -1 : Array.IndexOf(wizard!.assignedSkills, signature);
            if (skill < 0 || skill >= InputState.Skills) _owner.Other();
            else _owner.Began(_casting, skill, AttackDice.LastPress(_casting, skill), Time.unscaledTime);
        }

        private static void FreezeStepped() => _inFreeze = false;

        private static void SlowMotionSet()
        {
            if (!_inFreeze) _owner.Other();
        }

        /// <summary>Guest: the host's wizard met this press in a stun.</summary>
        internal static void Refused(int slot, int skill, ushort press)
        {
            if (!_owner.Refused(slot, skill, press, Time.unscaledTime)) return;
            var controller = Instance.GetValue(null) as TimeScaleController;
            if (controller == null) return;
            OwnActionPrediction.SeesSpentMeter(slot);
            controller.StopAllCoroutines(); // its own only: the freeze and the delay that it runs
            TimeScaleController.StopTimeScaleDelay();
            ThrottledLog.Info("refused-slow", $"[Shots] P{slot}: the slow motion of its refused signature ends.");
        }

        private static readonly FieldInfo Instance = AccessTools.Field(typeof(TimeScaleController), "instance");

        private static void OnSceneLoaded(string scene) => _owner.Other();
        private static void OnSessionEnd() => _owner.Other();
    }
}

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The air boss's vortex ends the dash of the wizard that touches it and turns into a tornado. Each screen decided
    // the touch by itself: a guest could see a tornado that the host did not have, or lose a dash that the host kept.
    // Now only the host's touch counts.
    // The host's word is often there before the guest's boss has wound up: he is a little behind, and a wizard who stands
    // close is caught in the first moment. The tornado then came without the vortex, and once it was over while the boss
    // still wound up, his state broke (attack-meets 2026-12-27_20-17-19_L0). So he first ends his wind-up, begins the
    // vortex as the host's did, and then it catches. A word about a vortex that has not begun here at all waits for it.
    // The word goes out twice more without waiting for an answer: lost twice on its own, it came 0.45 s late on one guest, whose boss went on spinning that long and
    // whose tornado ended that much later (fault-lossy-5 2026-12-29_20-02-05, 85.4 s). A second copy changes nothing: the vortex has turned already.
    [ModFeature]
    internal static class VortexSync
    {
        private static readonly Type Vortex = AccessTools.Inner(typeof(AirBoss), "AirBossVortexState");
        private static readonly MethodInfo Catch = AccessTools.DeclaredMethod(Vortex, "OnHit");
        private static readonly FieldInfo Fsm = AccessTools.Field(Vortex, "fsm"), Begun = AccessTools.Field(Vortex, "vortexStarted"),
            Turned = AccessTools.Field(Vortex, "tornadoStarted"), Windup = AccessTools.Field(typeof(Enemy.SkillState), "windupStopwatchID");
        private static readonly EarlyNews<VortexCatch> _waiting = new EarlyNews<VortexCatch>();
        private static readonly RepeatedNews _again = new RepeatedNews(new[] { 0.03f, 0.1f }); // host
        private static bool _applying;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.VortexCatch, (from, data) => Hear(data));
            Pump.Add(651, "vortex", () => // the news is delivered at 650
            {
                if (_waiting.Count > 0) _waiting.Show(Time.time, Show, Missed);
                if (NetManager.IsHost) _again.Repeat(Time.unscaledTime, message => NetManager.SendMsg(MsgType.VortexCatch, message, DeliveryMode.Unreliable));
            });
        }

        private static void Hear(byte[] data) => _waiting.Add(VortexCatchWire.Read(data), Time.time); // attack-meets loses a copy here

        private static void Patch(Harmony h)
        {
            h.Patch(Catch, prefix: new HarmonyMethod(typeof(VortexSync), nameof(Catches)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossIdleState), "OnExit"), prefix: new HarmonyMethod(typeof(VortexSync), nameof(RestIsOver)));
        }

        // Between two attacks the air boss holds a ball of air up, and it bursts as a blow ends his rest: where his picture holds it. The host's was struck 17 ms after
        // his attack had ended. On both guests the end and the blow came in one frame, the animator had not begun the picture of the rest yet, and the ball burst at
        // his feet, 3.25 units lower (playthrough-rush 2026-12-28_23-57-28, 317.9 s).
        private static void RestIsOver(AirBoss ___parent)
        {
            if (IsGuest && ___parent != null && ___parent.anim != null) ___parent.anim.Update(0f);
        }

        private static void OnSessionEnd()
        {
            _waiting.Clear();
            _again.Clear();
        }

        private static void OnSceneLoaded(string scene) // that of a boss who is gone
        {
            _waiting.Clear();
            _again.StopRepeating();
        }

        private static bool Catches(object __instance, Entity __0)
        {
            var wizard = __0 as Player;
            if (wizard == null || _applying) return true;
            if (IsGuest) return false;
            if (NetManager.SessionActive && NetManager.IsHost && !(bool)Turned.GetValue(__instance)
                && EnemyStateSync.StateNumber((FSM)Fsm.GetValue(__instance), out int id, out byte state))
            {
                NetManager.SendMsg(MsgType.VortexCatch, _again.Add(_ => VortexCatchWire.Write(new VortexCatch { Slot = (byte)wizard.playerID, Enemy = (ushort)id, State = state }), Time.unscaledTime));
#if DEBUG
                AutoTest.CoverageProbe.Hit("feature.VortexSync");
#endif
            }
            return true;
        }

        // The vortex that the word is about, while the boss here is in it.
        private static object? StateHere(VortexCatch word) =>
            EnemyStateSync.TryGetEnemy(word.Enemy, out var boss) && boss.fsm != null && Vortex.IsInstanceOfType(boss.fsm.currentState)
            && EnemyStateSync.StateNumber(boss.fsm, out _, out byte state) && state == word.State ? boss.fsm.currentState : null;

        private static bool Show(VortexCatch word)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && word.Slot < wizards.Length ? wizards[word.Slot] : null;
            var vortex = StateHere(word);
            if (vortex == null || wizard == null) return false;
            if ((bool)Turned.GetValue(vortex)) return true; // another copy of the word was here before
            if (VortexCatchWire.EndsWindupFirst((bool)Begun.GetValue(vortex)))
            {
                // His state goes on with the vortex in its next update, and this word comes after it.
                ChaosStopwatch.Stop((int)Windup.GetValue(vortex));
                return false;
            }
            _applying = true;
            try { Catch.Invoke(vortex, new object[] { wizard }); }
            finally { _applying = false; }
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.VortexSync");
#endif
            return true;
        }

        private static void Missed(VortexCatch word) =>
            ThrottledLog.Info("vortex", $"[Vortex] no vortex of enemy {word.Enemy} in state {word.State} here that could catch P{word.Slot}", burst: 5);
    }
}

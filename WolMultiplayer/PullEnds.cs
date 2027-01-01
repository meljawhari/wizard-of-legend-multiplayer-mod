using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A gravity field (the air boss's vortex, a Whirlwind, a gravity vortex) adds speed towards its middle in every physics step and
    // takes none back when it ends. In its middle the way of the last step is chance, another one on every screen: as the air boss died, the
    // speed that was left carried one wizard 2.1 units on its own screen and another one as far on the host's, stretched over a second by
    // the slow motion (playthrough-rush 2026-12-29_02-10-51, 321.9 s). So the speed that is left is the host's.
    // While the field pulls, every screen goes on by itself: a wizard can walk against it, as predicted as any other step.
    // Wire format: EvadePushWire, with Left.
    [ModFeature]
    internal static class PullEnds
    {
        private static readonly AccessTools.FieldRef<GravityEffector, List<Rigidbody2D>> Bodies =
            AccessTools.FieldRefAccess<GravityEffector, List<Rigidbody2D>>("rbList");
        private static readonly GravityEffector?[] _pulls = new GravityEffector?[NetManager.MaxSlots];
        private static readonly bool[] _pulled = new bool[NetManager.MaxSlots];
        private static readonly PullWord[] _words = new PullWord[NetManager.MaxSlots];

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            Pump.Add(652, "pull ends", LookForEnds); // the news is delivered at 650

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(GravityEffector), "FixedUpdate"), postfix: new HarmonyMethod(typeof(PullEnds), nameof(HasPulled)));

        private static void OnSessionEnd() => Forget();
        private static void OnSceneLoaded(string scene) => Forget();

        private static void Forget()
        {
            for (int slot = 0; slot < _pulls.Length; slot++)
            {
                _pulls[slot] = null;
                _pulled[slot] = false;
                _words[slot] = new PullWord();
            }
        }

        private static void HasPulled(GravityEffector __instance, List<Rigidbody2D> ___rbList)
        {
            if (!NetManager.IsConnected) return;
            foreach (var body in ___rbList)
            {
                var wizard = body != null ? body.GetComponent<Player>() : null;
                if (wizard == null || wizard.playerID < 0 || wizard.playerID >= _pulls.Length) continue;
                _pulls[wizard.playerID] = __instance;
                _pulled[wizard.playerID] = true;
            }
        }

        private static void LookForEnds()
        {
            var wizards = GameController.playerScripts;
            if (!NetManager.IsConnected || wizards == null) return;
            for (int slot = 0; slot < _pulls.Length && slot < wizards.Length; slot++)
            {
                if (!_pulled[slot]) continue;
                var wizard = wizards[slot];
                var field = _pulls[slot];
                if (field != null && field.isActiveAndEnabled && wizard != null && Bodies(field).Contains(wizard.rigidbody2D)) continue;
                _pulled[slot] = false;
                _pulls[slot] = null;
                if (wizard == null) continue;
                if (NetManager.IsHost)
                {
                    if (!Glides(wizard)) continue;
                    Vector2 left = wizard.rigidbody2D.velocity;
                    NetManager.SendMsg(MsgType.EvadePush, EvadePushWire.Write(new EvadePush { Left = true, Target = (byte)slot, X = left.x, Y = left.y }));
                    continue;
                }
                _words[slot].End(Time.unscaledTime, out float x, out float y);
                if (Glides(wizard)) GoesOn(wizard, new Vector2(x, y));
            }
        }

        /// <summary>Guest: what the host's wizard was left with.</summary>
        internal static void Heard(Player wizard, float x, float y)
        {
            int slot = wizard.playerID;
            if (_words[slot].Say(x, y, _pulled[slot], Time.unscaledTime) && Glides(wizard)) GoesOn(wizard, new Vector2(x, y));
        }

        // It has no speed of its own: walking, a dash and a cast that moves it set theirs, and one that is hit follows the host.
        private static bool Glides(Player wizard) =>
            wizard.rigidbody2D != null && wizard.fsm != null && wizard.fsm.currentStateName != "Run" && wizard.fsm.currentStateName != "Dead"
            && !(wizard.fsm.currentState is Player.SkillState skill && skill.isDash) && !PlayerStateSync.IsStunned(wizard) && !WizardFlights.Covers(wizard);

        private static void GoesOn(Player wizard, Vector2 speed)
        {
            bool own = wizard.playerID == NetManager.OwnSlot;
            // A friend's wizard that only stands is put where the host's is.
            if (!own && !(wizard.fsm.currentState is Player.SkillState)) speed = Vector2.zero;
            wizard.rigidbody2D.velocity = speed;
            if (own && speed != Vector2.zero) OwnActionPrediction.Pushed();
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.PullEnds");
#endif
        }
    }
}

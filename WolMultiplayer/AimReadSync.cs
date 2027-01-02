using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Two arcana of earth ask for the aim again in the middle of a cast: the second dash of an empowered Earth Drill, and every leap
    // of Earth Jump, which also asks how close the mouse pointer is. Each screen asked at its own moment. When the aim turned just
    // then, the guest drilled one way and the host the other (spells-earth 2026-12-28 04-01-00, 281 s), and a leap stayed on the
    // spot on one screen only (143.6 s). The host tells what its wizard took.
    [ModFeature]
    internal static class AimReadSync
    {
        private const float WordSec = 1f;        // a word that is older is of another cast
        private const float DrillLateSec = 1f;   // the own wizard is ahead of the word by a round trip
        private const float LeapLateSec = 0.15f; // a leap that has flown longer stays as it is
        private const float Turned = 10f;        // degrees: less is not to be seen

        private static AimMeeting[,] _meet = Fresh();

#if DEBUG
        internal static int Put; // times a guest's own reading was put right, for the logs
#endif

        private static AimMeeting[,] Fresh()
        {
            var all = new AimMeeting[NetManager.MaxSlots, 2];
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                for (int kind = 0; kind < 2; kind++) all[slot, kind] = new AimMeeting();
            return all;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.AimRead, (from, data) => Heard(AimReadWire.Read(data)));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthDrill), nameof(Player.UseEarthDrill.OnEnterVars)), postfix: new HarmonyMethod(typeof(AimReadSync), nameof(Drills)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseJumpState), nameof(Player.BaseJumpState.SetThrowValues)), postfix: new HarmonyMethod(typeof(AimReadSync), nameof(Leaps)));
        }

        private static void OnSessionEnd()
        {
            _meet = Fresh();
#if DEBUG
            Put = 0;
#endif
        }

        private static void OnSceneLoaded(string scene) => _meet = Fresh();

        // The second argument is false for the second dash only: the others take the aim of the press.
        private static void Drills(Player.UseEarthDrill __instance, bool __1)
        {
            int slot = SlotOf(__instance);
            if (slot < 0 || __1) return;
            if (NetManager.IsHost) Tell(slot, AimReadWire.Drill, 0, __instance.drillVector, 0f);
            else if (_meet[slot, AimReadWire.Drill].Comes(0, Time.unscaledTime, WordSec, out var word)) Turn(__instance, new Vector2(word.X, word.Y));
        }

        // Just before the leap reads where it goes and how far.
        private static void Leaps(Player.BaseJumpState __instance)
        {
            var jump = __instance as Player.UseEarthJump;
            int slot = jump == null ? -1 : SlotOf(jump);
            if (slot < 0) return;
            byte nth = (byte)jump!.jumpIndex;
            if (NetManager.IsHost) Tell(slot, AimReadWire.Jump, nth, jump!.inputVector, jump!.jumpRange);
            else if (_meet[slot, AimReadWire.Jump].Comes(nth, Time.unscaledTime, WordSec, out var word))
            {
                jump!.inputVector = new Vector2(word.X, word.Y);
                jump!.jumpRange = word.Reach;
                Face(jump!.parent, jump.inputVector); // before the leap's picture begins
            }
        }

        private static int SlotOf(Player.SkillState state)
        {
            if (!NetManager.IsConnected || state.parent == null) return -1;
            int slot = state.parent.playerID;
            return slot >= 0 && slot < NetManager.MaxSlots ? slot : -1;
        }

        private static void Tell(int slot, byte kind, byte nth, Vector2 way, float reach) =>
            NetManager.SendMsg(MsgType.AimRead, AimReadWire.Write(new AimRead { Slot = (byte)slot, Kind = kind, Nth = nth, X = way.x, Y = way.y, Reach = reach }));

        private static void Heard(AimRead word)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && word.Slot < wizards.Length ? wizards[word.Slot] : null;
            if (wizard == null) return;
            bool drill = word.Kind == AimReadWire.Drill;
            if (!_meet[word.Slot, word.Kind].Told(word, Time.unscaledTime, drill ? DrillLateSec : LeapLateSec)) return;
            var way = new Vector2(word.X, word.Y);
            if (drill)
            {
                if (wizard.fsm.currentState is Player.UseEarthDrill drilling) Turn(drilling, way);
            }
            else if (wizard.fsm.currentState is Player.UseEarthJump jump && jump.jumpIndex == word.Nth
                     && (Vector2.Angle(jump.inputVector, way) > Turned || Mathf.Abs(jump.jumpRange - word.Reach) > 0.1f))
            {
                jump.inputVector = way;
                jump.jumpRange = word.Reach;
                jump.parentThrow.ThrowToTargetVector(Globals.GetSafeLinecastVector(jump.startPosition, way, word.Reach, ChaosCollisions.layerAllWallAndObst));
                Face(wizard, way);
                Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional(wizard.anim, wizard.JumpAnimStr, -1, jump.animStartTime);
                Count(word.Slot);
            }
        }

        private static void Turn(Player.UseEarthDrill state, Vector2 way)
        {
            if (Vector2.Angle(state.drillVector, way) <= Turned) return;
            var wizard = state.parent;
            state.drillVector = way;
            if (state.dashInitialized && !state.dashCompleted)
                wizard.rigidbody2D.velocity = way * state.veloMultiplier * wizard.movement.dashDurationStat.CurrentValue * 8f; // as ExecuteSkill
            var drill = state.currentED;
            if (drill != null)
            {
                drill.followOffset = way * 0.75f;
                drill.transform.rotation = Globals.GetRotationQuaternion(way);
                drill.transform.position = (Vector2)wizard.attackOriginTrans.position + way;
                drill.attack.knockbackOverwriteVector = way;
            }
            Face(wizard, way);
            Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional(wizard.anim, wizard.ForehandAnimStr, -1, state.animStartTime);
            Count(wizard.playerID);
        }

        // As the game does when it asks for the aim.
        private static void Face(Player wizard, Vector2 way) => wizard.FaceTarget((Vector2)wizard.transform.position + way, 4, false);

        private static void Count(int slot)
        {
#if DEBUG
            Put++;
#endif
            ThrottledLog.Info("aim-read", $"[AimRead] P{slot}: turned as the host's wizard did");
        }
    }
}

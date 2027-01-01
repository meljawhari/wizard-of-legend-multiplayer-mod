using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The skill buttons of a ghost show an emote over it. Each screen asked its own ghost of that player for the buttons, and a wizard lies down and gets up some
    // hundredths of a second apart on the screens. A press in between met a ghost on one and a wizard on another: a friend's ghost said "Hum" and its own player never
    // saw it, or the player saw two that nobody else did (moments-random 2026-12-29_11-49-32, 61.4, 62.2, 62.3 and 239.5 s).
    // Now the screen of its player decides, and says which one it was. The ghosts of friends make none by the buttons.
    // The dance the same way. It begins with the press only: a ghost that lay down a moment after it never danced, however long its player held the button and danced.
    [ModFeature]
    internal static class GhostEmotes
    {
        private static readonly Type Idle = AccessTools.Inner(typeof(Ghost), "IdleState");
        private static readonly string[] Buttons = { "Skill0", "Skill1", "Skill3", "Skill4", "Skill5" };
        private const string DanceButton = "Skill2";
        private const float OverAWizard = 2.5f; // units; over a ghost it is 2.54

        private static readonly AccessTools.FieldRef<Player, EmoteEmitter> OfWizard = AccessTools.FieldRefAccess<Player, EmoteEmitter>("emoteEmitter");

        private static Ghost? _own;   // whose buttons the game looks at right now: the own player's ghost
        private static int _friend = -1; // or that of the friend in this slot
        private static readonly ToldDances _dances = new ToldDances(NetManager.MaxSlots); // friends: as their own screens say
        private static bool _toldDance;
        private const float DanceAgainSec = 1f;
        private static float _danceAgainAt;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.GhostEmote, (from, data) => Show(GhostEmoteWire.Read(data, NetManager.MaxSlots, out int slot), slot));
            Pump.Add(99, "dance of the own ghost", TellDance);
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var state in new[] { Idle, AccessTools.Inner(typeof(Ghost), "DanceState") })
            {
                var looks = AccessTools.DeclaredMethod(state, "Update");
                yield return () => h.Patch(looks, prefix: new HarmonyMethod(typeof(GhostEmotes), nameof(Looks)), finalizer: new HarmonyMethod(typeof(GhostEmotes), nameof(HasLooked)));
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(EmoteEmitter), "Emit"), prefix: new HarmonyMethod(typeof(GhostEmotes), nameof(Tell)));
        }

        private static void OnSessionEnd()
        {
            HasLooked();
            _dances.Clear();
            _toldDance = false;
            _danceAgainAt = 0f;
        }

        /// <summary>Another wizard in this slot, or none.</summary>
        internal static void ForgetSlot(int slot) => _dances.Forget(slot);

        // By what the ghost does, not by the buttons: it can also be gone in the middle of its dance. And every second as long as it lasts: a friend who joins meanwhile, or whose
        // copy of the wizard was made anew (ForgetSlot), saw the ghost stand until its next dance.
        private static void TellDance()
        {
            if (!NetManager.IsConnected || GameController.ghosts == null || GameController.ghosts.Count == 0 && !_toldDance) return;
            var ghost = Spectate.GhostOf(NetManager.OwnSlot);
            bool dances = ghost != null && ghost.fsm != null && ghost.fsm.currentStateName == "Dance";
            if (dances == _toldDance && (!dances || Time.unscaledTime < _danceAgainAt)) return;
            _toldDance = dances;
            _danceAgainAt = Time.unscaledTime + DanceAgainSec;
            NetManager.SendMsg(MsgType.GhostEmote, GhostEmoteWire.Write(NetManager.OwnSlot, dances ? GhostEmoteWire.Dances : GhostEmoteWire.DanceOver));
        }

        private static void Looks(State<Ghost> __instance)
        {
            var wizard = __instance.parent.parentPlayer;
            if (!NetManager.IsConnected || wizard == null) return;
            bool own = wizard.playerID == NetManager.OwnSlot;
            _friend = own ? -1 : wizard.playerID;
            _own = own ? __instance.parent : null;
        }

        private static void HasLooked()
        {
            _own = null;
            _friend = -1;
        }

        /// <summary>The game asks for this button for the ghost of a friend, whose emotes come by word.</summary>
        internal static bool ComesByWord(string button) => _friend >= 0 && Array.IndexOf(Buttons, button) >= 0;

        /// <summary>The same for the button of the dance. dances: what to answer, whether it asks for the press or for the held button.</summary>
        internal static bool DanceByWord(string button, out bool dances)
        {
            dances = _friend >= 0 && button == DanceButton && _dances.Asks(_friend, Time.unscaledTime);
            return _friend >= 0 && button == DanceButton;
        }

        internal static EmoteEmitter? EmitterOf(Player wizard) => OfWizard(wizard);

        private static void Tell(EmoteEmitter __instance, EmoteType __0)
        {
            if (_own != null && ReferenceEquals(_own.emoteEmitter, __instance) && GhostEmoteWire.IsOne((int)__0))
                NetManager.SendMsg(MsgType.GhostEmote, GhostEmoteWire.Write(NetManager.OwnSlot, (int)__0));
        }

#if DEBUG
        /// <summary>A step: the words of a tapped dance come in one frame.</summary>
        internal static void HearTappedDance(int slot)
        {
            Show(GhostEmoteWire.Dances, slot);
            Show(GhostEmoteWire.DanceOver, slot);
        }
#endif

        private static void Show(int emote, int slot)
        {
            if (slot == NetManager.OwnSlot) return;
            if (emote == GhostEmoteWire.Dances || emote == GhostEmoteWire.DanceOver)
            {
                _dances.Say(slot, emote == GhostEmoteWire.Dances, Time.unscaledTime); // a ghost that is still to come dances as soon as it stands
                return;
            }
            if (LoadingScreen.loading) return;
            var ghost = Spectate.GhostOf(slot);
            var wizard = GameController.playerScripts[slot];
            if (ghost != null)
                ghost.emoteEmitter.Emit((EmoteType)emote, null, null, ParticleEffectOverrides.LayerOverlayDoodad, null, 0f, null, ghost.emoteTrans);
            else if (wizard != null && OfWizard(wizard) != null) // it has got up here already, or its ghost is still to come
                OfWizard(wizard).Emit((EmoteType)emote, null, wizard.transform.position + Vector3.up * OverAWizard, ParticleEffectOverrides.LayerOverlayDoodad, null, 0f, null, null);
        }
    }
}

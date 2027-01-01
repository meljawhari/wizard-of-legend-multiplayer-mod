using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game has two bars at the bottom, with arcana, cooldowns, the equipment menu and the map
    // button: the left one for player 1, the right one for player 2, none for anyone else. In a session
    // the left one is the own wizard's on every screen, like the health bar above it (OwnStatusBar), and
    // its menus open there. The right one stays empty: nobody sees the arcana of another.
    [ModFeature]
    internal static class OwnHud
    {
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(OwnHud), name);
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(GameUI), "ClaimLowerHUD"), prefix: Own(nameof(ClaimPrefix)));
                h.Patch(AccessTools.Method(typeof(GameUI), "ToggleLowerHud"), prefix: Own(nameof(TogglePrefix)));
                h.Patch(AccessTools.Method(typeof(CharacterSelectUI), "Update"), prefix: Own(nameof(JoinPanelsPrefix)),
                    postfix: Own(nameof(JoinPanelsPostfix)));
                h.Patch(AccessTools.Method(typeof(CameraHurtEffect), "FlashRed"), prefix: Own(nameof(HurtBorderPrefix)));
            };
            yield return () =>
            {
                // These refresh the arcana on a wizard's bar without asking whether it has one.
                foreach (var place in new[]
                {
                    AccessTools.Method(typeof(Player), "PickUpSkill"),
                    AccessTools.Method(typeof(Player), "RemoveSkill", new[] { typeof(Player.SkillState) }),
                    AccessTools.Method(typeof(Player), "RandomizeBuild"),
                    AccessTools.Method(typeof(ChallengeMerchant), "EditPlayerSkills"),
                    AccessTools.Method(typeof(MuseumNpc), "AssignSkillToPlayers"),
                })
                    h.Patch(place, transpiler: Own(nameof(RefreshIfThereIsABar)));
            };
            yield return () =>
            {
                foreach (var place in new[]
                {
                    AccessTools.Method(typeof(EmpowerArcanaOnStageLoad), "SetEmpoweredStatus"),
                    AccessTools.Method(typeof(RandomSkillAfterUse), "HandleSkillUse"),
                    AccessTools.Method(typeof(Epilogue), "LoadPlayerMuseumSpells"),
                    AccessTools.Method(typeof(LoadoutUI), "EquipSelected"),
                    AccessTools.Method(typeof(EquipWindowUI), "Update"),
                    AccessTools.Method(typeof(SpellBookUI), "AssignPlayerSkill"),
                })
                    h.Patch(place, transpiler: Own(nameof(RefreshIfThereIsABar)));
            };
        }

        // The red border when a wizard is hurt: the game gives each of two players one half of the screen, and wizards 3
        // and 4 shared the second one's. The screen is one player's here, so all of it goes red for the own wizard only.
        private static bool HurtBorderPrefix(int __0, float __1, Animator ___singlePlayerAnim)
        {
            if (!NetManager.SessionActive) return true;
            if (__0 == InputCapture.LocalSlot) ___singlePlayerAnim.Play("FlashRed", -1, __1);
            return false;
        }

        private static bool ClaimPrefix(Player newPlayer, ref LowerHUD? __result)
        {
            if (!NetManager.SessionActive) return true;
            __result = null;
            if (newPlayer.playerID != InputCapture.LocalSlot) return false;
            var bar = GameUI.P1Hud;
            if (bar.player != null && bar.player != newPlayer)
            {
                bar.player.lowerHUD = null; // or it would release the bar when it goes
                bar.cooldownUI.Release(); // it listens to that wizard's arcana
            }
            bar.Claim(newPlayer);
            __result = bar;
            return false;
        }

        // Menus hide the bar of the wizard who uses them, by its number. -1 = every bar.
        private static bool TogglePrefix(bool __0, int __1)
        {
            if (!NetManager.SessionActive) return true;
            if (__1 == -1 || __1 == InputCapture.LocalSlot) GameUI.P1Hud.SetVisibleStatus(__0);
            return false;
        }

        // "Press ... to join" is not for guests: their wizard comes from the host. Nor for one whose
        // connection has just ended, on the way to the title screen.
        private static bool JoinPanelsPrefix() => !NetManager.SessionActive || NetManager.HostsSession;

        // Nobody can join at the host's second panel either (ClientPanelClaimPatch). It stays active,
        // because P2JoinPatch spawns the first guest from it, but is not drawn. After the session it is
        // drawn once more as the game would have it; without a session it is left alone.
        private static void JoinPanelsPostfix()
        {
            if (!NetManager.HostsSession && !_panelHidden) return;
            var panel = CharacterSelectUI.P2CharacterSelectUI;
            if (panel == null || !panel.activated) return;
            _panelHidden = NetManager.HostsSession;
            bool drawn = !_panelHidden && !(bool)PanelClaimed.GetValue(panel);
            PanelBack(panel).enabled = drawn;
            PanelPrompt(panel).SetActive(drawn);
        }

        private static bool _panelHidden;
        private static readonly FieldInfo PanelClaimed = AccessTools.Field(typeof(PlayerCharacterSelectUI), "inputDeviceClaimed");
        private static readonly FieldInfo BackField = AccessTools.Field(typeof(PlayerCharacterSelectUI), "joinPromptBG");
        private static readonly FieldInfo PromptField = AccessTools.Field(typeof(PlayerCharacterSelectUI), "joinPrompt");

        private static Image PanelBack(PlayerCharacterSelectUI panel) => (Image)BackField.GetValue(panel);
        private static GameObject PanelPrompt(PlayerCharacterSelectUI panel) => (GameObject)PromptField.GetValue(panel);

#if DEBUG
        /// <summary>Whether this player is asked to join where that is not up to them.</summary>
        internal static bool AsksInVain()
        {
            if (!NetManager.SessionActive) return false;
            return Drawn(CharacterSelectUI.P2CharacterSelectUI)
                   || (!NetManager.HostsSession && Drawn(CharacterSelectUI.P1CharacterSelectUI));
        }

        private static bool Drawn(PlayerCharacterSelectUI panel) =>
            panel != null && panel.isActiveAndEnabled && (PanelBack(panel).enabled || PanelPrompt(panel).activeSelf);
#endif

        // player.lowerHUD.cooldownUI.RefreshEntries() -> RefreshArcana(player)
        private static IEnumerable<CodeInstruction> RefreshIfThereIsABar(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var bar = AccessTools.Field(typeof(Player), "lowerHUD");
            var refresh = AccessTools.Method(typeof(CooldownUI), "RefreshEntries");
            int changed = 0;
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (!Equals(code[i].operand, bar) || !Equals(code[i + 2].operand, refresh)) continue;
                code[i].opcode = OpCodes.Call;
                code[i].operand = AccessTools.Method(typeof(OwnHud), nameof(RefreshArcana));
                for (int k = i + 1; k <= i + 2; k++)
                {
                    code[k].opcode = OpCodes.Nop;
                    code[k].operand = null;
                }
                changed++;
            }
            if (changed == 0) throw new InvalidOperationException("no refresh of the arcana found");
            return code;
        }

        private static void RefreshArcana(Player wizard)
        {
            if (wizard.lowerHUD != null) wizard.lowerHUD.cooldownUI.RefreshEntries();
        }
    }
}

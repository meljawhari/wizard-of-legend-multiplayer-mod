using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // "Are you sure?" of the pause menu (Quit, Title Screen) and of its options stays until it is answered.
    // The trophy shelf of the hub closes the run history in every physics step in which anything at all is in front of it while the pause menu is open, and closes with it whatever question
    // is on the screen. In the original game time stands still behind that menu, so it never happened. In a session the world goes on: with the own wizard at the trophies, a friend there, or only the
    // broom sweeping by, the question was gone at once, and nobody could leave (host-quits 2027-01-02_04-48-36: five answers without effect).
    [ModFeature]
    internal static class MenuQuestion
    {
        private static readonly AccessTools.FieldRef<PauseMenuUI, bool> MenuAsked = AccessTools.FieldRefAccess<PauseMenuUI, bool>("confirmationRequested");
        private static readonly AccessTools.FieldRef<OptionsMenu, bool> OptionsAsked = AccessTools.FieldRefAccess<OptionsMenu, bool>("confirmationRequested");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(RunHistoryUI), "Toggle"), transpiler: new HarmonyMethod(typeof(MenuQuestion), nameof(ClosesItsOwn)));
        }

        private static IEnumerable<CodeInstruction> ClosesItsOwn(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo closes = AccessTools.Method(typeof(ConfirmHandlerUI), "ForceQuitConfirmation");
            int changed = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, closes))
                {
                    instruction.operand = AccessTools.Method(typeof(MenuQuestion), nameof(CloseUnlessTheMenus));
                    changed++;
                }
                yield return instruction;
            }
            if (changed != 1) throw new InvalidOperationException($"the run history closes the question {changed} times");
        }

#if DEBUG
        /// <summary>How often the run history would have taken the pause menu's question away.</summary>
        internal static int Kept { get; private set; }

        private static void OnSessionEnd() => Kept = 0;
#endif

        private static void CloseUnlessTheMenus()
        {
            if (!OfThePauseMenu())
            {
                ConfirmHandlerUI.ForceQuitConfirmation();
                return;
            }
            ThrottledLog.Info("menu-question", "[Pause] the trophies close their list; the question of the pause menu stays.");
#if DEBUG
            Kept++;
#endif
        }

        private static bool OfThePauseMenu()
        {
            var menu = GameUI.pauseMenu;
            if (!NetManager.SessionActive || menu == null || !menu.paused || !ConfirmHandlerUI.RequestInProgress) return false;
            var options = PauseMenuSettingsPatch.GameOptions(menu);
            return MenuAsked(menu) || options != null && options.gameObject.activeInHierarchy && OptionsAsked(options);
        }
    }
}

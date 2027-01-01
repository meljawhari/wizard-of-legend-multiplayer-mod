using HarmonyLib;
using Rewired;

namespace WolMultiplayer.Baseline
{
    internal static class FirstWizard
    {
        /// <summary>The first wizard joins with the keyboard, as its panel in the first room does it.</summary>
        internal static bool Join()
        {
            var ui = CharacterSelectUI.P1CharacterSelectUI;
            Rewired.Player keys = ReInput.players.GetPlayer(0);
            if (ui == null || !ui.activated || keys == null) return false;
            var device = new ChaosInputDevice(keys) { playerID = 0 };
            if (ReInput.controllers.Keyboard != null) device.SetPrimaryController(ReInput.controllers.Keyboard);
            AccessTools.Field(typeof(PlayerCharacterSelectUI), "playerInputDev").SetValue(ui, device);
            ui.SpawnPlayer();
            ui.Disable(false);
            if (GameController.playerScripts[0] != null) device.SetPlayer(GameController.playerScripts[0]);
            return GameController.p1Joined;
        }
    }
}

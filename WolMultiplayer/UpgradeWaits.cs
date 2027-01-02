using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Aqua Prison waits 0.125 s after each upgrade, and when an upgrade ends, as after a cast. A relic gives and takes upgrades by
    // the wizard's health, which is not at the same moment on every screen. A cast from just before it on the player's own
    // screen then met this wait here and was refused. It does not count for such a press; the wait of a cast before it does.
    // Of the game's arcana only this one has it: Fire Arc, Shock Volley and Earth Boomerang start their timer too, with a wait of 0.
    [ModFeature]
    internal static class UpgradeWaits
    {
        private static UpgradeWait[] _waits = NewWaits();

        // The game gives the numbers of its timers again: a wait of one session must not stand for one of the next.
        private static void OnSessionEnd() => _waits = NewWaits();

        private static UpgradeWait[] NewWaits()
        {
            var all = new UpgradeWait[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UpgradeWait();
            return all;
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Player.UseAquaPrison), nameof(Player.UseAquaPrison.SetEmpowered)),
                prefix: new HarmonyMethod(typeof(UpgradeWaits), nameof(Before)),
                postfix: new HarmonyMethod(typeof(UpgradeWaits), nameof(After)));

        private static void Before(Player.UseAquaPrison __instance, out int __state) => __state = __instance.cooldownRef.delayStopwatchID;

        private static void After(Player.UseAquaPrison __instance, int __state)
        {
            var wizard = __instance.parent;
            if (wizard != null && wizard.playerID >= 0 && wizard.playerID < _waits.Length)
                _waits[wizard.playerID].Began(__state, __instance.cooldownRef.delayStopwatchID);
        }

        /// <summary>The next press of this player was a cast with this button on the player's own screen.</summary>
        internal static void EndFor(int slot, int skill)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot < players.Length ? players[slot] : null;
            if (wizard == null || !(wizard.assignedSkills[skill] is Player.UseAquaPrison prison)) return;
            int now = prison.cooldownRef.delayStopwatchID, counts = _waits[slot].ThatCounts(now);
            if (counts == now) return;
            prison.cooldownRef.delayStopwatchID = counts;
            ThrottledLog.Info("upgrade-wait", $"[InputRelay] Skill{skill} was a cast on its player's own screen, so the wait of its upgrade here does not count");
        }
    }
}

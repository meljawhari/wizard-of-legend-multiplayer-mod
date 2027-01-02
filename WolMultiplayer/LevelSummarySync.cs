using System;
using System.IO;
using HarmonyLib;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The level summary stops the time and the wizards on the host until the host continues. Guests
    // see it for as long, with the host's numbers, and cannot close it themselves.
    //
    // LevelSummary: for each slot the game's five PlayerEndStats values as i32, 0 without a wizard.
    [ModFeature]
    internal static class LevelSummarySync
    {
        private const int StatCount = 5;
        private const int MessageSize = NetManager.MaxSlots * StatCount * 4;

        private static bool _open; // guest: shown because of the host
        private static string? _continueText; // the game's own words, while ours are shown

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.LevelSummary, (sender, data) => GuestOpen(data));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(LevelSummary), nameof(LevelSummary.Activate)),
                prefix: new HarmonyMethod(typeof(LevelSummarySync), "ActivatePrefix"),
                postfix: new HarmonyMethod(typeof(LevelSummarySync), "ActivatePostfix"));
            h.Patch(AccessTools.Method(typeof(LevelSummary), nameof(LevelSummary.Deactivate)),
                prefix: new HarmonyMethod(typeof(LevelSummarySync), "DeactivatePrefix"));
            h.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.LoadLevel)),
                prefix: new HarmonyMethod(typeof(LevelSummarySync), "GuestClose"));
        }

        // After the final boss the game would open it on a guest by itself.
        private static bool ActivatePrefix()
        {
            if (IsGuest && !_open) return false;
            PauseMenuSettingsPatch.TakeFocusBack();
            return true;
        }

        private static bool DeactivatePrefix() => !IsGuest;

        private static void ActivatePostfix(LevelSummary __instance)
        {
            if (!NetManager.IsConnected || !__instance.activated) return; // or a guest's own call, which was refused
            // The game stops the world, but the physics step that is due already still counted: one time in 30 the clock went on by it
            // after the summary had shown it.
            GameController.pauseTimer = true;
            if (!NetManager.IsHost) return;
            RunNumbersSync.SendNow(); // the time and the map that it shows
            // After a boss the host is in the next tier from here on (NextLevelLoader), and guests heard of it only as the level loaded, when the summary
            // was over: 5 s later on the way to the last boss.
            PvpModePatch.SendPvpMode();
            var data = new byte[MessageSize];
            foreach (var wizard in GameController.activePlayers)
                for (int stat = 0; stat < StatCount; stat++)
                    BitConverter.GetBytes(wizard.stats.GetStatValue((PlayerEndStats.Stat)stat, false))
                        .CopyTo(data, (wizard.playerID * StatCount + stat) * 4);
            NetManager.SendMsg(MsgType.LevelSummary, data);
        }

        private static void GuestOpen(byte[] data)
        {
            if (data.Length != MessageSize) throw new InvalidDataException($"LevelSummary of {data.Length} bytes");
            // This guest is still loading the floor that the others are leaving.
            if (LoadingScreen.loading || GameController.levelSummary == null) return;

            foreach (var wizard in GameController.activePlayers)
                for (int i = 0; i < StatCount; i++)
                {
                    var stat = (PlayerEndStats.Stat)i;
                    int value = BitConverter.ToInt32(data, (wizard.playerID * StatCount + i) * 4);
                    wizard.stats.ModifyValue(stat, value - wizard.stats.GetStatValue(stat, false));
                }
            _open = true;
            GameController.levelSummary.Activate(string.Empty);
            // Only the host's Confirm goes on.
            Text label = ContinueLabel();
            if (_continueText == null) _continueText = label.text;
            label.text = RunOverWait.WaitingText;
            label.transform.parent.Find("Icon").gameObject.SetActive(false);
        }

        internal static Text ContinueLabel() =>
            GameController.levelSummary.transform.Find("Continue/Text").GetComponent<Text>();

        // The host went on, or the session is over: without this the game here stays frozen.
        private static void GuestClose()
        {
            if (!_open) return;
            _open = false;
            TimeScaleController.Pause(false);
            GameController.pauseTimer = false;
            Text label = ContinueLabel();
            label.text = _continueText;
            _continueText = null;
            label.transform.parent.Find("Icon").gameObject.SetActive(true);
            GameController.levelSummary.Reset();
        }

        private static void OnSessionEnd() => GuestClose();
    }
}

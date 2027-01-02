using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Leaving on purpose, on either side. The one who leaves says goodbye first (NetManager.
    // OrderlyExit), so a guest reads that the host left instead of trying to reconnect, and the
    // host does not keep the connection of a guest who is back at the title screen.
    // Going to the title screen makes the game save, so what was earned is not lost.
    [ModFeature]
    internal static class HostLeftNotice
    {
        internal const string Text = "The host left the game.";

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.HostLeft, (sender, data) => OnHostLeft());

        private static void OnHostLeft()
        {
            if (NetManager.IsHost || !NetManager.IsConnected) return;
            Plugin.Log.LogInfo("[Net] The host ended the session.");
            PumpStages.EndSessionToTitle(Text);
        }

        internal static void Leave()
        {
            NetManager.OrderlyExit();
            NetManager.Disconnect();
        }

        // The game closes, by its own Quit or by its window.
        internal static void CloseGame(string how)
        {
            QuitLog.Step(how);
            Leave();
            QuitLog.Step("Session closed");
            SteamInvites.Quit();
            QuitLog.Step("Steam lobby left");
            Diagnostics.SyncRecorder.FinishSaves();
        }
    }

    // The game quits by killing its own process, so nothing that runs at a normal exit does.
    [HarmonyPatch(typeof(GameController), nameof(GameController.Quit))]
    internal static class QuitGoodbyePatch
    {
        [HarmonyPrefix]
        private static void Prefix() => HostLeftNotice.CloseGame("The game's Quit was chosen");
    }

    // A guest who goes to the title screen leaves the session. The host's own way back to the title
    // is different: it takes everybody along, to the lobby.
    [HarmonyPatch(typeof(GameController), nameof(GameController.LoadLevel))]
    internal static class GuestToTitlePatch
    {
        // Before the patches that ask whether we are connected.
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Prefix(string givenLevelName)
        {
            if (givenLevelName != "TitleScreen" || PvpMatchEnd.ClientRelayLoad) return;
            if (GameController.queuedLevelName == givenLevelName) return; // second half of a load that was relayed
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            Plugin.Log.LogInfo("[Net] Back to the title screen: leaving the session.");
            HostLeftNotice.Leave();
        }
    }
}

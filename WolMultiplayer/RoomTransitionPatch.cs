using System.Text;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host: relay the scene of every GameController.LoadLevel. Guest: note that a relayed one starts.
    [HarmonyPatch(typeof(GameController), nameof(GameController.LoadLevel))]
    internal static class RoomTransitionPatch
    {
        [HarmonyPrefix]
        static void Prefix(string givenLevelName)
        {
            if (!NetManager.IsHost)
            {
                if (NetManager.IsConnected && PvpMatchEnd.ClientRelayLoad)
                {
                    GuestFloor.Begin();
                    SceneEnemySync.GuestLeaves();
                    // Not for a title screen on the way: the host waits for us in the scene after it.
                    if (givenLevelName == NetManager.PendingSceneName) ArriveTogether.GuestLoads();
                }
                return;
            }
            // LoadLevel is a two-phase deferred load — the re-call from
            // GameController.Update repeats the same name, so skip exactly that one.
            // Every INITIAL call relays, including consecutive identical scene names
            // (queuedLevelName is cleared once consumed, so this can't misfire).
            if (GameController.queuedLevelName != string.Empty
                && givenLevelName == GameController.queuedLevelName) return;

            // A joiner must never be served the floor being left.
            WorldReplay.InvalidateRetention();

            // Snapshot pvp flag + arena before every transition so the client has
            // them applied before it loads the relayed scene.
            EndingSync.HostLoads(givenLevelName);
            RunChoiceSync.HostLoads(givenLevelName);
            PvpModePatch.SendPvpMode();
            MuseumSync.HostLoads(givenLevelName);
            RunNumbersSync.HostLeaves();
            ArriveTogether.HostLoads(givenLevelName);
            NetManager.SendMsg(MsgType.RoomTransition, Encoding.UTF8.GetBytes(givenLevelName));
            EnemyStateSync.HostLeavesLevel();
            Plugin.Log.LogInfo($"[Sync] RoomTransition sent: {givenLevelName}");
        }
    }

    // Client side: suppress portal/exit triggers so the client never independently
    // initiates a scene transition. Scene loads only happen via the relay (PluginPump).
    [HarmonyPatch(typeof(NextLevelLoader), nameof(NextLevelLoader.LoadNextLevel))]
    internal static class ClientSceneLockPatch
    {
        [HarmonyPrefix]
        static bool Prefix()
        {
            if (NetManager.IsConnected && !NetManager.IsHost)
            {
                Plugin.Log.LogInfo("[Sync] Suppressed client NextLevelLoader.LoadNextLevel");
                return false;
            }
            return true;
        }
    }
}

using System.IO;
using System.Text;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Versus mode: GameController.pvp flips friendly-fire targeting and
    // PvpController.selectedRoomName picks the arena. Host relays both; client
    // applies them before the relayed "PvP" scene load. Applying on the client
    // calls TogglePvpMode too, but the postfix only sends when hosting, so no echo.
    // GameController.coopOn travels with it: vanilla sets it from the title menu, which a
    // guest never uses, so a guest kept single-player behaviour (wizard rings, controller
    // claiming, revive rules).
    [HarmonyPatch(typeof(GameController), "TogglePvpMode")]
    internal static class PvpModePatch
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            SendPvpMode();
        }

        private static string _lastMode = "";

        // Both roles: one line whenever a flag or the scene changes, so the host and guest
        // logs can be compared directly.
        internal static void LogChanges()
        {
            string mode = NetManager.IsConnected
                ? $"coopOn={GameController.coopOn} pvp={GameController.pvp} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}"
                : "";
            if (mode == _lastMode) return;
            _lastMode = mode;
            if (mode.Length > 0)
                Plugin.Log.LogInfo($"[Mode] {(NetManager.IsHost ? "host" : "guest")} {mode}");
        }

        private static bool _coopFromHost;
        private static bool _hostCoopOn;

        // Main thread, every frame. Holds the host's flag while we are its guest: the guest's
        // own title screen overwrites it (TitleScreen.Start clears it, sometimes after the
        // relay arrived; its menu sets it). Clears it whichever way the session ended.
        internal static void ClientHoldCoopFlag()
        {
            if (!_coopFromHost) return;
            if (NetManager.IsConnected && !NetManager.IsHost)
            {
                if (GameController.coopOn != _hostCoopOn
                    && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "TitleScreen")
                {
                    GameController.coopOn = _hostCoopOn;
                    Plugin.Log.LogInfo($"[Sync] coopOn restored to the host's value ({_hostCoopOn})");
                }
                return;
            }
            _coopFromHost = false;
            GameController.coopOn = false;
            Plugin.Log.LogInfo("[Sync] coopOn reset: no longer connected to a host");
        }

        public static void SendPvpMode()
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            NetManager.SendMsg(MsgType.PvpMode, Serialize());
            Plugin.Log.LogInfo($"[Sync] PvpMode sent: coop={GameController.coopOn} pvp={GameController.pvp} arena='{PvpController.selectedRoomName}'");
        }

        // Late joiners missed the broadcast that preceded the current scene.
        internal static void SendPvpModeTo(int connId)
        {
            NetManager.SendTo(connId, MsgType.PvpMode, Serialize(), DeliveryMode.ReliableOrdered);
        }

        private static byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(GameController.pvp);
                w.Write(PvpController.selectedRoomName ?? string.Empty);
                w.Write(GameController.coopOn);
                w.Flush();
                return ms.ToArray();
            }
        }

        public static void ClientApply(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                bool status = r.ReadBoolean();
                string arena = r.ReadString();
                bool coop = r.ReadBoolean();
                PvpController.selectedRoomName = arena;
                GameController.coopOn = coop;
                _hostCoopOn = coop;
                _coopFromHost = true;
                if (GameController.pvp != status)
                    GameController.TogglePvpMode(status);
                Plugin.Log.LogInfo($"[Sync] PvpMode applied: coop={coop} pvp={status} arena='{arena}'");
            }
        }
    }
}

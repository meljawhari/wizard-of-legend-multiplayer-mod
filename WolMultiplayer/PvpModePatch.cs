using System.IO;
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
    [HarmonyPatch(typeof(GameController), nameof(GameController.TogglePvpMode))]
    internal static class PvpModePatch
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            SendPvpMode();
        }

        private static string _lastMode = "";
        private static readonly double[] _seen = new double[9]; // what the line is made of

        // Runs every frame, so the line is only built when one of its parts changed.
        private static bool PartsChanged()
        {
            bool connected = NetManager.IsConnected;
            bool changed = Differs(0, connected ? 1 : 0);
            if (!connected) return changed;
            changed |= Differs(1, GameController.coopOn ? 1 : 0);
            changed |= Differs(2, GameController.pvp ? 1 : 0);
            changed |= Differs(3, UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode());
            changed |= Differs(4, GameController.loopCount);
            changed |= Differs(5, GameController.tierCount);
            changed |= Differs(6, GameController.stageCount);
            changed |= Differs(7, GameController.CurrentDifficulty);
            changed |= Differs(8, EnemyGlobalStatManager.healthMod.modValue);
            return changed;
        }

        private static bool Differs(int part, double value)
        {
            if (_seen[part] == value) return false;
            _seen[part] = value;
            return true;
        }

        // Both roles: one line whenever a flag or the scene changes, so the host and guest
        // logs can be compared directly.
        internal static void LogChanges()
        {
            if (!PartsChanged()) return;
            string mode = NetManager.IsConnected
                ? $"coopOn={GameController.coopOn} pvp={GameController.pvp} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} {RunProgress.Describe()}"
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
                    && ActiveScene.Name != "TitleScreen")
                {
                    GameController.coopOn = _hostCoopOn;
                    Plugin.Log.LogInfo($"[Sync] coopOn restored to the host's value ({_hostCoopOn})");
                }
                return;
            }
            _coopFromHost = false;
            GameController.coopOn = false;
            RunProgress.Reset();
            Plugin.Log.LogInfo("[Sync] coopOn reset: no longer connected to a host");
        }

        public static void SendPvpMode()
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            NetManager.SendMsg(MsgType.PvpMode, Serialize(joiner: false));
            Plugin.Log.LogInfo($"[Sync] PvpMode sent: coop={GameController.coopOn} pvp={GameController.pvp} arena='{PvpController.selectedRoomName}'");
        }

        // Late joiners missed the broadcast that preceded the current scene.
        internal static void SendPvpModeTo(int connId)
        {
            NetManager.SendTo(connId, MsgType.PvpMode, Serialize(joiner: true), DeliveryMode.ReliableOrdered);
        }

        private static byte[] Serialize(bool joiner)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(GameController.pvp);
                w.Write(PvpController.selectedRoomName ?? string.Empty);
                w.Write(GameController.coopOn);
                RunProgress.Write(w, joiner);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static byte[]? _applied;

        internal static void ForgetApplied() => _applied = null;

        internal static void ClientApplyAgain()
        {
            if (_applied != null) ClientApply(_applied);
        }

        public static void ClientApply(byte[] data)
        {
            _applied = data;
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                bool status = r.ReadBoolean();
                string arena = WireRead.Text(r);
                bool coop = r.ReadBoolean();
                RunProgress.ReadAndApply(r);
                PvpController.selectedRoomName = arena;
                GameController.coopOn = coop;
                _hostCoopOn = coop;
                _coopFromHost = true;
                if (GameController.pvp != status)
                    GameController.TogglePvpMode(status);
                if (status) BossDuel.HostsBell();
                Plugin.Log.LogInfo($"[Sync] PvpMode applied: coop={coop} pvp={status} arena='{arena}'");
            }
        }
    }
}

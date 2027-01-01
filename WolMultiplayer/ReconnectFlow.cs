using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A guest who lost the connection goes back to the title screen and from there dials the same
    // game again and again, for as long as the host keeps the place (its "Rejoin Time"). The host
    // knows the guest by its session token and hands back slot and wizard (Departures).
    // It ends when the join is accepted, the time is over, the host refuses for a reason that will
    // not change, the player stops it (LobbyScreen), or any other session is started.
    [ModFeature]
    internal static class ReconnectFlow
    {
        private const byte GraceSetting = 8;
        private const float PauseBetweenDialsSec = 2f;

        private static JoinTarget? _target; // null = not reconnecting
        private static int _graceSec;       // the host's value; it is forgotten when the session ends
        private static float _until;        // unscaled time
        private static float _nextDial;
        private static string? _lastFailure;
        private static bool _dialing;

        internal static bool Active => _target != null;
        internal static int SecondsLeft => Mathf.Max(0, Mathf.CeilToInt(_until - Time.unscaledTime));

        // After the drop has been handled (700) and the session state is up to date (730).
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(735, "reconnect", () => Tick());

        /// <summary>The connection was lost. False if the host keeps no places, so there is nothing to go back to.</summary>
        internal static bool Begin()
        {
            if (_graceSec <= 0 || NetManager.LastTarget == null) return false;
            _target = NetManager.LastTarget;
            _until = Time.unscaledTime + _graceSec;
            _nextDial = 0f;
            _lastFailure = null;
            Plugin.Log.LogInfo($"[Reconnect] Trying for {_graceSec}s");
            return true;
        }

        /// <summary>The player, or a test, does not want to wait any longer.</summary>
        internal static void Stop()
        {
            if (!Active) return;
            _target = null;
            if (NetManager.State != ConnectionState.Idle) NetManager.Disconnect();
            Plugin.Log.LogInfo("[Reconnect] Stopped");
        }

        /// <summary>True if this failure belongs to one of our attempts; the player is not told about each.</summary>
        internal static bool AttemptFailed(string why)
        {
            if (!Active) return false;
            _lastFailure = why;
            _nextDial = Time.unscaledTime + PauseBetweenDialsSec;
            Plugin.Log.LogInfo($"[Reconnect] Attempt failed: {why}");
            if (Handshake.IsLasting(why)) GiveUp(Handshake.GaveUpText(why));
            return true;
        }

        internal static void OnSessionStarting()
        {
            if (!_dialing) _target = null;
        }

        private static void Tick()
        {
            if (NetManager.IsConnected && !NetManager.IsHost)
            {
                _graceSec = Settings.IsKnown(GraceSetting) ? Settings.Effective(GraceSetting) : 0;
                if (!Active) return;
                _target = null;
                Plugin.Log.LogInfo($"[Reconnect] Back in slot {NetManager.OwnSlot}");
                return;
            }
            if (!Active) return;
            if (Time.unscaledTime >= _until)
            {
                GiveUp(Handshake.GaveUpText(_lastFailure));
                return;
            }
            if (NetManager.State != ConnectionState.Idle || Time.unscaledTime < _nextDial) return;
            if (!TitleScreenPatch.IsQuiet || PumpStages.GoingToTitle) return;

            _dialing = true;
            try { NetManager.StartClient(_target!); }
            finally { _dialing = false; }
        }

        private static void GiveUp(string text)
        {
            _target = null;
            if (NetManager.State != ConnectionState.Idle) NetManager.Disconnect();
            Plugin.Log.LogInfo($"[Reconnect] Gave up: {text}");
            PumpStages.TellAtTitle(text);
        }
    }
}

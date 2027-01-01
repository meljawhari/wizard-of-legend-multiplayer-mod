using System;
using System.Diagnostics;
using System.Globalization;
using BepInEx.Configuration;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Inviting friends through Steam and following an invite. The host's lobby is made on the first
    // "Invite Friends"; without that, and without Steam, hosting and joining by address work as ever.
    // An accepted invite reaches us as a callback, or on the command line when Steam started the game.
    [ModFeature]
    internal static class SteamInvites
    {
        // After a session a guest stays in the lobby this long. Only members can connect, so this is
        // what lets someone come back who lost the connection.
        // As long as the longest Rejoin Time.
        private const int KeepLobbyMs = 300000;
        private const int RouteLogMs = 10000;
        private const string LaunchArgument = "+connect_lobby";

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static ISteamApi? _api;
        private static SteamLobby? _lobby;
        private static SteamTransport? _transport; // of the current session
        private static bool _guest;                // the current session was joined through Steam
        private static bool _quitting;
        private static long _leaveAt = -1;         // clock, negative = stay
        private static long _routeLogAt = -1;

        private static ulong _invited;             // the lobby of an accepted invite we have not followed yet
        private static bool _toldToWait;
        private static bool _titleSeen;

        private static void Init(ConfigFile cfg)
        {
            FollowCommandLine(Environment.GetCommandLineArgs());
            // Before the remote input is applied (110) and the liveness check (200): after a level
            // load, what waited meanwhile has to count.
            Pump.Add(105, "steam", Tick);
            LobbyScreen.Extras.Add(new MenuEntry(() => "Invite Friends", InviteFriends, () => CanInvite));
        }

        internal static void FollowCommandLine(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != LaunchArgument || !ulong.TryParse(args[i + 1], NumberStyles.None,
                        CultureInfo.InvariantCulture, out ulong lobby) || lobby == 0) continue;
                Plugin.Log.LogInfo("[Steam] The game was started by an invite.");
                Follow(lobby);
                return;
            }
        }

        private static void Follow(ulong lobby)
        {
            _invited = lobby;
            _toldToWait = false;
        }

#if DEBUG
        /// <summary>Test runs never touch Steam: they get this stand-in, or nothing.</summary>
        internal static ISteamApi? Fake;
#endif

        // Null while the game has not started Steam, or runs without it.
        private static bool Ready()
        {
            if (_api != null || _quitting) return _api != null;
#if DEBUG
            if (Fake != null) _api = Fake;
            else if (AutoTest.SaveSandbox.Installed) return false;
#endif
            if (_api == null) _api = SteamApi.TryCreate();
            if (_api == null) return false;
            _lobby = new SteamLobby(_api, () => Clock.ElapsedMilliseconds);
            _api.JoinRequested = lobby =>
            {
                Plugin.Log.LogInfo("[Steam] An invite was accepted.");
                Follow(lobby);
            };
            Plugin.Log.LogInfo("[Steam] Ready for invites.");
            return true;
        }

        /// <summary>For NetManager, when a session starts; target is null for a host. Returns null
        /// if this session does not use Steam.</summary>
        internal static SteamTransport? CreateTransport(JoinTarget? target)
        {
            _transport = null;
            _guest = false;
            if (!Ready()) return null;
            if (target != null && target.Kind != JoinKind.SteamHost)
            {
                if (target.Kind == JoinKind.Direct) _lobby!.Leave();
                return null;
            }
            _guest = target != null;
            _leaveAt = -1;
            if (!_guest) _lobby!.Leave(); // someone else's, kept from an earlier session
            return _transport = new SteamTransport(_api!, _lobby!);
        }

        private static void Tick()
        {
            _titleSeen |= TitleScreenPatch.IsQuiet;
            if (!Ready()) return;
            // Packets first: a host's last words must not be lost to the news that it left the lobby.
            _transport?.Poll();
            _lobby!.Tick();
            if (_leaveAt >= 0 && Clock.ElapsedMilliseconds >= _leaveAt)
            {
                _leaveAt = -1;
                if (NetManager.State == ConnectionState.Idle) _lobby.Leave();
            }
            FollowInvite();
            LogRoute();
        }

        // ── Hosting ──────────────────────────────────────────────────────────

        /// <summary>This player hosts, and Steam is there to invite with.</summary>
        internal static bool CanInvite => NetManager.IsHost && _transport != null;

        /// <summary>Opens Steam's own window, where the player picks friends.</summary>
        internal static void InviteFriends()
        {
            if (!CanInvite || _lobby!.Busy) return;
            if (!_api!.OverlayEnabled)
            {
                Notice("To invite friends, turn on the Steam Overlay in Steam's settings.");
                return;
            }
            if (_lobby.Owned)
            {
                if (_lobby.Inside) OpenWindow();
                else Notice("Steam is not connected right now. Try again in a moment.");
                return;
            }
            var target = new JoinTarget { Kind = JoinKind.SteamHost, SteamId = _api.Self };
            _lobby.Create(target, failure =>
            {
                Plugin.Log.LogInfo($"[Steam] Lobby created: {failure ?? "yes"}");
                if (failure == null) OpenWindow();
                else Notice("Steam could not make an invite. Friends can still join with your address.");
            });
        }

        private static void OpenWindow()
        {
            Plugin.Log.LogInfo("[Steam] Invite window opened.");
            _lobby!.OpenInviteWindow();
        }

        // ── Joining ──────────────────────────────────────────────────────────

        /// <summary>This player is joining or has joined a friend through Steam.</summary>
        internal static bool IsGuest => _guest;

        // A run is never thrown away for an invite: it waits until the player is back at the title.
        private static void FollowInvite()
        {
            if (_invited == 0 || _lobby!.Busy) return;
            if (_guest && _invited == _lobby.Id && NetManager.State != ConnectionState.Idle)
            {
                _invited = 0; // already there
                return;
            }
            if (!TitleScreenPatch.IsQuiet || NetManager.IsConnected)
            {
                if (_toldToWait || !_titleSeen) return; // still starting
                _toldToWait = true;
                Notice(NetManager.IsConnected ? "Leave this game first, then you will join your friend."
                                              : "Go back to the title screen to join your friend.");
                return;
            }

            ulong lobby = _invited;
            _invited = 0;
            ReconnectFlow.Stop(); // the invite is the newer wish
            if (NetManager.State != ConnectionState.Idle) NetManager.Disconnect(); // nobody has joined it
            _leaveAt = -1;
            Notice("Joining your friend...");
            _lobby.Join(lobby, failure =>
            {
                var target = failure == null ? _lobby.ReadTarget() : null;
                Plugin.Log.LogInfo($"[Steam] Lobby joined: {failure ?? "yes"}, target: {(target == null ? "none" : target.Describe())}");
                if (NetManager.State != ConnectionState.Idle) return; // the player started something else
                if (target == null)
                {
                    _lobby.Leave();
                    PumpStages.TellAtTitle("This invite no longer works. Ask your friend for a new one.");
                    return;
                }
                NetManager.StartClient(target);
            });
        }

        private static void OnWelcome(int ownSlot)
        {
            if (_guest) _routeLogAt = Clock.ElapsedMilliseconds + RouteLogMs;
        }

        private static void LogRoute()
        {
            if (_routeLogAt < 0 || Clock.ElapsedMilliseconds < _routeLogAt) return;
            _routeLogAt = -1;
            Plugin.Log.LogInfo($"[Steam] Connection: {_transport?.Route ?? "none"}, {NetManager.LastRttMs} ms");
        }

        // ── End ──────────────────────────────────────────────────────────────

        private static void OnSessionEnd()
        {
            _transport = null;
            _guest = false;
            _routeLogAt = -1;
            if (_lobby == null || _lobby.Id == 0) return;
            if (_lobby.Owned) _lobby.Leave();
            else _leaveAt = Clock.ElapsedMilliseconds + KeepLobbyMs;
        }

        /// <summary>The game is closing. Nothing may call Steam afterwards.</summary>
        internal static void Quit()
        {
            _quitting = true;
            var lobby = _lobby;
            _api = null;
            _lobby = null;
            try { lobby?.Leave(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Steam] Leaving the lobby failed: {e.Message}"); }
        }

        private static void Notice(string text)
        {
            try { GameUI.BroadcastNoticeMessage(text); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Steam] Could not show \"{text}\": {e.Message}"); }
        }
    }
}

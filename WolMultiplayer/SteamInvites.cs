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
        private const int RouteLogMs = 10000;
        private const string LaunchArgument = "+connect_lobby";

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static ISteamApi? _api;
        private static SteamLobby? _lobby;
        private static SteamTransport? _transport; // of the current session
        private static InviteList? _friends;       // the same, for a host
        private static bool _guest;                // the current session was joined through Steam
        private static bool _quitting;
        private static LobbyKeep _keep = new LobbyKeep();
        private static long _routeLogAt = -1;

        private static ulong _invited;             // the lobby of an accepted invite we have not followed yet
        private static readonly ReceivedInvites _received = new ReceivedInvites(() => Clock.ElapsedMilliseconds);
        private static bool _toldToWait;
        private const int WaitForSteamMs = 30000;
        private static long _steamAwaySince = -1;  // an accepted invite waits for Steam's own connection
        private static bool _titleSeen;

        private static void Init(ConfigFile cfg)
        {
            FollowCommandLine(Environment.GetCommandLineArgs());
            // Before the remote input is applied (110) and the liveness check (200): after a level
            // load, what waited meanwhile has to count.
            Pump.Add(105, "steam", Tick);
            TitleScreenPatch.Extras.Add(new MenuEntry(() => $"Invites ({_received.All.Count})", _received.Open, () => _received.All.Count > 0));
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
            _steamAwaySince = -1;
            _received.Followed(lobby);
        }

#if DEBUG
        /// <summary>Test runs never touch Steam: they get this stand-in, or nothing.</summary>
        internal static ISteamApi? Fake;

        internal static bool InLobby => _lobby != null && _lobby.Id != 0;

        /// <summary>The Steam lobby this game is in, 0 = none.</summary>
        internal static ulong LobbyId => _lobby?.Id ?? 0;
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
            _api.InviteReceived = OnInvite;
            Plugin.Log.LogInfo("[Steam] Ready for invites.");
            return true;
        }

        /// <summary>For NetManager, when a session starts; target is null for a host. Returns null
        /// if this session does not use Steam.</summary>
        internal static SteamTransport? CreateTransport(JoinTarget? target)
        {
            _transport = null;
            _friends = null;
            _guest = false;
            if (!Ready()) return null;
            if (target != null && target.Kind != JoinKind.SteamHost)
            {
                if (target.Kind == JoinKind.Direct) _lobby!.Leave();
                return null;
            }
            _guest = target != null;
            if (!_guest) _lobby!.Leave(); // someone else's, kept from an earlier session
            _friends = _guest ? null : new InviteList(_api!, _lobby!, MakeLobby, name => PlayerNames.Clean(name), Notice);
            _lobby!.Remade = _friends == null ? (Action?)null : _friends.OnNewLobby;
            return _transport = new SteamTransport(_api!, _lobby!);
        }

        private static void Tick()
        {
            _titleSeen |= TitleScreenPatch.IsQuiet;
            if (!Ready()) return;
            // Packets first: a host's last words must not be lost to the news that it left the lobby.
            _transport?.Poll();
            _lobby!.Tick();
            // A line that broke a moment ago: whether the way back begins is decided later in this frame (PumpStages.DropsAndNotices).
            bool comesBack = ReconnectFlow.Active || NetManager.DroppedUnexpectedly;
            bool nothingToLeave = _lobby.Id == 0 || _lobby.Busy || NetManager.State != ConnectionState.Idle;
            if (_keep.IsOver(nothingToLeave, comesBack, Clock.ElapsedMilliseconds)) _lobby.Leave();
            _friends?.Send();
            if (_received.Unseen && LobbyScreen.MayOpenByItself) _received.Open();
            FollowInvite();
            LogRoute();
        }

        // ── Hosting ──────────────────────────────────────────────────────────

        /// <summary>This player hosts, and Steam is there to invite with.</summary>
        internal static bool CanInvite => NetManager.IsHost && _transport != null;

        /// <summary>For the lobby's window: why nobody can be invited at the moment, or null.</summary>
        internal static string? Trouble =>
            !CanInvite ? null : !_api!.Connected ? InviteList.AwayShort : _lobby!.Lost ? InviteList.LostShort : null;

        /// <summary>The own list of friends, while the player chooses in it (LobbyScreen draws it).</summary>
        internal static InviteList? OpenList => CanInvite && _friends != null && _friends.IsOpen ? _friends : null;

        /// <summary>Opens Steam's own window, where the player picks friends. Without the Steam Overlay, which a game
        /// that Steam did not start has not, our own list.</summary>
        internal static void InviteFriends()
        {
            if (!CanInvite) return;
            if (!_api!.OverlayEnabled)
            {
                Plugin.Log.LogInfo("[Steam] No overlay in this game: the own list of friends opens.");
                _friends!.Open();
                return;
            }
            if (_lobby!.Lost)
            {
                Notice(_api.Connected ? InviteList.LobbyLost : InviteList.NotConnected);
                return;
            }
            if (_lobby.Busy) return;
            if (_lobby.Owned)
            {
                if (_lobby.Inside) OpenWindow();
                else Notice(InviteList.NotConnected);
                return;
            }
            MakeLobby(failure =>
            {
                if (failure == null) OpenWindow();
                else Notice(InviteList.NoLobby);
            });
        }

        private static void MakeLobby(Action<string?> done)
        {
            var target = new JoinTarget { Kind = JoinKind.SteamHost, SteamId = _api!.Self };
            _lobby!.Create(target, failure =>
            {
                Plugin.Log.LogInfo($"[Steam] Lobby created: {failure ?? "yes"}");
                done(failure);
            });
        }

        private static void OpenWindow()
        {
            Plugin.Log.LogInfo("[Steam] Invite window opened.");
            _friends?.WindowOpened();
            _lobby!.OpenInviteWindow();
        }

        // ── Joining ──────────────────────────────────────────────────────────

        /// <summary>The invites to choose from, while their window is wanted.</summary>
        internal static ReceivedInvites? Received => _received.IsOpen && _received.All.Count > 0 ? _received : null;

        // At the title screen a window asks at once (Tick). Otherwise only a line: nobody is taken out of a game or a menu.
        private static void OnInvite(ulong friend, ulong lobby)
        {
            if (lobby == _lobby!.Id && NetManager.State != ConnectionState.Idle) return; // we play in it
            if (!_received.Add(friend, lobby, PlayerNames.Clean(_api!.NameOf(friend)))) return;
            Plugin.Log.LogInfo("[Steam] A friend's invite has come.");
            if (Received == null && !LobbyScreen.MayOpenByItself)
                Notice($"{_received.All[0].Name} invites you. The invite waits on the title screen.");
        }

        /// <summary>The player chose it in our window: from here on the same way as by Steam's own.</summary>
        internal static void Accept(ReceivedInvites.Invite invite)
        {
            Plugin.Log.LogInfo("[Steam] An invite was accepted in our own window.");
            Follow(invite.Lobby);
        }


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

            if (!_api!.Connected)
            {
                // No lobby can be asked for now. The invite is not used up by that; for a while it waits by itself.
                if (_steamAwaySince < 0)
                {
                    _steamAwaySince = Clock.ElapsedMilliseconds;
                    Notice(InviteList.InviteWaits);
                }
                if (Clock.ElapsedMilliseconds - _steamAwaySince < WaitForSteamMs) return;
                _invited = 0;
                _steamAwaySince = -1;
                PumpStages.TellAtTitle(InviteList.InviteNotNow);
                return;
            }
            _steamAwaySince = -1;

            ulong lobby = _invited;
            _invited = 0;
            ReconnectFlow.Stop(); // the invite is the newer wish
            if (NetManager.State != ConnectionState.Idle) NetManager.Disconnect(); // nobody has joined it
            Notice("Joining your friend...");
            _lobby.Join(lobby, failure =>
            {
                var target = failure == null ? _lobby.ReadTarget() : null;
                Plugin.Log.LogInfo($"[Steam] Lobby joined: {failure ?? "yes"}, target: {(target == null ? "none" : target.Describe())}");
                if (NetManager.State != ConnectionState.Idle) return; // the player started something else
                if (target == null)
                {
                    _lobby.Leave();
                    PumpStages.TellAtTitle(_api!.Connected ? "This invite no longer works. Ask your friend for a new one." : InviteList.InviteNotNow);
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
            _friends = null;
            _guest = false;
            _routeLogAt = -1;
            _keep = new LobbyKeep(); // the time for the goodbye counts from here
            if (_lobby != null && _lobby.Owned) _lobby.Leave(); // a guest leaves in Tick (LobbyKeep)
        }

        /// <summary>The game is closing. Nothing may call Steam afterwards.</summary>
        internal static void Quit()
        {
            _quitting = true;
            _friends = null;
            var lobby = _lobby;
            _api = null;
            _lobby = null;
            try { lobby?.Leave(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Steam] Leaving the lobby failed: {e.Message}"); }
        }

        private static void Notice(string text)
        {
            try { GameUI.BroadcastNoticeMessage(text); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Steam] Could not show a notice: {e.Message}"); }
        }
    }
}

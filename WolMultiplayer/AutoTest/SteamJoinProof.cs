#if DEBUG
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Joining a friend through Steam, with LoopbackSteam in Steam's place: no Steam call is made.
    //   steam-invite     the guest's game is running when the invite is accepted. Before that the host, alone in its
    //                    lobby, loses the connection to Steam for a moment, and with it the lobby: its window must say so,
    //                    and a new lobby has to come by itself (lobby-again). The guest then follows the invite to
    //                    the old one, while Steam is away on its side: that has to wait, and then say that it no longer
    //                    works. Later its line drops, and ReconnectFlow has to bring it back through Steam.
    //   steam-start      the invite comes on the command line, as when Steam starts the game. The
    //                    scenario hands it over at the title screen: that the mod reads the real
    //                    command line at the start is not covered.
    //   steam-no-overlay the host's game has no Steam Overlay: it invites its friend from our own list.
    //                    The friend accepts in our own window, and then in Steam's as well: it must join once.
    //   steam-mixed-3p   one guest comes through Steam and one by address, into the same game.
    // Everybody then plays in the hub, and the Steam guest leaves in an orderly way: also the lobby (lobby-left; without the fix it stays for five minutes),
    // and the host reads that it left, not that its line broke (goodbye-read). In steam-start it is the host who leaves: its guest must
    // read that, not dial again, and be out of the lobby as well.
    // UDP only: the stand-in listens on the TCP port of the lane.
    [Scenario("steam-invite", Running)]
    [Scenario("steam-start", Started)]
    [Scenario("steam-no-overlay", NoOverlay)]
    [Scenario("steam-mixed-3p", Mixed)]
    internal sealed class SteamJoinProof : IAutoTestScenario
    {
        private const int Running = 0, Started = 1, Mixed = 2, NoOverlay = 3;

        private enum Phase { Title, Row, SteamAway, Invite, DeadInvite, Join, Hub, Play, Rejoin, GoodBye, HostLeaves, Done }

        private const string DeadInviteText = "This invite no longer works";
        private const float TitleTimeoutSec = 120f;
        private const float JoinTimeoutSec = 150f;
        private const float HubTimeoutSec = 210f;
        private const float StepTimeoutSec = 60f;
        private const float RetrySec = 5f;
        private const float AwaySec = 2f;       // how long Steam is away
        private const float PictureSec = 6f;    // until the picture of it has been taken
        private const float PlaySec = 12f;
        private const float StaysAwaySec = 4f;  // longer than the first automatic redial takes
        private const float HostChecksSec = 8f; // the guests act only after the host has finished its own checks

        private readonly IScenarioHost _host;
        private readonly int _mode;
        private readonly int _guests;
        private readonly bool _throughSteam; // this instance
        private readonly F4HostBootstrapper _bootstrap;
        private LoopbackSteam? _steam;
        private ulong _lobby;
        private ulong _oldLobby;   // ends while Steam is away
        private int _awayStep, _windows;
        private Phase _phase = Phase.Title;
        private float _start = -1f, _nextRetry;
        private bool _dropped, _reconnecting, _left, _wasInLobby;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public SteamJoinProof(IScenarioHost host, int mode)
        {
            _host = host;
            _mode = mode;
            _guests = mode == Mixed ? 2 : 1;
            _throughSteam = host.IsHostRole || !SaveSandbox.Folder.Contains("-i3/"); // the lane's third copy
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
        }

        private bool IsHost => _host.IsHostRole;
        private static bool InHub => SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading;
        private static ulong HostAccount => (ulong)(Plugin.AutoTestConnectPort.Value > 0
            ? Plugin.AutoTestConnectPort.Value : NetManager.Port);

        public void Tick(float now)
        {
            if (_start < 0f) _start = now;
            DebugMarkers.StatusText = "phase=" + _phase;
            _steam?.RunCallbacks();
            switch (_phase)
            {
                case Phase.Title: TickTitle(now); break;
                case Phase.Row: TickRow(now); break;
                case Phase.SteamAway: TickSteamAway(now); break;
                case Phase.Invite: TickInvite(now); break;
                case Phase.DeadInvite: TickDeadInvite(now); break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Play: TickPlay(now); break;
                case Phase.Rejoin: TickRejoin(now); break;
                case Phase.GoodBye: TickGoodBye(now); break;
                case Phase.HostLeaves: TickHostLeaves(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Finish()
        {
            _phase = Phase.Done;
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        private void TimeOut(string name, float now, float limit)
        {
            if (now - _start <= limit) return;
            _host.Fail(name, $"nothing after {limit:F0}s: state={NetManager.State} peers={NetManager.PeerSlotCount} {F4Notices.Describe()}");
            Finish();
        }

        private void TickTitle(float now)
        {
            if (!TitleScreenPatch.IsQuiet)
            {
                TimeOut("title-screen", now, TitleTimeoutSec);
                return;
            }
            F4Notices.Apply();
            if (!_throughSteam) { Enter(Phase.Join, now); return; }

            int port = !IsHost ? 0 : Plugin.AutoTestListenPort.Value > 0 ? Plugin.AutoTestListenPort.Value : NetManager.Port;
            SteamInvites.Fake = _steam = new LoopbackSteam(port) { NoOverlay = _mode == NoOverlay };
            if (IsHost)
            {
                NetManager.StartHost();
                Enter(Phase.Row, now);
                return;
            }
            _steam.Invited = lobby => _lobby = lobby;
            _steam.GoOnline(HostAccount);
            Enter(_mode == Running ? Phase.DeadInvite : Phase.Join, now);
        }

        private void TickRow(float now)
        {
            if (now - _start < 2f) return;
            // The first invite has to reach the friend: it is the one that dies with the lobby.
            if (_mode == Running && _steam!.FriendsSeen == 0) { TimeOut("friend-online", now, JoinTimeoutSec); return; }
            Check("invite-row", LobbyScreen.Choose("Invite Friends"), $"window={LobbyScreen.Current} \"{LobbyScreen.StatusText}\"");
            _nextRetry = now + RetrySec;
            Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=invite-row");
            Enter(_mode == Running ? Phase.SteamAway : Phase.Invite, now);
        }

        // The host is alone in its lobby, so the lobby ends as Steam loses it.
        private void TickSteamAway(float now)
        {
            switch (_awayStep)
            {
                case 0:
                    _windows = _steam!.WindowsOpened;
                    if (_windows == 0 || SteamInvites.LobbyId == 0) { TimeOut("first-invite", now, StepTimeoutSec); return; }
                    _oldLobby = SteamInvites.LobbyId;
                    _steam.Offline = true;
                    break;
                case 1:
                    if (now - _start < AwaySec) return;
                    SteamInvites.InviteFriends();
                    Check("steam-away-told", LobbyScreen.StatusText.Contains(InviteList.AwayShort) && F4Notices.ContainsSub(InviteList.NotConnected) && _steam!.WindowsOpened == _windows,
                        $"\"{LobbyScreen.StatusText}\", Steam's window opened {_steam!.WindowsOpened - _windows} times meanwhile");
                    Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=steam-away");
                    break;
                case 2:
                    if (now - _start < PictureSec) return;
                    _steam!.Offline = false;
                    break;
                default:
                    if (SteamInvites.LobbyId == _oldLobby || SteamInvites.LobbyId == 0) { TimeOut("lobby-again", now, StepTimeoutSec); return; }
                    if (now - _start < AwaySec) return; // the window has been drawn again
                    Check("lobby-again", _steam!.OwnLobbies == 1 && !LobbyScreen.StatusText.Contains(InviteList.AwayShort) && !LobbyScreen.StatusText.Contains(InviteList.LostShort),
                        $"a new one by itself, {_steam.OwnLobbies} in all, \"{LobbyScreen.StatusText}\"");
                    Check("old-invites-told", F4Notices.ContainsSub(InviteList.OldInvites), F4Notices.Describe());
                    Enter(Phase.Invite, now);
                    return;
            }
            _awayStep++;
            _start = now;
        }

        // Chooses the line until the guest was named in the window, like a player waiting for a friend.
        private void TickInvite(float now)
        {
            if (NetManager.PeerSlotCount >= _guests) { Enter(Phase.Join, now); return; }
            if (now >= _nextRetry)
            {
                _nextRetry = now + RetrySec;
                if (_mode != NoOverlay) SteamInvites.InviteFriends();
                else if (LobbyScreen.Current == LobbyScreen.View.Friends) LobbyScreen.Choose("Test Friend"); // there once the guest is online
            }
            TimeOut("joined", now, JoinTimeoutSec);
        }

        // The host's first lobby, which has ended; the invite to the second one tells us so. Steam is away here as we follow the first.
        private void TickDeadInvite(float now)
        {
            if (_lobby == 0) { TimeOut("invite-arrives", now, JoinTimeoutSec); return; }
            if (_oldLobby == 0) _oldLobby = _lobby;
            if (_lobby == _oldLobby) { TimeOut("new-invite-arrives", now, JoinTimeoutSec); return; }
            if (_awayStep == 0)
            {
                _awayStep = 1;
                _start = now;
                _steam!.Offline = true;
                _steam.AcceptInvite(_oldLobby);
            }
            if (_awayStep == 1)
            {
                if (now - _start < AwaySec) return;
                Check("invite-waits", F4Notices.ContainsSub(InviteList.InviteWaits) && !F4Notices.ContainsSub(DeadInviteText), F4Notices.Describe());
                _steam!.Offline = false;
                _awayStep = 2;
            }
            if (F4Notices.ContainsSub(DeadInviteText))
            {
                Check("dead-invite-told", NetManager.State == ConnectionState.Idle, DeadInviteText);
                Enter(Phase.Join, now);
            }
            else TimeOut("dead-invite-told", now, StepTimeoutSec);
        }

        private void TickJoin(float now)
        {
            if (F4Mesh.Joined(IsHost, _guests))
            {
                if (IsHost)
                {
                    int steam = 0;
                    for (int slot = 1; slot <= _guests; slot++)
                        if (NetManager.ConnIdOfSlot(slot) >= SteamTransport.FirstConnId) steam++;
                    Check("joined", steam == 1, $"{_guests} guests, {steam} through Steam");
                    if (_mode == NoOverlay)
                        Check("invited-from-own-list", _steam!.InvitesSent.Count == 1 && _steam.WindowsOpened == 0,
                            $"{_steam.InvitesSent.Count} invites, Steam's window opened {_steam.WindowsOpened} times");
                    else Check("invite-window", _steam!.WindowsOpened > 0, $"opened {_steam.WindowsOpened} times");
                }
                else
                {
                    Check("joined", SteamInvites.IsGuest == _throughSteam, $"slot {NetManager.OwnSlot}, Steam: {SteamInvites.IsGuest}");
                    PatchStopCheck.Guest(_host);
                }
                Enter(Phase.Hub, now);
                return;
            }
            if (!IsHost && !_throughSteam && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + RetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (!IsHost && _throughSteam && _lobby != 0)
            {
                if (_mode == NoOverlay && !LobbyScreen.Choose("Join")) { TimeOut("invite-shown", now, StepTimeoutSec); return; }
                // Once. What follows has to work by itself.
                if (_mode == Started) SteamInvites.FollowCommandLine(new[] { "WizardOfLegend.exe", "+connect_lobby", _lobby.ToString() });
                else _steam!.AcceptInvite(_lobby);
                _lobby = 0;
            }
            TimeOut("joined", now, JoinTimeoutSec);
        }

        private void TickHub(float now)
        {
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            var scripts = GameController.playerScripts;
            bool ready = InHub && scripts != null;
            for (int slot = 0; ready && slot <= _guests; slot++) ready = scripts![slot] != null;
            if (!ready) { TimeOut("hub-ready", now, HubTimeoutSec); return; }
            var gate = ScenarioGates.PollHub(_host, now, Finish);
            if (gate != Gate.Open) return;
            _host.Pass("hub-ready", $"{_guests + 1} wizards");
            Enter(Phase.Play, now);
        }

        private void TickPlay(float now)
        {
            bool stable = IsHost ? NetManager.PeerSlotCount == _guests : NetManager.IsConnected;
            if (now - _start < PlaySec && stable) return;
            Check("play-stable", stable && NetManager.LastRttMs >= 0, $"{now - _start:F0}s, {NetManager.LastRttMs} ms, peers={NetManager.PeerSlotCount}");
            _host.None("no-faults", NetManager.HandlerFaults, NetManager.MessagesRead, "messages ended in a fault");
            if (!stable) { Finish(); return; }
            Enter(_mode == Running ? Phase.Rejoin : _mode == Started ? Phase.HostLeaves : Phase.GoodBye, now);
        }

        private void TickRejoin(float now)
        {
            if (!_dropped)
            {
                if (IsHost) _dropped = !NetManager.IsSlotConnected(1);
                else if (now - _start >= HostChecksSec)
                {
                    F4HardDrop.Execute();
                    _dropped = true;
                }
                TimeOut("steam-rejoin", now, StepTimeoutSec);
                return;
            }
            bool back = IsHost ? NetManager.IsSlotConnected(1) && NetManager.ConnIdOfSlot(1) >= SteamTransport.FirstConnId
                : _reconnecting && NetManager.IsConnected && !ReconnectFlow.Active && SteamInvites.IsGuest;
            _reconnecting |= ReconnectFlow.Active;
            var scripts = GameController.playerScripts;
            if (!back || !InHub || scripts == null || scripts[0] == null || scripts[1] == null)
            {
                TimeOut("steam-rejoin", now, JoinTimeoutSec);
                return;
            }
            _host.Pass("steam-rejoin", "back through Steam after a lost connection");
            Enter(Phase.GoodBye, now);
        }

        private void TickHostLeaves(float now)
        {
            if (!_left)
            {
                _wasInLobby |= SteamInvites.InLobby;
                if (IsHost && now - _start >= HostChecksSec) HostLeftNotice.Leave(); // as Close Lobby does
                if (NetManager.State != ConnectionState.Idle) { TimeOut("host-left", now, StepTimeoutSec); return; }
                _left = true;
                _start = now;
            }
            _reconnecting |= ReconnectFlow.Active;
            if (now - _start < StaysAwaySec) return;
            float after = now - _start;
            if (!IsHost)
            {
                if (LobbyScreen.StatusText != HostLeftNotice.Text && !_reconnecting && after < StepTimeoutSec) return; // the title screen still loads
                Check("host-left", LobbyScreen.StatusText == HostLeftNotice.Text && !_reconnecting, $"\"{LobbyScreen.StatusText}\", dialled again: {_reconnecting}");
            }
            Check("lobby-left", _wasInLobby && !SteamInvites.InLobby, $"in it before: {_wasInLobby}; still in the Steam lobby {after:F1} s after the host left: {SteamInvites.InLobby}");
            Finish();
        }

        private void TickGoodBye(float now)
        {
            if (!IsHost)
            {
                if (now - _start < HostChecksSec) return;
                if (_throughSteam)
                {
                    if (!_left)
                    {
                        _left = true;
                        _wasInLobby = SteamInvites.InLobby;
                        NetManager.OrderlyExit();
                        NetManager.Disconnect();
                    }
                    // Whoever left on purpose must not be brought back.
                    bool away = NetManager.State == ConnectionState.Idle && !SteamInvites.IsGuest && !ReconnectFlow.Active;
                    if (away && now - _start < HostChecksSec + StaysAwaySec) return;
                    Check("left", away, $"state={NetManager.State} Steam={SteamInvites.IsGuest} reconnecting={ReconnectFlow.Active} " +
                                        $"{now - _start - HostChecksSec:F1} s after leaving");
                    Check("lobby-left", _wasInLobby && !SteamInvites.InLobby, $"in it before: {_wasInLobby}; still in the host's Steam lobby {now - _start - HostChecksSec:F1} s after leaving: {SteamInvites.InLobby}");
                }
                Finish();
                return;
            }
            bool steamGuest = false;
            for (int slot = 1; slot <= _guests; slot++) steamGuest |= NetManager.ConnIdOfSlot(slot) >= SteamTransport.FirstConnId;
            if (steamGuest) { TimeOut("goodbye-seen", now, StepTimeoutSec); return; }
            _host.Pass("goodbye-seen", $"{NetManager.PeerSlotCount} guests left in the game");
            Check("goodbye-read", F4Notices.ContainsSub(" left the game."), F4Notices.Describe());
            Finish();
        }
    }
}
#endif

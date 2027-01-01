#if DEBUG
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // lobby-ready-start (2 or 3 instances): the lobby window from hosting to the start of a game,
    // driven through the window's own lines.
    //   host-alone    hosting opens the window; nobody is there, so the game cannot be started
    //   ready-meanwhile  (2p) the guest comes and chooses Ready while the host's game stands still, all within one of its frames: the host reads it all the
    //                 same, and it is taken back. Without the fix (the guest says it again, Lobby.OnMessage) the host reads "not ready" for good
    //   who-is-in     every window lists everybody; the guests' latency is known
    //   all-ready     the guests choose Ready: the host reads "Everyone is ready."
    //   not-ready     (2p) they take it back: the host sees it
    //   started       the host starts, in 2p although nobody is ready; all arrive in the hub and the window is gone
    //   ready-cleared (3p) nobody counts as ready any more, and the guests know that the host plays
    //   host-plays    (2p, guest) it knows that the host plays; nobody was ready, so nothing is cleared
    // lobby-close: after who-is-in the host closes the lobby.
    //   closed        the host is back at the title menu, the guest reads that the host left
    // lobby-early-guest: the guest has all its patches and dials as the host, which has just begun to host, has 1000 parts left (StartTogether.CallsAt).
    //   patches-go-on   the host still had many to put in as the guest was there: no frame does them all (PatchQueue.Share), and the guest stays in. Without it one frame of
    //                   seconds. Then who-is-in and started, as above. Versus begins from the same window, after this
    [Scenario("lobby-ready-start", 1)]
    [Scenario("lobby-ready-start-3p", 2)]
    [Scenario("lobby-close", Closing + 1)]
    [Scenario("lobby-early-guest", Early + 1)]
    internal sealed class LobbyProof : IAutoTestScenario
    {
        private enum Step { Boot, Alone, Going, Join, Meanwhile, Ready, NotReady, Start, Hub, Close, Cleared, Play, Done }

        private const int Closing = 10, Early = 20;
        private const int LeastLeft = 300; // of about 1900 parts
        private const float LimitSec = 120f;
        private const float DialSec = 5f;
        private const float ShowSec = 3f; // a state has to last this long
        private const float SpawnSec = 10f;
        private const float PlaySec = 10f;
        private const int StandsMs = 100, LongestStandMs = 4000; // a guest gives up on a silent host after 5 s
        private const string Come = "come", Undone = "undone";
        // What the host tells the guests: get ready, take the picture, take it back.
        private const string GetReady = "ready", AllReady = "all-ready", Undo = "undo";

        private readonly IScenarioHost _host;
        private readonly int _guests;
        private readonly bool _closing, _early;
        private bool _acted;
        private int _leftThen = -1; // of the host's patches, as the guest was there
        private readonly F4HostBootstrapper _boot;
        private readonly StageFile _file = new StageFile("lobby");
        private readonly StageFile _said = new StageFile("lobby-said"); // written by the guest, as it has chosen Ready
        private readonly StageFile _here = new StageFile("lobby-here"); // written by the guest once it could connect at once, every second: the host may clear it only after the first

        private Step _step = Step.Boot;
        private float _start, _nextDial, _doneAt = -1f, _pictureAt = -1f;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public LobbyProof(IScenarioHost host, int arg)
        {
            _host = host;
            _guests = arg % Closing;
            _closing = arg / Closing == 1;
            _early = arg / Closing == 2;
            _boot = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            if (!IsHost) return;
            _file.Clear();
            _said.Clear();
            _here.Clear();
        }

        private bool IsHost => _host.IsHostRole;
        private bool Meanwhile => _guests == 1 && !_closing && !_early;
        private static bool InLobby => LobbyScreen.Current == LobbyScreen.View.Lobby;

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "step=" + _step;
            if (_early) FirstPictures.Note(_host);
            switch (_step)
            {
                case Step.Boot:
                    if (!TitleScreenPatch.IsQuiet) return;
                    if (_early) { BootEarly(now); return; }
                    if (IsHost) NetManager.StartHost();
                    Enter(IsHost ? Step.Alone : Step.Join, now);
                    break;
                case Step.Alone:
                    // A guest may be quicker than the window.
                    if (InLobby && NetManager.PeerSlotCount == 0 && LobbyScreen.Choose("Start Adventure"))
                    {
                        _host.Fail("host-alone", "the game could be started without guests");
                        Finish();
                        return;
                    }
                    Await("host-alone", InLobby, Step.Join, now);
                    break;
                case Step.Going:
                    if (NetManager.IsConnected && _leftThen < 0) _leftThen = Plugin.PatchesLeft < 0 ? int.MaxValue : Plugin.PatchesLeft;
                    if (_leftThen < 0 || Plugin.PatchesLeft != 0) { Limit("patches-go-on", now, PatchState); return; }
                    string how = $"{_leftThen} parts were left as the guest was there, the last ones {Plugin.PatchedWhere}; longest frame {Plugin.LongestPatchWorkMs:F0} ms of work " +
                                 $"(limit {PatchStopCheck.LimitMs:F0}), {Plugin.LongestPatchFrameMs:F0} ms by the clock";
                    if (_leftThen < LeastLeft) _host.Fail("patches-go-on", "nothing was tested: the guest came too late; " + how);
                    else if (!NetManager.IsConnected) _host.Fail("patches-go-on", "the guest is gone; " + how);
                    else if (Plugin.LongestPatchWorkMs > PatchStopCheck.LimitMs) _host.Fail("patches-go-on", how);
                    else _host.Pass("patches-go-on", how);
                    Enter(Step.Join, now);
                    break;
                case Step.Join:
                    if (Meanwhile && !_acted) { ComeMeanwhile(now); return; }
                    if (!IsHost) Dial(now);
                    Await("who-is-in", InLobby && EverybodyListed(), _closing ? Step.Close : _early ? Step.Start : Meanwhile ? Step.Meanwhile : Step.Ready, now, "lobby");
                    break;
                case Step.Meanwhile:
                    if (IsHost)
                    {
                        if (_file.Read() == Undone) { Await("ready-taken-back", ReadyCount() == 0, Step.Ready, now); return; }
                        if (!Held(ReadyCount() == 1, now)) { Limit("ready-meanwhile", now); return; }
                        _host.Pass("ready-meanwhile", Describe());
                        _file.Write(Undone);
                        return;
                    }
                    if (_file.Read() == Undone && Lobby.OwnReady) LobbyScreen.Choose("Cancel Ready");
                    Await("ready-taken-back", !Lobby.OwnReady && ReadyCount() == 0, Step.Ready, now);
                    break;
                case Step.Ready: TickReady(now); break;
                case Step.NotReady:
                    if (!IsHost && Lobby.OwnReady) LobbyScreen.Choose("Cancel Ready");
                    bool nobody = IsHost ? ReadyCount() == 0 && LobbyScreen.StatusText.StartsWith("Not everyone") : !Lobby.OwnReady;
                    if (!Held(nobody, now)) { Limit("not-ready", now); return; }
                    Await("not-ready", true, Step.Start, now);
                    break;
                case Step.Start:
                    if (IsHost && !LobbyScreen.Choose("Start Adventure"))
                    {
                        _host.Fail("started", "the host could not start: " + Describe());
                        Finish();
                        return;
                    }
                    Enter(Step.Hub, now);
                    break;
                case Step.Close: TickClose(now); break;
                case Step.Hub:
                    Await("started", SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading
                                     && !LobbyScreen.IsOpen, Step.Cleared, now);
                    break;
                case Step.Cleared when _guests == 1:
                    if (IsHost) Enter(Step.Play, now);
                    else Await("host-plays", Lobby.HostPlaying, Step.Play, now);
                    break;
                case Step.Cleared:
                    Await("ready-cleared", ReadyCount() == 0 && !Lobby.OwnReady && (IsHost || Lobby.HostPlaying), Step.Play, now);
                    break;
                case Step.Play: TickPlay(now); break;
            }
        }

        // The host lets a guest in on its network thread, so the guest is through with it all before the host's game has looked once.
        // Both games first put the patches of a session in (about 15 s): before that a guest does not dial, and a host with patches left goes on with them, 60 ms of each frame, once
        // somebody connects. A guest's patches begin only as the player types an address, so that is what it does here.
        private void ComeMeanwhile(float now)
        {
            if (!IsHost)
            {
                if (_file.Read() != Come)
                {
                    Typing(Plugin.PatchesLeft != 0);
                    if (Plugin.PatchesLeft == 0) _here.Write(((int)now).ToString());
                    Limit("host-stands", now, PatchState);
                    return;
                }
                Dial(now);
                if (!NetManager.IsConnected || !InLobby || !LobbyScreen.Choose("Ready")) { Limit("ready-chosen", now); return; }
                _said.Write(Come);
                _acted = true;
                return;
            }
            // Its game may still be starting, and the host cannot stand still for as long as that takes.
            if (_here.Read() == "" || Plugin.PatchesLeft != 0 || !StartTogether.HasSaidSo) { Limit("guest-is-here", now, $"the guest wrote \"{_here.Read()}\", {PatchState}"); return; }
            _acted = true;
            _file.Write(Come);
            int stood = 0;
            string said = StageFile.PathOf("lobby-said");
            for (; !System.IO.File.Exists(said) && stood < LongestStandMs; stood += StandsMs) LaneLink.Nap(StandsMs);
            LaneLink.Nap(StandsMs); // the word is on its way
            if (System.IO.File.Exists(said)) _host.Pass("host-stood", $"for {stood + StandsMs} ms, and the guest chose Ready meanwhile");
            else { _host.Fail("host-stood", $"the guest did not choose Ready within {stood} ms"); Finish(); }
        }

        // A guest puts its patches in as the player types an address. The host begins with its own only as it hosts.
        private void BootEarly(float now)
        {
            if (_start <= 0f) _start = now;
            if (IsHost)
            {
                if (_here.Read() == "") { Limit("guest-is-ready", now); return; }
                if (NetManager.State == ConnectionState.Idle) NetManager.StartHost();
                if (!StartTogether.MayCall) { Limit("guest-is-called", now, PatchState); return; }
                _file.Write(Come);
                Enter(Step.Going, now);
                return;
            }
            Typing(Plugin.PatchesLeft != 0);
            if (Plugin.PatchesLeft == 0) _here.Write(((int)now).ToString());
            if (Plugin.PatchesLeft != 0 || _file.Read() != Come) { Limit("host-hosts", now, PatchState); return; }
            Enter(Step.Join, now);
        }

        internal static void Typing(bool on) => HarmonyLib.AccessTools.Field(typeof(TitleScreenPatch), "_editingIp").SetValue(null, on);
        private static string PatchState => Plugin.PatchesLeft < 0 ? "the own patches have not begun" : $"{Plugin.PatchesLeft} own patches left";

        private void TickReady(float now)
        {
            if (IsHost)
            {
                if (now - _start < Picture.HoldSec) return; // the picture of the lobby
                if (_pictureAt < 0f)
                {
                    _file.Write(GetReady);
                    if (!Held(LobbyScreen.StatusText == "Everyone is ready.", now)) { Limit("all-ready", now); return; }
                    _pictureAt = now;
                    Picture.Take(AllReady);
                }
                _file.Write(now - _pictureAt < Picture.HoldSec ? AllReady : Undo);
                if (_file.Read() == Undo) Await("all-ready", true, AfterReady, now);
                return;
            }
            string stage = _file.Read();
            if (stage.Length > 0 && !Lobby.OwnReady && stage != Undo && stage != Undone) LobbyScreen.Choose("Ready");
            if (stage == AllReady && _pictureAt < 0f) { _pictureAt = now; Picture.Take(AllReady); }
            Await("all-ready", stage == Undo, AfterReady, now);
        }

        // Three players start while everybody is ready, two although nobody is.
        private Step AfterReady => _guests > 1 ? Step.Start : Step.NotReady;

        private void TickClose(float now)
        {
            if (IsHost && !_acted)
            {
                if (now - _start < Picture.HoldSec) return; // the picture, and the guest has to see the list
                _acted = true;
                if (!LobbyScreen.Choose("Close Lobby"))
                {
                    _host.Fail("closed", "no way to close the lobby: " + Describe());
                    Finish();
                    return;
                }
            }
            bool closed = NetManager.State == ConnectionState.Idle && !ReconnectFlow.Active
                && (IsHost ? !LobbyScreen.IsOpen
                           : LobbyScreen.Current == LobbyScreen.View.Message && LobbyScreen.StatusText == HostLeftNotice.Text);
            if (!Held(closed, now)) { Limit("closed", now); return; }
            _host.Pass("closed", Describe());
            Finish();
        }

        // The wizards appear, so that the run ends like any other.
        private void TickPlay(float now)
        {
            if (IsHost && now - _start > SpawnSec && !_boot.PumpRejoin(now)) { Finish(); return; }
            int wizards = 0;
            for (int slot = 0; slot <= _guests; slot++)
                if (GameController.playerScripts[slot] != null) wizards++;
            if (!Held(wizards == _guests + 1, now, PlaySec)) { Limit("wizards", now); return; }
            _host.Pass("wizards", $"{wizards} in the hub");
            Finish();
        }

        private void Dial(float now)
        {
            if (NetManager.State != ConnectionState.Idle || now < _nextDial) return;
            _nextDial = now + DialSec;
            NetManager.StartClient(Plugin.HostIP.Value);
        }

        private bool EverybodyListed()
        {
            List<LobbyPlayer> players = Lobby.Players();
            if (players.Count != _guests + 1) return false;
            foreach (LobbyPlayer player in players)
                if (player.Slot != 0 && player.RttMs < 0) return false;
            return true;
        }

        private static int ReadyCount() => Lobby.Players().FindAll(player => player.Ready).Count;

        // True once the state has lasted a while.
        private bool Held(bool state, float now, float sec = ShowSec)
        {
            if (!state) _doneAt = -1f;
            else if (_doneAt < 0f) _doneAt = now;
            return state && now - _doneAt >= sec;
        }

        private void Enter(Step step, float now)
        {
            _step = step;
            _start = now;
            _doneAt = -1f;
        }

        private void Await(string check, bool done, Step next, float now, string? picture = null)
        {
            if (!done) { Limit(check, now); return; }
            _host.Pass(check, Describe());
            if (picture != null) Picture.Take(picture);
            Enter(next, now);
        }

        private void Limit(string check, float now, string more = "")
        {
            if (now - _start <= LimitSec) return;
            _host.Fail(check, $"not within {LimitSec:F0}s: {Describe()} {more}");
            Finish();
        }

        private string Describe()
        {
            string text = $"scene={SceneManager.GetActiveScene().name} window={LobbyScreen.Current} \"{LobbyScreen.StatusText.Replace('\n', ' ')}\"";
            foreach (LobbyPlayer player in Lobby.Players())
                text += $" [{player.Slot}: ready={player.Ready} away={player.Away} {player.RttMs} ms]";
            return text;
        }

        private void Finish()
        {
            _step = Step.Done;
            _host.Finish();
        }
    }
}
#endif

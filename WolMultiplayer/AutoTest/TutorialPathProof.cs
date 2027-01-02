#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // tutorial-path: museum -> wake-up room -> hub with 2 to 4 players. The host needs a fresh save
    // (-SaveProfiles "fresh,..."); guests may have any.
    //
    // One player (slot 1, or the host in tutorial-path-host) talks to the two workers who hand out
    // arcana and to the last one. Every instance checks its own screen:
    //   museum            the session is in the tutorial
    //   left-by-menu      (2 players) the guest leaves through "Title Screen" in the pause menu, its save
    //                     is as before and it can come back: guest-left on the host, back-in-museum
    //   museum-show       the guest that came back sees only its own fires of the wizard who shows fire arcs there, not the host's beside them
    //                     Without the fix: in BlowBursts.cs "private static bool IsShownEverywhere(FireArc arc) => false;"
    //   arcana-shared     every wizard got the four arcana from that one player's talks
    //   cutscene-once     the cutscene ran exactly once here
    //   wake-up           this player read both dialogues and can move again
    //   guests-free       host: the guests walked around while the host had not read anything yet
    //   late-join         -3p: slot 2 leaves in the wake-up room, dials again and lands there
    //   hub, hub-free     everybody arrives in the hub and nobody stays paused
    //   tutorial-cleared  this save will not start with the tutorial again
    //   loadout, mortal   default arcana; a deadly hit still kills
    //
    // tutorial-leave: the host chooses "Title Screen" in the museum's pause menu instead.
    //   host-menu         "Skip Tutorial" is still there as well
    //   back-in-lobby     everybody is in the lobby, still connected
    //   save-as-before    on every disk; the host's still starts with the tutorial
    //
    // tutorial-behind, tutorial-far: the way of tutorial-path, but as the guest asks for the cutscene the host does not see its wizard
    // at the last person yet, for BehindSec or FarSec.
    //   one-talk          behind: the wizard arrives in time, and the cutscene comes without another talk
    //   talked-again      far: the first request came to nothing, and the guest could talk to that person again
    // Without the fix (in TutorialSyncPatch.cs let Tick begin with "if (!_adventureStarted) return;") both stay in the museum.
    //
    // Wizards are put next to the person to talk to; talking, reading and walking use scripted input.
    [Scenario("tutorial-path")]
    [Scenario("tutorial-path-3p")]
    [Scenario("tutorial-path-host", 1)]
    [Scenario("tutorial-leave", 2)]
    [Scenario("tutorial-behind")]
    [Scenario("tutorial-far")]
    internal sealed class TutorialPathProof : IAutoTestScenario
    {
        private enum Phase { Join, Museum, GuestLeaves, HostLeaves, Talk, WakeUp, Redial, Exit, Hub, Kill, Hold, Done }

        private const string MuseumScene = "Tutorial";
        private const string WakeUpScene = "PlayerRoomTutorial";
        private const string HubScene = "Hub";
        private const string LastDialogue = "PlayerRoomTutorial-Intro1";
        private const int LateSlot = 2;
        private const int VictimSlot = 1;

        private const float PhaseTimeoutSec = 100f;
        private const float HostReadsLateSec = 10f;
        private const float MovedUnits = 0.5f;
        private const float BehindSec = 1f, FarSec = 7f; // less and more than LastTalk.WaitSec

        private readonly IScenarioHost _host;
        private readonly bool _isHost;
        private readonly int _talker;
        private readonly int _players;
        private readonly bool _withLateJoin;
        private readonly bool _guestLeaves; // through the museum's pause menu
        private readonly bool _hostLeaves;
        private readonly bool _behind, _far; // the host's copy of the talker
        private PauseMenuChoice? _menu;
        private string _saved = "";
        private bool _guestLeft, _confirmed;
        private readonly F4HostBootstrapper _bootstrap;

        private Phase _phase = Phase.Join;
        private float _phaseStart = -1f;
        private float _nextDial;
        private float _since = -1f;       // how long the current condition holds
        private float _nextPlacement;
        private bool _arcanaSeen;
        private bool _firstDialogueSeen;
        private bool _redialed;
        private bool _atTitle;
        private bool _guestsFreeSeen;
        private bool _struck;

        // Host: where each guest's wizard stood, and whether it has walked since.
        private readonly Vector2?[] _stood = new Vector2?[NetManager.MaxSlots];
        private readonly bool[] _moved = new bool[NetManager.MaxSlots];
        private bool _lateLeft, _lateBack;

        // museum-show, since this guest was at the title screen: the host's blows of fire that it was told of, and the fires that its own screen made.
        private static int _toldOfFire, _ownFires;

        // Scripted input for this frame.
        private string? _tap;
        private bool _walk;
        private string? _down;
        private float _nextTap;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public TutorialPathProof(IScenarioHost host, int arg)
        {
            _host = host;
            _isHost = host.IsHostRole;
            _talker = arg == 1 ? 0 : 1;
            _hostLeaves = arg == 2;
            _guestLeaves = host.ScenarioName == "tutorial-path";
            _behind = host.ScenarioName == "tutorial-behind";
            _far = host.ScenarioName == "tutorial-far";
            TutorialSync.FarForSec = _behind ? BehindSec : _far ? FarSec : 0f;
            _players = 1 + Mathf.Clamp(Plugin.AutoTestExpectedClients?.Value ?? 1, 1, NetManager.MaxSlots - 1);
            _withLateJoin = host.ScenarioName == "tutorial-path-3p";
            _bootstrap = new F4HostBootstrapper(host, "started");
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            InputCapture.SetScriptedProvider(PollInput);
            if (!_guestLeaves || _isHost) return;
            _toldOfFire = _ownFires = 0;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitLooks), "Receive"), postfix: new HarmonyMethod(typeof(TutorialPathProof), nameof(ToldOfABlow)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireArc), nameof(FireArc.OnTargetHit)), postfix: new HarmonyMethod(typeof(TutorialPathProof), nameof(ArcStruck)));
        }

        private static void ToldOfABlow(HitLook __0)
        {
            if (__0.Element == (byte)ElementType.Fire) _toldOfFire++;
        }

        private static void ArcStruck(FireArc __instance)
        {
            if (__instance.parentEntity is NpcWizard) _ownFires++;
        }

        // The end of its first session has set BlowBursts.ShownForHost to 0. Nobody else makes a fire in the museum.
        private void CheckShow()
        {
            const string check = "museum-show";
            if (_ownFires == 0) _host.Fail(check, "proves nothing: the wizard of this screen's museum struck nobody");
            else _host.None(check, BlowBursts.ShownForHost, _toldOfFire, $"blows of fire of the host's museum made a second fire here, beside {_ownFires} of its own");
        }

        private static string Scene => SceneManager.GetActiveScene().name;
        private static int OwnSlot => InputCapture.LocalSlot;
        private bool IsLateJoiner => _withLateJoin && !_isHost && OwnSlot == LateSlot;

        private InputState PollInput()
        {
            var state = new InputState();
            if (_walk) state.MoveVector = new Vector2(Mathf.Repeat(Time.unscaledTime, 1.6f) < 0.8f ? 1f : -1f, 0f);
            if (_down != null)
            {
                state.ReleasedButtons.Add(_down);
                _down = null;
            }
            else if (_tap != null && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + 0.7f;
                _down = _tap;
                state.PressedButtons.Add(_tap);
                state.HeldButtons.Add(_tap);
            }
            return state;
        }

        public void Tick(float now)
        {
            if (_phaseStart < 0f) _phaseStart = now;
            _tap = null;
            _walk = false;
            switch (_phase)
            {
                case Phase.Join: TickJoin(now); break;
                case Phase.Museum: TickMuseum(now); break;
                case Phase.GuestLeaves: TickGuestLeaves(now); break;
                case Phase.HostLeaves: TickHostLeaves(now); break;
                case Phase.Talk: TickTalk(now); break;
                case Phase.WakeUp: TickWakeUp(now); break;
                case Phase.Redial: TickRedial(now); break;
                case Phase.Exit: TickExit(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Kill: TickKill(now); break;
                case Phase.Hold: if (now - _phaseStart > (_isHost ? 20f : 6f)) Finish(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
            _since = -1f;
        }

        private void Finish(float now)
        {
            Enter(Phase.Done, now);
            _host.Finish();
        }

        private void FailRun(string check, string detail, float now)
        {
            _host.Fail(check, $"{detail}; {Describe()}");
            Finish(now);
        }

        private bool TimedOut(string check, string detail, float now)
        {
            if (now - _phaseStart <= PhaseTimeoutSec) return false;
            FailRun(check, $"{detail} within {PhaseTimeoutSec:F0}s", now);
            return true;
        }

        // True once the condition has held for this long without a break.
        private bool Held(bool condition, float seconds, float now)
        {
            if (!condition) _since = -1f;
            else if (_since < 0f) _since = now;
            return condition && now - _since >= seconds;
        }

        // -- What is on this screen -----------------------------------------------------------

        private static Player? Wizard(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot >= 0 && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        private bool AllWizards(System.Func<Player, bool> check)
        {
            for (int slot = 0; slot < _players; slot++)
            {
                Player? p = Wizard(slot);
                if (p == null || p.fsm == null || !check(p)) return false;
            }
            return true;
        }

        private static bool Paused(Player p) => (p.fsm.currentStateName ?? "").Contains("Paused");

        private static bool HasDefaultLoadout(Player p) =>
            ScenarioGates.LoadoutOf(p) == ScenarioGates.DefaultLoadout;

        private string Describe()
        {
            string wizards = string.Join(" ", Enumerable.Range(0, _players).Select(slot =>
            {
                Player? p = Wizard(slot);
                return $"s{slot}=" + (p == null ? "none"
                    : $"({p.fsm?.currentStateName},{ScenarioGates.LoadoutOf(p)},{(Vector2)p.transform.position})");
            }).ToArray());
            return $"scene={Scene} loading={LoadingScreen.loading} dialogue={DialogManager.currentDialogID} {wizards}";
        }

        // -- Join, museum -----------------------------------------------------------------------

        private void TickJoin(float now)
        {
            if (Dial(now) && F4Mesh.Joined(_isHost, _players - 1))
            {
                _host.Pass("joined", _isHost ? $"{NetManager.PeerSlotCount} guests" : $"slot {OwnSlot}");
                Enter(Phase.Museum, now);
                return;
            }
            TimedOut("joined", "no session", now);
        }

        private bool Dial(float now)
        {
            if (NetManager.State != ConnectionState.Idle) return true;
            if (now >= _nextDial)
            {
                _nextDial = now + 5f;
                F4Mesh.StartOurRole(_isHost);
            }
            return false;
        }

        private void TickMuseum(float now)
        {
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(now); return; }
            WatchGuestLeave();
            // The pause lets the slower screens finish loading before anybody talks.
            if (Held(Scene == MuseumScene && !LoadingScreen.loading && AllWizards(p => true), 8f, now))
            {
                _host.Pass("museum", Describe());
                _saved = SavedOnDisk();
                Enter(_hostLeaves ? Phase.HostLeaves : _guestLeaves ? Phase.GuestLeaves : Phase.Talk, now);
                return;
            }
            TimedOut("museum", $"not everybody reached {MuseumScene}", now);
        }

        // Without the statistics, which count on.
        private static string SavedOnDisk()
        {
            string save = SaveSandbox.ReloadFromDisk();
            return save.Substring(0, save.IndexOf(" stats=", System.StringComparison.Ordinal));
        }

        private void CheckSave(string check)
        {
            string save = SavedOnDisk();
            if (save == _saved) _host.Pass(check, save);
            else _host.Fail(check, $"before: {_saved}; now: {save}");
        }

        // The guest may be quicker than this screen and leave while the host is still in Phase.Museum.
        private void WatchGuestLeave()
        {
            if (_isHost && _guestLeaves && !NetManager.IsSlotConnected(1)) _guestLeft = true;
        }

        private void TickGuestLeaves(float now)
        {
            if (_isHost)
            {
                WatchGuestLeave();
                bool back = _guestLeft && NetManager.IsSlotConnected(1) && !LoadingScreen.loading && AllWizards(p => true);
                if (!Held(back, 8f, now)) { TimedOut("guest-left", $"left={_guestLeft}, not back", now); return; }
                _host.Pass("guest-left", "and came back");
                Enter(Phase.Talk, now);
                return;
            }
            if (!_confirmed)
            {
                _menu ??= new PauseMenuChoice("pauseMenu-titleScreen", "museum-menu");
                if (!_menu.Asked(now)) { TimedOut("left-by-menu", "no way to the title screen: " + Entries, now); return; }
                _confirmed = true;
                PauseMenuChoice.Confirm();
                return;
            }
            if (!_atTitle)
            {
                bool left = Scene == "TitleScreen" && !LoadingScreen.loading && NetManager.State == ConnectionState.Idle
                    && !ReconnectFlow.Active && !LobbyScreen.IsOpen;
                if (!Held(left, 4f, now)) { TimedOut("left-by-menu", $"state={NetManager.State} reconnecting={ReconnectFlow.Active}", now); return; }
                _atTitle = true;
                _toldOfFire = _ownFires = 0;
                _host.Pass("left-by-menu", "at the title screen, no connection and no message");
                CheckSave("save-as-before");
            }
            bool here = Dial(now) && F4Mesh.Joined(false, 0) && Scene == MuseumScene && !LoadingScreen.loading && AllWizards(p => true);
            if (!Held(here, 2f, now)) { TimedOut("back-in-museum", "the guest could not join again", now); return; }
            _host.Pass("back-in-museum", Describe());
            // From the entrance, far from the last person: the host must not start the cutscene (cutscene-once, arcana-shared).
            TutorialSync.AskForCutscene();
            Enter(Phase.Talk, now);
        }

        private static string Entries => string.Join(", ", PauseMenuChoice.Entries());

        private void TickHostLeaves(float now)
        {
            if (_isHost && !_confirmed)
            {
                _menu ??= new PauseMenuChoice("pauseMenu-titleScreen", "museum-menu");
                if (!_menu.Asked(now)) { TimedOut("host-menu", "no way to the title screen: " + Entries, now); return; }
                _confirmed = true;
                if (PauseMenuChoice.Entries().Contains(TextManager.GetUIText("pauseMenu-skip"))) _host.Pass("host-menu", Entries);
                else _host.Fail("host-menu", "the tutorial cannot be skipped any more: " + Entries);
                PauseMenuChoice.Confirm();
                return;
            }
            bool lobby = Scene == "TitleScreen" && !LoadingScreen.loading && LobbyScreen.Current == LobbyScreen.View.Lobby
                && (_isHost ? NetManager.PeerSlotCount == _players - 1 : NetManager.IsConnected);
            if (!Held(lobby, 4f, now)) { TimedOut("back-in-lobby", $"window={LobbyScreen.Current} state={NetManager.State}", now); return; }
            _host.Pass("back-in-lobby", $"window={LobbyScreen.Current} state={NetManager.State}");
            CheckSave("save-as-before");
            Enter(Phase.Hold, now);
        }

        private void TickTalk(float now)
        {
            if (!_arcanaSeen && Scene == MuseumScene && AllWizards(HasDefaultLoadout))
            {
                _arcanaSeen = true;
                _since = now;
                _host.Pass("arcana-shared", Describe());
            }
            if (Scene == WakeUpScene)
            {
                if (!_arcanaSeen) _host.Fail("arcana-shared", "the museum was left without the four arcana on every wizard");
                if (_guestLeaves && !_isHost) CheckShow();
                int played = TutorialSync.CutscenesPlayed;
                if (played == 1) _host.Pass("cutscene-once", "ran once");
                else _host.Fail("cutscene-once", $"ran {played} times");
                if (_isHost && (_behind || _far))
                {
                    int asked = TutorialSync.Requests;
                    string check = _far ? "talked-again" : "one-talk", detail = $"the guest asked {asked} time(s)";
                    if (_far ? asked > 1 : asked == 1) _host.Pass(check, detail);
                    else _host.Fail(check, detail);
                }
                Enter(Phase.WakeUp, now);
                return;
            }
            if (TimedOut("arcana-shared", "the talks did not lead to the next scene", now)) return;
            if (TutorialSync.CutscenesPlayed == 0) Talk(now);
        }

        // The talker's screen talks; the host, which owns every wizard's position, puts the talker there.
        private void Talk(float now)
        {
            Player? talker = Wizard(_talker);
            if (talker == null || !(_isHost || OwnSlot == _talker)) return;

            string id = !talker.HasSkill("ShootFireArc") ? "MuseumWorker-Arcana"
                : !talker.HasSkill("ShootFireball") ? "MuseumWorker-Signature"
                : "MuseumFinalEventNpc";
            // Let every screen see the arcana before the scene changes.
            if (id == "MuseumFinalEventNpc" && (!_arcanaSeen || now - _since < 4f)) return;

            if (OwnSlot == _talker && DialogManager.dialogInProgress) { _tap = "Confirm"; return; }

            Npc? npc = SceneThings.All<MuseumNpc>().FirstOrDefault(n => n.myDialogID == id);
            if (npc == null) return;
            Vector2 spot = npc.activationTrigger != null
                ? (Vector2)npc.activationTrigger.bounds.center
                : (Vector2)npc.transform.position;
            if (((Vector2)talker.transform.position - spot).magnitude > 1.5f)
            {
                if (_isHost) Place(talker, spot, now);
            }
            else if (OwnSlot == _talker) _tap = "Interact";
        }

        private void Place(Player p, Vector2 spot, float now)
        {
            if (now < _nextPlacement) return;
            _nextPlacement = now + 1f;
            HostPlaces.Put(p, spot);
        }

        // -- Wake-up room -----------------------------------------------------------------------

        private void TickWakeUp(float now)
        {
            if (Scene != WakeUpScene) { FailRun("wake-up", "the scene changed before this player was awake", now); return; }
            if (_isHost)
            {
                if (!_bootstrap.PumpRejoin(now)) { Finish(now); return; }
                WatchGuests();
                // The host reads nothing until slot 1 has read everything and walked.
                if (now - _phaseStart < HostReadsLateSec || !_moved[1])
                {
                    TimedOut("guests-free", "slot 1 did not walk while the host was reading", now);
                    return;
                }
                if (!_guestsFreeSeen) _host.Pass("guests-free", Describe());
                _guestsFreeSeen = true;
            }

            Player? own = Wizard(OwnSlot);
            if (DialogManager.dialogInProgress)
            {
                _firstDialogueSeen = true;
                _tap = "Confirm";
            }
            var room = SceneThings.One<PlayerRoomTutorial>();
            bool awake = _firstDialogueSeen && own != null && own.fsm != null && !Paused(own)
                && !DialogManager.dialogInProgress
                && room != null && room.landingNpc != null && room.landingNpc.myDialogID == LastDialogue;
            if (Held(awake, 2f, now))
            {
                _host.Pass(_redialed ? "late-join" : "wake-up", Describe());
                if (_isHost && !_redialed) _host.Pass("interaction.PlayerRoomTutorialNpc", "talked, and everybody is free");
                if (IsLateJoiner && !_redialed)
                {
                    NetManager.OrderlyExit();
                    PumpStages.EndSessionToTitle("Test: leaving.");
                    Enter(Phase.Redial, now);
                }
                else Enter(Phase.Exit, now);
                return;
            }
            TimedOut(_redialed ? "late-join" : "wake-up", "the two dialogues did not end", now);
        }

        private void TickRedial(float now)
        {
            // A player who joins again starts at the title screen, not in the room it left.
            if (Scene == "TitleScreen" && !LoadingScreen.loading) _atTitle = true;
            if (_atTitle && now - _phaseStart >= 4f && Dial(now) && F4Mesh.Joined(false, 0) && Scene == WakeUpScene && !LoadingScreen.loading
                && NetManager.DebugRoomTransitionArrivals > 0)
            {
                _redialed = true;
                _firstDialogueSeen = false;
                Enter(Phase.WakeUp, now);
                return;
            }
            TimedOut("late-join", _atTitle ? $"not back in {WakeUpScene}" : "the title screen was not reached", now);
        }

        // Host. A guest only walks once it is awake, so walking tells that it is ready to go on.
        private void WatchGuests()
        {
            if (_withLateJoin)
            {
                bool there = NetManager.IsSlotConnected(LateSlot);
                if (!there) _lateLeft = true;
                else if (_lateLeft && !_lateBack)
                {
                    _lateBack = true;
                    _stood[LateSlot] = null;
                    _moved[LateSlot] = false;
                }
            }
            for (int slot = 1; slot < _players; slot++)
            {
                Player? p = Wizard(slot);
                if (p == null || LoadingScreen.loading) { _stood[slot] = null; continue; }
                Vector2 at = p.transform.position;
                if (_stood[slot] == null) _stood[slot] = at;
                // One step at a time: placing a wizard next to its partner is a jump, not a walk.
                float distance = (at - _stood[slot]!.Value).magnitude;
                if (distance > 3f) _stood[slot] = at;
                else if (distance > MovedUnits && NetManager.RemoteInputs[slot].MoveVector != Vector2.zero) _moved[slot] = true;
            }
        }

        private const string IntoThePortal = "a wizard is put into the portal";

        private void TickExit(float now)
        {
            if (Scene == HubScene) { Enter(Phase.Hub, now); return; }
            if (TimedOut("hub", "the hub was not reached", now)) return;
            if (!_isHost) { _walk = Scene == WakeUpScene; return; }

            WatchGuests();
            for (int slot = 1; slot < _players; slot++)
                if (!_moved[slot]) return;
            if (_withLateJoin && !_lateBack) return;

            var exit = SceneThings.One<NextLevelLoader>();
            Player? own = Wizard(0);
            if (exit == null || own == null) return;
            if (((Vector2)(own.transform.position - exit.transform.position)).magnitude > 1f)
            {
                // A guest's copy of it comes there as the floor is left, and no portal shines any more.
                Diagnostics.SyncRecorder.StepApart(IntoThePortal, more: "snd/PortalShine");
                Place(own, exit.transform.position, now);
                Diagnostics.SyncRecorder.StepOver(IntoThePortal);
            }
            else _tap = "Interact";
        }

        // -- Hub --------------------------------------------------------------------------------

        private void TickHub(float now)
        {
            if (Scene != HubScene) { FailRun("hub", "left the hub", now); return; }
            // The first visit greets each player with a dialogue on their own screen.
            if (DialogManager.dialogInProgress) _tap = "Confirm";
            bool free = !LoadingScreen.loading && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p));
            if (!Held(free, 8f, now))
            {
                TimedOut("hub-free", "somebody is still missing or paused", now);
                return;
            }
            _host.Pass("hub", Describe());
            _host.Pass("hub-free", "every wizard on this screen can move");
            if (SaveSandbox.ReloadFromDisk().StartsWith("tutorialCleared=1 ")) _host.Pass("tutorial-cleared", "saved on disk");
            else _host.Fail("tutorial-cleared", "this save would start with the tutorial again");
            if (AllWizards(HasDefaultLoadout)) _host.Pass("loadout", ScenarioGates.DefaultLoadout);
            else _host.Fail("loadout", Describe());
            Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=tutorial-hub");
            Enter(Phase.Kill, now);
        }

        private void TickKill(float now)
        {
            Player? victim = Wizard(VictimSlot);
            // The guests get time to pass their own hub checks first.
            if (_isHost && !_struck && victim != null && now - _phaseStart > 15f)
            {
                _struck = true;
                victim.health.TakeDamage(new AttackInfo { skillID = "AutoTestLethal", damage = 9999, showDamageEffect = false });
            }
            if (victim != null && victim.fsm != null && victim.fsm.currentStateName == "Dead")
            {
                _host.Pass("mortal", $"slot {VictimSlot} died from one deadly hit");
                Enter(Phase.Hold, now);
                return;
            }
            TimedOut("mortal", $"slot {VictimSlot} did not die", now);
        }
    }
}
#endif

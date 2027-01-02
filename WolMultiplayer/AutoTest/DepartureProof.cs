#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // departure (3 instances): the guest in slot 1 leaves four times, the one in slot 2 stays.
    //
    //   1. Hub, while walking. Its wizard stops at once, cannot be hurt and does not take the
    //      host's keyboard. It comes back in time and gets the same wizard.
    //   2. Hub, stays away too long. The wizard disappears on the host's and the other guest's
    //      screen, then the guest is let in like a new one.
    //   3. Versus, during a round. The wizard is gone at once, the round ends and the next ones
    //      run with slots 0 and 2. The first is won by the host, the next two by slot 2: that ends the
    //      match, although no player is in the place before, and both screens name the right winner.
    //   4. The host wants a rematch and wins its first round. Slot 1 comes back into the arena while the second one runs: it gets no wizard
    //      in that round and one in the next. Its screen is in the round as it is: number, score, no countdown, the others can be hurt,
    //      and a line says that it watches (joined-round-as-it-is). Then the next round begins there as for all (then-plays).
    //      Without the fix for that: in VersusRound.cs, TellRound, begin with "return;". Expected then: joined-round-as-it-is fails.
    //   5. The host leads all from the arena to the hub. The camera let nobody go far from the others in the arena, and everybody may again
    //      in the hub (versus-limits, on every screen). Without the fix, limits put back once and not taken off again, they stay in the hub.
    //
    // In the hub somebody has dealt with slot 1 and with the host. That still counts for slot 1 when it comes back in time, and no more for who
    // takes the place after it (dealt-with-the-newcomer). Without FloorLootSync.ForgetWizard in Departures the newcomer is taken for the one who left.
    //
    // As its wizard is taken away in step 2 and in step 3, on the host and on the other guest, it stands in Thunder Drop, whose field lies on the floor, and its health comes back, which glows:
    // both must go out with it (dark-after-hub, dark-after-round, on both screens). Without LeftLit.GoesOutWith (return at once) both fail on both.
    //
    // The host names the step in a file, so that the steps do not depend on the messages under test.
    [Scenario("departure")]
    internal sealed class DepartureProof : IAutoTestScenario
    {
        private const byte GraceSetting = 8;
        private const int LongGrace = 60, ShortGrace = 6;
        private const string Arena = "PvPArena";
        private const string Dead = "Dead";
        private const float LongLimit = 210f, StepLimit = 90f;
        private const float WalkSec = 1.5f; // not 2 s: there a run turns into a sprint, which ends in a slide
        private const float SlideSec = 1f;
        private const float StandStillSec = 2.5f; // the host walks meanwhile; see WalkSec
        private const float ShowSec = 5f; // time for the staying guest to look

        private const string Walk = "walk", Expire = "expire", Gone = "gone", Return = "return",
                             Fight = "fight", GoneInFight = "gone-in-fight", MatchEnd = "match-end", ReturnToArena = "return-to-arena", End = "end";

        private enum Phase
        {
            Boot, Join, Hub, Ready,
            HostWalk, HostStill, HostBack, HostExpire, HostShowGone, HostReturn, HostArena,
            HostFight, HostShowFight, HostRound, HostNextRound, HostMatchEnd, HostRematch, HostArenaReturn, HostJoined, HostEnd, Limits,
            Leaver, Dial, Watcher, Done,
        }

        private readonly IScenarioHost _host;
        private readonly bool _isHost;
        private readonly F4HostBootstrapper _bootstrap;
        private readonly HubRendezvous _hubReady = new HubRendezvous(2);
        private readonly StageFile _file = new StageFile("departure");

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextDial;

        // host
        private string _stage = "";
        private int _graceBefore;
        private Player? _wizard; // slot 1's, before it left
        private Vector3 _stoodAt;
        private Vector2? _guestFrom, _hostFrom;
        private const float WalkedLeast = 3f; // both walk about ten units
        private int _round;
        private bool _struck;
        private bool _confirms, _confirmHeld;
        private float _joinedAt;
        private const float WatchRoundSec = 10f; // the running round, with the guest back in the arena; it needs LooksAfterSec and its loading in that time
        private const float LooksAfterSec = 3f;  // the line comes after one second

        // guests
        private int _slot;
        private string _handled = "";
        private float _walkUntil;
        private bool _sawGone, _sawGoneInFight, _sawMatchEnd;
        private readonly HereFor _arenaStands = new HereFor();
        private bool _looked;
        private int _textsBefore;

        public string[] RequiredTags =>
            new[] { "W2A.resumed", "W2A.expired", "W2A.gone-on-guest", "W2A.versus-gap", "W2A.versus-return" };

        public string[] ResidueTags => new string[0];

        public DepartureProof(IScenarioHost host)
        {
            _host = host;
            _isHost = host.IsHostRole;
            _bootstrap = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            if (_isHost)
            {
                _file.Clear();
                _graceBefore = Settings.GetInt(GraceSetting);
                Settings.Set(GraceSetting, LongGrace);
            }
            InputCapture.SetScriptedProvider(ScriptedInput);
            Announced.Apply();
            ScriptedKeyboard.Apply();
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Departures), nameof(Departures.RemoveWizard)), prefix: new HarmonyMethod(typeof(DepartureProof), nameof(LightsUp)));
        }

        private InputState ScriptedInput()
        {
            var state = new InputState();
            if (_isHost)
            {
                // Slot 1's wizard must not follow this.
                if (_phase == Phase.HostStill) state.MoveVector = Vector2.up;
                if (_confirmHeld) state.ReleasedButtons.Add("Confirm");
                else if (_confirms)
                {
                    state.PressedButtons.Add("Confirm");
                    state.HeldButtons.Add("Confirm");
                }
                _confirmHeld = _confirms;
                _confirms = false;
                return state;
            }
            if (_phase == Phase.Ready) _hubReady.Beat(state);
            // Still walking when the connection ends.
            if (_phase == Phase.Leaver && _walkUntil > 0f) state.MoveVector = Vector2.right;
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase + " stage=" + _stage;
            if (_isHost && _stage != "") _file.Write(_stage);
            LookAtLimits();
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_isHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Ready: TickReady(now); break;
                case Phase.HostWalk: TickHostWalk(now); break;
                case Phase.HostStill: TickHostStill(now); break;
                case Phase.HostBack: TickHostBack(now); break;
                case Phase.HostExpire: TickHostExpire(now); break;
                case Phase.HostShowGone: if (now - _phaseStart > ShowSec) Stage(Return, Phase.HostReturn, now); break;
                case Phase.HostReturn: TickHostReturn(now); break;
                case Phase.HostArena: TickHostArena(now); break;
                case Phase.HostFight: TickHostFight(now); break;
                case Phase.HostShowFight: if (now - _phaseStart > ShowSec) Enter(Phase.HostRound, now); break;
                case Phase.HostRound: TickHostRound(now); break;
                case Phase.HostNextRound: TickHostNextRound(now); break;
                case Phase.HostMatchEnd: TickHostMatchEnd(now); break;
                case Phase.HostRematch: TickHostRematch(now); break;
                case Phase.HostArenaReturn: TickHostArenaReturn(now); break;
                case Phase.HostJoined: TickHostJoined(now); break;
                case Phase.HostEnd:
                    if (now - _phaseStart <= ShowSec) break;
                    GameController.LoadLevel(ScenarioGates.HubScene);
                    Enter(Phase.Limits, now);
                    break;
                case Phase.Limits: TickLimits(now); break;
                case Phase.Leaver: TickLeaver(now); break;
                case Phase.Dial: TickDial(now); break;
                case Phase.Watcher: TickWatcher(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
        }

        private void Stage(string stage, Phase phase, float now)
        {
            _stage = stage;
            _file.Write(stage);
            Enter(phase, now);
        }

        private void Finish()
        {
            if (_isHost) Settings.Set(GraceSetting, _graceBefore);
            _phase = Phase.Done;
            ScriptedKeyboard.Active = false;
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, $"{detail} (scene={Scene}, phase={_phase}, wizards={Present()})");
            Finish();
        }

        private void AbortAfter(float now, float limit, string check, string detail)
        {
            if (now - _phaseStart > limit) Abort(check, $"{detail} within {limit:F0}s");
        }

        private static string Scene => SceneManager.GetActiveScene().name;

        private static bool InGame => Scene != "InitialLoad" && Scene != "TitleScreen" && !LoadingScreen.loading;

        private static Player? Wizard(int slot)
        {
            var all = GameController.playerScripts;
            return all != null && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        private static string Present()
        {
            string slots = "";
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                if (Wizard(slot) != null) slots += slot;
            return slots;
        }

        // ---- how far the camera lets the wizards go, all ----

        private const float LimitsSec = 1f;
        private float _sceneSince;
        private string _limitsScene = "", _arenaLimits = "", _hubLimits = "";

        private static bool Unlimited(CameraController camera) =>
            camera.maxHorizontalDistBetweenPlayers == float.MaxValue && camera.maxVerticalDistBetweenPlayers == float.MaxValue && camera.teleportToOtherPlayerRange == float.MaxValue;

        // The last look in each scene counts.
        private void LookAtLimits()
        {
            CameraController camera = GameController.cameraController;
            string scene = LoadingScreen.loading || !NetManager.IsConnected || camera == null ? "" : Scene;
            if (scene != _limitsScene) { _limitsScene = scene; _sceneSince = Time.unscaledTime; }
            if (scene == "" || Time.unscaledTime - _sceneSince < LimitsSec) return;
            string limits = $"{(Unlimited(camera!) ? "none" : "some")}, {camera!.maxHorizontalDistBetweenPlayers} {camera.maxVerticalDistBetweenPlayers} {camera.teleportToOtherPlayerRange}";
            if (scene == Arena) { _arenaLimits = limits; _hubLimits = ""; }
            else if (scene == ScenarioGates.HubScene) _hubLimits = limits;
        }

        private void TickLimits(float now)
        {
            if (_limitsScene != ScenarioGates.HubScene || _hubLimits == "") { AbortAfter(now, StepLimit, "versus-limits", "not back in the hub"); return; }
            if (now - _sceneSince < (_isHost ? ShowSec : LimitsSec)) return; // the guests look first
            Check("versus-limits", _arenaLimits.StartsWith("some") && _hubLimits.StartsWith("none"), $"in the arena {_arenaLimits}; then in the hub {_hubLimits}");
            Finish();
        }

        // ---- with whom somebody has dealt, host ----

        private Npc? _dealer;

        // False: somebody has already.
        private bool DealsFirst(int slot) => (bool)AccessTools.Method(typeof(FloorLootSync), "FirstTime").Invoke(null, new object[] { Wizard(slot)!, _dealer! });

        private void Deal()
        {
            foreach (Npc npc in SceneThings.All<Npc>())
                if (_dealer == null || npc.GetInstanceID() < _dealer.GetInstanceID()) _dealer = npc;
            if (_dealer == null) { _host.Fail("deals", "nothing is tested: nobody in the hub to deal with"); return; }
            Check("deals", DealsFirst(0) & DealsFirst(1), _dealer.name + " has dealt with the host and slot 1, for the first time");
        }

        private static bool IsDead(Player wizard) => wizard.fsm != null && wizard.fsm.currentStateName == Dead;

        // ---- start, all ----

        private void TickJoin(float now)
        {
            if (!_isHost) Dial(now);
            if (F4Mesh.Joined(_isHost, 2))
            {
                _slot = NetManager.OwnSlot;
                _host.Pass("joined", _isHost ? "both guests slotted" : $"slot {_slot}");
                Enter(Phase.Hub, now);
                return;
            }
            AbortAfter(now, LongLimit, "joined", "no full session");
        }

        private void Dial(float now)
        {
            if (NetManager.State != ConnectionState.Idle || now < _nextDial) return;
            _nextDial = now + 5f;
            NetManager.StartClient(Plugin.HostIP.Value);
        }

        private void TickHub(float now)
        {
            if (_isHost && _bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (!InGame || Present() != "012")
            {
                AbortAfter(now, LongLimit, "hub", "three wizards never stood in the hub");
                return;
            }
            Gate gate = ScenarioGates.PollHub(_host, now, Finish);
            if (gate == Gate.Open) Enter(Phase.Ready, now);
        }

        private void TickReady(float now)
        {
            if (!_isHost)
            {
                if (_file.Read() == Walk) Enter(_slot == 1 ? Phase.Leaver : Phase.Watcher, now);
                else AbortAfter(now, LongLimit, "started", "the host never began");
                return;
            }
            Gate gate = _hubReady.Poll(_host, now - _phaseStart);
            if (gate == Gate.Failed) { Settings.Set(GraceSetting, _graceBefore); _phase = Phase.Done; }
            if (gate == Gate.Open) Stage(Walk, Phase.HostWalk, now);
        }

        // ---- host, hub ----

        private void TickHostWalk(float now)
        {
            Player? wizard = Wizard(1);
            if (wizard != null) _wizard = wizard;
            if (_guestFrom == null && wizard != null) _guestFrom = wizard.transform.position;
            if (NetManager.IsSlotConnected(1) || !Departures.IsAway(1))
            {
                AbortAfter(now, StepLimit, "left-walking", "slot 1 did not leave");
                return;
            }
            if (wizard == null) { Abort("left-walking", "the wizard vanished with its player"); return; }
            _stoodAt = wizard.transform.position;
            Deal();
            _host.Note("left-walking", $"slot 1 left at ({_stoodAt.x:F1},{_stoodAt.y:F1})");
            _hostFrom = Wizard(0)!.transform.position;
            SceneLook.StatMostSearches = 0;
            Enter(Phase.HostStill, now);
        }

        private void TickHostStill(float now)
        {
            Player? wizard = Wizard(1);
            if (wizard == null) { Abort("stands-still", "the wizard vanished"); return; }
            // A wizard that was running first slides to a stop, as when the key is let go.
            if (now - _phaseStart < SlideSec) { _stoodAt = wizard.transform.position; return; }
            if (now - _phaseStart < StandStillSec) return;

            Vector2 input = wizard.inputDevice.GetMoveVector();
            float moved = Vector2.Distance(wizard.transform.position, _stoodAt);
            string source = SourceOf(wizard);
            // It could have gone on as its player walked, or gone along with the host.
            float walked = Vector2.Distance(_guestFrom!.Value, _stoodAt), host = Vector2.Distance(_hostFrom!.Value, Wizard(0)!.transform.position);
            Check("stands-still", moved < 0.05f && input == Vector2.zero && source == "Remote" && walked > WalkedLeast && host > WalkedLeast,
                  $"moved {moved:F2}u after leaving, input {input}, input source {source}; walked {walked:F1}u before, the host {host:F1}u meanwhile");

            int before = wizard.health.CurrentHealthValue;
            Strike(wizard);
            bool target = GameController.allies.Contains(wizard.gameObject);
            Check("sheltered", wizard.health.CurrentHealthValue == before && !IsDead(wizard) && !target,
                  $"health {before} -> {wizard.health.CurrentHealthValue}, listed as target: {target}");
            Enter(Phase.HostBack, now);
        }

        // The harness turns real controllers off, so where the input would come from is asked directly.
        private static string SourceOf(Player wizard) =>
            AccessTools.Method(typeof(InputInjector), "SourceOf")
                .Invoke(null, new object[] { wizard.inputDevice, 0 }).ToString();

        private void TickHostBack(float now)
        {
            Player? wizard = Wizard(1);
            if (!NetManager.IsSlotConnected(1) || Departures.IsAway(1))
            {
                AbortAfter(now, StepLimit, "resumed", "slot 1 did not come back");
                return;
            }
            if (now - _phaseStart < 1f || wizard == null) return;
            if (SceneLook.StatMostSearches == 0)
            {
                AbortAfter(now, StepLimit, "told-at-one-look", "nobody told slot 1 what stands");
                return;
            }
            bool target = GameController.allies.Contains(wizard.gameObject);
            Check("resumed", ReferenceEquals(wizard, _wizard) && !wizard.health.invulnerable && target,
                  $"same wizard: {ReferenceEquals(wizard, _wizard)}, invulnerable: {wizard.health.invulnerable}, listed as target: {target}");
            if (_dealer != null) Check("dealt-with-the-returned", !DealsFirst(1), "the deal of before counts");
            // Each look through the scene is 5 to 14 ms of the host's picture. Without the fix (SceneLook.All looks by itself each time): 11 as slot 1 is told what stands.
            Check("told-at-one-look", SceneLook.StatMostSearches == 1, $"the scene was gone through {SceneLook.StatMostSearches} time(s) in one picture as slot 1 was told what stands");
            CoverageProbe.Hit("W2A.resumed");
            Settings.Set(GraceSetting, ShortGrace);
            Stage(Expire, Phase.HostExpire, now);
        }

        private void TickHostExpire(float now)
        {
            if (NetManager.IsSlotConnected(1) || Departures.IsAway(1) || Wizard(1) != null)
            {
                AbortAfter(now, StepLimit, "expired", "slot 1's wizard was not removed");
                return;
            }
            Check("expired", Present() == "02", $"wizards left: {Present()}");
            CheckDark("dark-after-hub");
            CoverageProbe.Hit("W2A.expired");
            Stage(Gone, Phase.HostShowGone, now);
        }

        private void TickHostReturn(float now)
        {
            if (!NetManager.IsSlotConnected(1) || Present() != "012")
            {
                AbortAfter(now, StepLimit, "new-wizard", "slot 1 got no new wizard");
                return;
            }
            if (now - _phaseStart < ShowSec) return; // the guest is still loading the hub
            _host.Pass("new-wizard", "let in again after the place was free");
            if (_dealer == null) _host.Fail("dealt-with-the-newcomer", "nothing is tested: the one who dealt is gone");
            else
            {
                bool host = !DealsFirst(0), newcomer = DealsFirst(1);
                Check("dealt-with-the-newcomer", host && newcomer, $"the host's deal counts: {host}; the newcomer has none: {newcomer}");
            }
            GameController.LoadLevel(Arena);
            Enter(Phase.HostArena, now);
        }

        // ---- host, versus ----

        private void TickHostArena(float now)
        {
            if (Scene == Arena && !LoadingScreen.loading && Present() == "012" && VersusRound.Live)
            {
                _host.Pass("round-live", "a round with three wizards runs");
                Stage(Fight, Phase.HostFight, now);
                return;
            }
            if (Scene == Arena && !_bootstrap.PumpRejoin(now)) { Finish(); return; }
            AbortAfter(now, StepLimit, "round-live", "no round with three wizards");
        }

        private void TickHostFight(float now)
        {
            if (NetManager.IsSlotConnected(1) || Wizard(1) != null)
            {
                AbortAfter(now, StepLimit, "out-of-round", "slot 1 is still in the round");
                return;
            }
            Check("out-of-round", Present() == "02" && !VersusRound.Over, $"wizards left: {Present()}, over: {VersusRound.Over}");
            CheckDark("dark-after-round");
            Stage(GoneInFight, Phase.HostShowFight, now);
        }

        private static readonly List<ParticleEffect> _lit = new List<ParticleEffect>();
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Plays = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");
        private static readonly AccessTools.FieldRef<Player.UseThunderDrop, ParticleEffect> FieldOf = AccessTools.FieldRefAccess<Player.UseThunderDrop, ParticleEffect>("lightningField");
        private static readonly AccessTools.FieldRef<Player, ParticleEffect> GlowOf = AccessTools.FieldRefAccess<Player, ParticleEffect>("regenEffect");

        private static void LightsUp(int __0)
        {
            _lit.Clear();
            Player? wizard = __0 == 1 ? Wizard(1) : null;
            if (wizard == null) return;
            var glow = PoolManager.GetPoolItem<ParticleEffect>("RegenEffect"); // as the game does while health comes back
            glow.followTransform = wizard.transform;
            glow.Play(40f, null, null, null, null, null, 0f, true);
            GlowOf(wizard) = glow;
            _lit.Add(glow);
            // It is gone in this very call, so nobody sees the state. A guest takes the wizard away 0.7 s after the host does (PlayerStateSync.AbsentSec), and the cast that this step
            // puts there was compared as if a player had made it (departure 2026-12-31_05-40-18).
            Diagnostics.SyncRecorder.WizardRemoved(wizard);
            wizard.fsm.ChangeState(Player.UseThunderDrop.staticID, false);
            if (wizard.fsm.currentState is Player.UseThunderDrop drop && FieldOf(drop) != null) _lit.Add(FieldOf(drop));
        }

        // Looked at right after it: a pool gives them to somebody else later.
        private void CheckDark(string name)
        {
            int on = 0;
            foreach (var effect in _lit)
                if (effect != null && Plays(effect) && effect.followTransform == null) on++;
            Check(name, _lit.Count == 2 && on == 0, $"{_lit.Count} of 2 effects were lit as the wizard was taken away, {on} still are");
        }

        // Round 1: slot 2 falls, the host wins. Rounds 2 and 3 the other way round.
        private void TickHostRound(float now)
        {
            int loser = _round == 0 ? 2 : 0, winner = 2 - loser;
            Player? victim = Wizard(loser);
            if (!_struck)
            {
                if (victim == null) { Abort("round-won", $"slot {loser} has no wizard"); return; }
                // Until the bell everybody is invulnerable.
                if (VersusRound.Live && !victim.health.invulnerable)
                {
                    Strike(victim);
                    _struck = true;
                }
            }
            int wins = WinsOf(winner);
            if (!_struck || wins < (_round == 2 ? 2 : 1))
            {
                AbortAfter(now, StepLimit, "round-won", $"round {_round + 1}: slot {winner} has {wins} wins");
                return;
            }
            _host.Pass("round-won", $"round {_round + 1} goes to slot {winner}");
            _struck = false;
            Enter(++_round < 3 ? Phase.HostNextRound : Phase.HostMatchEnd, now);
        }

        // Two wins are a match. The host may answer the question about the next one, too.
        private void TickHostMatchEnd(float now)
        {
            if (!PvpMatchEnd.PromptActive())
            {
                AbortAfter(now, StepLimit, "match-ends", $"slot 2 has {WinsOf(2)} wins and the match goes on");
                return;
            }
            _host.Pass("match-ends", "slot 2 has won it, with nobody in slot 1");
            string? wrong = Announced.WrongWinner(2);
            Check("winner-named", wrong == null, wrong ?? "slot 2");
            CoverageProbe.Hit("W2A.versus-gap");
            Stage(MatchEnd, Phase.HostRematch, now);
        }

        private void TickHostRematch(float now)
        {
            if (now - _phaseStart < ShowSec) return;
            ScriptedKeyboard.Active = true;
            if (PvpMatchEnd.PromptActive())
            {
                if (now >= _nextDial) { _nextDial = now + 1f; _confirms = true; }
            }
            else if (!VersusRound.Live && !_bootstrap.PumpRejoin(now)) { Finish(); return; }
            else if (RoundOf("02") && WinsOf(0) == 0)
            {
                ScriptedKeyboard.Active = false;
                if (!_struck) Strike(Wizard(2)!); // so that slot 1 comes back in round 2, at a score of 1-0-0
                _struck = true;
            }
            else if (RoundOf("02"))
            {
                ScriptedKeyboard.Active = false;
                _struck = false;
                _joinedAt = -1f;
                Stage(ReturnToArena, Phase.HostArenaReturn, now);
                return;
            }
            AbortAfter(now, StepLimit, "rematch", $"no new match (live={VersusRound.Live}, over={VersusRound.Over})");
        }

        // A round that runs, with exactly these wizards on their feet.
        private static bool RoundOf(string slots)
        {
            if (!VersusRound.Live || VersusRound.Over || Present() != slots) return false;
            foreach (char slot in slots)
                if (IsDead(Wizard(slot - '0')!) || Wizard(slot - '0')!.health.invulnerable) return false;
            return true;
        }

        private void TickHostArenaReturn(float now)
        {
            if (!NetManager.IsSlotConnected(1)) { AbortAfter(now, StepLimit, "back-in-arena", "slot 1 did not come back"); return; }
            if (_joinedAt < 0f) _joinedAt = now;
            if (!RoundOf("02"))
            {
                Abort("not-in-running-round", $"the round changed when slot 1 came back (live={VersusRound.Live}, over={VersusRound.Over})");
                return;
            }
            if (now - _joinedAt < WatchRoundSec) return;
            _host.Pass("not-in-running-round", $"slot 1 is back for {WatchRoundSec:F0}s and has no wizard yet");
            Strike(Wizard(0)!); // 1-0-1: a third round is needed
            Enter(Phase.HostJoined, now);
        }

        private void TickHostJoined(float now)
        {
            if (!VersusRound.Live && !_bootstrap.PumpRejoin(now)) { Finish(); return; }
            if (now - _phaseStart > 2f && RoundOf("012"))
            {
                _host.Pass("in-next-round", "slot 1 has a wizard in the next round");
                CoverageProbe.Hit("W2A.versus-return");
                Stage(End, Phase.HostEnd, now);
                return;
            }
            AbortAfter(now, StepLimit, "in-next-round", $"no round with slot 1 (live={VersusRound.Live}, over={VersusRound.Over})");
        }

        private void TickHostNextRound(float now)
        {
            if (!VersusRound.Live && !_bootstrap.PumpRejoin(now)) { Finish(); return; }
            // The old round counts as live until the arena is reset.
            if (now - _phaseStart > 2f && VersusRound.Live && !VersusRound.Over && Present() == "02" &&
                !IsDead(Wizard(0)!) && !IsDead(Wizard(2)!))
            {
                _host.Pass("next-round", "begins with slots 0 and 2");
                Enter(Phase.HostRound, now);
                return;
            }
            AbortAfter(now, StepLimit, "next-round", $"no new round (live={VersusRound.Live}, over={VersusRound.Over})");
        }

        private static int WinsOf(int slot)
        {
            var arena = PvpMatchEnd.Controller;
            var wins = arena != null
                ? AccessTools.Field(typeof(PvpController), "playerWinCounts").GetValue(arena) as int[] : null;
            return wins != null && slot < wins.Length ? wins[slot] : -1;
        }

        private static void Strike(Player wizard) =>
            wizard.health.TakeDamage(new AttackInfo { skillID = "AutoTestLethal", damage = 9999, showDamageEffect = false });

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        // ---- the guest in slot 1 ----

        private void TickLeaver(float now)
        {
            string stage = _file.Read();
            if (stage == End)
            {
                Check("returned-to-arena", _handled == Fight && Scene == Arena && Wizard(_slot) != null, $"last left at '{_handled}', now in {Scene}");
                if (!_looked) _host.Fail("joined-round-as-it-is", "this screen never showed the running round");
                string final = TextManager.GetUIText("pvp-finalRound");
                Check("then-plays", System.Array.IndexOf(NewTexts(), final) >= 0 && RoundNumber == 3 && GameUI.noticeText != VersusRound.WatchText,
                    $"round={RoundNumber} announced='{string.Join("/", NewTexts())}' line='{GameUI.noticeText}'");
                Enter(Phase.Limits, now);
                return;
            }
            bool leaveNow = stage == Walk || stage == Expire || stage == Fight;
            if (!leaveNow || stage == _handled)
            {
                AbortAfter(now, LongLimit, "left", $"still at step '{stage}'");
                return;
            }
            if (stage == Walk && _walkUntil == 0f)
            {
                _walkUntil = now + WalkSec;
                return;
            }
            if (now < _walkUntil) return;
            // The host's arena is ready first. And the arena that it leaves must not count for the look at the one it comes back into (HereFor): so it is asked for here too.
            if (stage == Fight && ArenaStandsFor(now) < 0f)
            {
                AbortAfter(now, LongLimit, "left", "its arena never stood");
                return;
            }

            _handled = stage;
            PumpStages.EndSessionToTitle("Test: leaving");
            _walkUntil = 0f;
            _host.Pass("left-" + stage, "back to the title screen");
            Enter(Phase.Dial, now);
        }

        private void TickDial(float now)
        {
            // The first time the host looks at the waiting wizard for a moment.
            bool mayReturn = _handled == Walk ? now - _phaseStart > 2f * StandStillSec + 2f : _file.Read() == (_handled == Fight ? ReturnToArena : Return);
            if (mayReturn && Scene == "TitleScreen" && !LoadingScreen.loading)
            {
                _textsBefore = Announced.Texts.Count;
                Dial(now);
            }
            if (_handled == Fight) LookAtRunningRound(now);
            if (NetManager.IsConnected && NetManager.OwnSlot >= 1 && InGame && Wizard(NetManager.OwnSlot) != null)
            {
                Check("back-after-" + _handled, NetManager.OwnSlot == _slot, $"slot {NetManager.OwnSlot}, before {_slot}");
                Enter(Phase.Leaver, now);
                return;
            }
            AbortAfter(now, LongLimit, "back-after-" + _handled, "no wizard of its own again");
        }

        private float ArenaStandsFor(float now) =>
            _arenaStands.Sec(Scene == Arena && !LoadingScreen.loading && PvpMatchEnd.Controller != null && Wizard(0) != null && Wizard(2) != null, now);

        // Back in the arena, in the middle of the rematch's second round.
        private void LookAtRunningRound(float now)
        {
            float stands = ArenaStandsFor(now);
            if (_looked || stands < LooksAfterSec) return;
            _looked = true;
            string texts = string.Join("/", NewTexts());
            int round = RoundNumber;
            bool hurt = !Wizard(0)!.health.invulnerable && !Wizard(2)!.health.invulnerable;
            Check("joined-round-as-it-is", VersusRound.Live && !VersusRound.Over && round == 2 && WinsOf(0) == 1 && WinsOf(2) == 0 && texts == "" && hurt
                                           && GameUI.noticeText == VersusRound.WatchText,
                $"live={VersusRound.Live} over={VersusRound.Over} round={round} wins={WinsOf(0)}-{WinsOf(1)}-{WinsOf(2)} announced='{texts}' " +
                $"others can be hurt={hurt} line='{GameUI.noticeText}' after {stands:F1}s");
            bool Seen(int slot)
            {
                Vector3 at = Camera.main.WorldToViewportPoint(Wizard(slot)!.transform.position);
                return at.x > 0f && at.x < 1f && at.y > 0f && at.y < 1f;
            }
            Check("sees-who-fights", VersusWatch.View.MayChoose && Seen(0) && Seen(2), $"may choose whom to watch={VersusWatch.View.MayChoose}, on the screen: {Seen(0)}, {Seen(2)}");
        }

        private static int RoundNumber => (int)AccessTools.Field(typeof(PvpController), "roundCounter").GetValue(PvpMatchEnd.Controller);

        private string[] NewTexts() => Announced.Texts.GetRange(_textsBefore, Announced.Texts.Count - _textsBefore).ToArray();

        // ---- the guest in slot 2 ----

        private void TickWatcher(float now)
        {
            string stage = _file.Read();
            if (InGame && Wizard(1) == null)
            {
                if (stage == Gone && !_sawGone)
                {
                    _sawGone = true;
                    CheckDark("dark-after-hub");
                    CoverageProbe.Hit("W2A.gone-on-guest");
                    _host.Pass("gone-on-guest", "slot 1's wizard disappeared here too");
                }
                if (stage == MatchEnd && !_sawMatchEnd && PvpMatchEnd.PromptActive())
                {
                    _sawMatchEnd = true;
                    string? wrong = Announced.WrongWinner(2);
                    Check("winner-named", wrong == null, wrong ?? "slot 2");
                }
                if (stage == GoneInFight && !_sawGoneInFight)
                {
                    _sawGoneInFight = true;
                    CheckDark("dark-after-round");
                    _host.Pass("gone-on-guest-versus", "slot 1's wizard disappeared here too");
                }
            }
            if (stage == End)
            {
                if (!_sawGone) _host.Fail("gone-on-guest", "slot 1's wizard stayed on this screen in the hub");
                if (!_sawGoneInFight) _host.Fail("gone-on-guest-versus", "slot 1's wizard stayed on this screen in versus");
                if (!_sawMatchEnd) _host.Fail("winner-named", "the match never ended on this screen");
                Enter(Phase.Limits, now);
                return;
            }
            if (!NetManager.IsConnected) { Abort("stayed", "lost the host"); return; }
            AbortAfter(now, 3f * LongLimit, "stayed", "the host never ended");
        }
    }
}
#endif

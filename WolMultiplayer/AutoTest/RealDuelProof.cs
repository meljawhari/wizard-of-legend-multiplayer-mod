#if DEBUG
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── versus-duel(-Np): THE HOLY GRAIL - organic player-like PvP combat ────
    //
    // NO SHORTCUTS, by construction:
    //   * The mod NEVER calls Health.TakeDamage / ChangeState / any game-state
    //     writer here. Every point of damage comes from real game combat
    //     (skills under pvpOn) between wizards driven EXCLUSIVELY by injected
    //     input states through the same human pipeline (scripted provider ->
    //     ChaosInputDevice prefixes -> vanilla FSM/skills).
    //   * Bots are closed-loop controllers reading only player-visible state:
    //     positions and FSM states. They run at the NEAREST living enemy and,
    //     once inside MeleeRange, alternate a held Skill0 (the basic attack's
    //     three-hit combo) with a Skill2 tap; while stunned they only tap. They stand still outside a live
    //     round: the arena bell waits until every wizard is stationary.
    //
    // OBSERVABILITY:
    //   [DUEL]      every TelemetrySec: t, HPs, FSM states, this instance's own
    //               cast count, ACTIVE JOIN PANELS (owner-reported
    //               "Press A/Space to join" windows - correlate with roster
    //               flaps and spurious MatchOvers)
    //   [DUEL-HIT]  every HP drop: victim, amount, resulting HP
    //   [DUEL-SUM]  end of fight: duration, hits, damage, own casts, winner
    //
    // RESOLUTION LAW: each of the two rounds must end with one wizard standing,
    // every other one brought from its full health to zero by hits seen here, and
    // at least MinTradedDamage of real damage. A timeout, a double knock-out, or a match-over without combat (the known signature of a roster
    // flap via join panels) FAILs with its telemetry.
    internal sealed class RealDuelProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, Rendezvous, GoArena, AwaitArena, Duel, NextRound }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;

        private const string ArenaScene = "PvPArena";
        private const float ArenaLoadTimeoutSec = 45f;

        private const float ClientDriveGoDeadlineSec = 40f;
        private const float WizardsBackTimeoutSec = 40f;
        private const float SettleSec = 1f;            // a guest sees health, "Dead" and matchOver some frames apart

        private const float BellWaitTimeoutSec = 40f;
        private const float NextRoundTimeoutSec = 45f;
        private const float TelemetrySec = 0.5f;
        private const int MinTradedDamage = 8;

        // -- Tuning ------------------------------------------------------------
        // Game data: wizards have 500 HP; a full Skill0 combo deals 8+10+12, a
        // Skill2 cast two arcs of 8. Hit stun means the bots interrupt each other.
        private const float RoundBaseSec = 60f;        // time budget of one round ...
        private const float RoundPerEnemySec = 45f;    // ... plus this per opponent
        private const float MeleeRange = 1.8f;         // stop running and attack inside this distance
        private const float FollowRange = 2.2f;        // walks on only beyond this, or it would set off and stop every other frame
        private const float MeleeHoldSec = 0.9f;       // Skill0 held this long = one three-hit combo
        private const float AttackGapSec = 0.1f;       // pause between attacks ...
        private const float AttackJitterSec = 0.15f;   // ... plus up to this much
        private const float StallSec = 1.5f;           // not getting closer for this long = blocked
        private const float StallProgress = 0.3f;      // "closer" means by at least this distance
        private const float SidestepSec = 0.6f;        // walk around the obstacle for this long
        private const string MeleeButton = "Skill0";
        private const string RangedButton = "Skill2";

        private float RoundTimeoutSec => RoundBaseSec + RoundPerEnemySec * _clients;

        private readonly IScenarioHost _host;
        private readonly int _clients;
        private int TotalPlayers => _clients + 1;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private readonly F4HostBootstrapper _boot;
        private bool _arenaLoadRequested;
        private readonly HubRendezvous _hubReady;
        private bool _guestsReady;

        private readonly System.Random _rand = new System.Random();
        private string? _heldButton;   // attack button currently down
        private float _releaseAt;
        private float _nextAttackAt;
        private bool _rangedNext;
        private bool _near;
        private int _chasing = -1;     // enemy the stall detection refers to
        private float _closest;
        private float _progressAt;
        private float _sidestepUntil;
        private float _sidestepSign = 1f;

        private float _duelT0 = -1f;
        private float _nextTelemetry;
        private int _ownCasts;
        private readonly int[] _hits = new int[NetManager.MaxSlots];
        private readonly int[] _lastHp = new int[NetManager.MaxSlots];
        private readonly int[] _totalDamage = new int[NetManager.MaxSlots];
        private readonly int[] _startHp = new int[NetManager.MaxSlots];
        private float _endedAt = -1f;
        private bool _rosterBroken;
        private int _shrinksLogged;
        private float _shrinkAt = -1f;
        private int _kills;
        private bool _sawMatchOver;
        private bool _sawTeardown;
        private bool _finished;

        public string[] RequiredTags =>
            new[]
            {
                "F6.duel.setup", "F6.duel.ready-gate", "F6.duel.drive-go",
                "F6.duel.arena-entered", "F6.duel.start", "F6.duel.telemetry",
                "F6.duel.hit", "F6.duel.resolved",
            };

        public string[] ResidueTags => new[]
        {
            "F6.duel.timeout-floor",       // fired only on no-kill timeouts
            "F6.duel.spurious-matchover",  // fired only on zero-combat match ends
        };

        public RealDuelProof(IScenarioHost host, int expectedClients = 1)
        {
            _host = host;
            _clients = Mathf.Clamp(expectedClients, 1, NetManager.MaxSlots - 1);
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            _hubReady = new HubRendezvous(_clients);
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(BotPolicy);
        }

        private int OwnSlotOrZero() => _host.IsHostRole ? 0 : NetManager.OwnSlot;

        // ── THE BOT ──────────────────────────────────────────────────────────
        private InputState BotPolicy()
        {
            var state = new InputState();

            // Rendezvous heartbeat until DriveGo arrives (host latches edges).
            if (_phase == Phase.Rendezvous && !_host.IsHostRole && !NetManager.PendingDriveGo)
            {
                _hubReady.Beat(state);
                return state;
            }

            // Only fight in a live round. Moving before the bell would keep it from ringing.
            var scripts = GameController.playerScripts;
            int me = OwnSlotOrZero();
            if (_phase != Phase.Duel || _duelT0 < 0f || scripts == null ||
                me < 0 || me >= scripts.Length || scripts[me] == null || scripts[me].fsm == null || IsDead(scripts[me]))
            {
                _heldButton = null;
                return state;
            }

            // Target: NEAREST living enemy (FFA generalization).
            Vector2 myPos = PosOf(scripts[me]);
            int foe = -1;
            float best = float.MaxValue;
            for (int i = 0; i < TotalPlayers && i < scripts.Length; i++)
            {
                if (i == me || scripts[i] == null || IsDead(scripts[i])) continue;
                float d = Vector2.Distance(myPos, PosOf(scripts[i]));
                if (d < best) { best = d; foe = i; }
            }

            float t = Time.unscaledTime;
            if (foe >= 0)
            {
                Vector2 dir = Direction(myPos, PosOf(scripts[foe]));
                state.AimVector = dir;
                _near = best <= (_near ? FollowRange : MeleeRange);
                if (!_near) state.MoveVector = Steer(dir, foe, best, t);
                else _chasing = -1;
            }

            if (_heldButton != null)
            {
                if (t < _releaseAt) state.HeldButtons.Add(_heldButton);
                else
                {
                    state.ReleasedButtons.Add(_heldButton);
                    _heldButton = null;
                    _nextAttackAt = t + AttackGapSec + (float)_rand.NextDouble() * AttackJitterSec;
                }
                return state;
            }

            string fsm = scripts[me].fsm.currentStateName;
            if (foe >= 0 && _near && t >= _nextAttackAt && (fsm == "Idle" || fsm == "Run" || fsm == "Hurt"))
            {
                _heldButton = _rangedNext ? RangedButton : MeleeButton;
                // A tap is released on the next frame. In a stun they tap again and again, as players do: the
                // stun ends at another moment on every screen, and all must agree on what the tap does.
                _releaseAt = _rangedNext || fsm == "Hurt" ? t : t + MeleeHoldSec;
                _rangedNext = !_rangedNext;
                _ownCasts++;
                state.PressedButtons.Add(_heldButton);
                state.HeldButtons.Add(_heldButton);
            }
            return state;
        }

        // Straight at the enemy; when that stops bringing us closer, sideways for a moment.
        private Vector2 Steer(Vector2 dir, int foe, float distance, float t)
        {
            if (foe != _chasing || distance < _closest - StallProgress)
            {
                _chasing = foe;
                _closest = distance;
                _progressAt = t;
            }
            else if (t - _progressAt > StallSec)
            {
                _closest = distance;
                _progressAt = t + SidestepSec;
                _sidestepUntil = t + SidestepSec;
                _sidestepSign = -_sidestepSign;
            }
            return t < _sidestepUntil ? new Vector2(-dir.y, dir.x) * _sidestepSign : dir;
        }

        private static bool IsDead(Player p) => p.fsm != null && p.fsm.currentStateName == "Dead";

        private static Vector2 PosOf(Player p)
        {
            var rb = p.GetComponent<Rigidbody2D>();
            return rb != null ? rb.position : (Vector2)p.transform.position;
        }
        private static Vector2 Direction(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            return d.sqrMagnitude > 0.0001f ? d.normalized : new Vector2(1f, 0f);
        }

        private bool InRealScene()
        {
            string scene = SceneManager.GetActiveScene().name;
            return scene != "InitialLoad" && scene != "TitleScreen";
        }

        private bool WizardsPresent(int n)
        {
            if (!InRealScene() || LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            if (scripts == null || scripts.Length < n) return false;
            for (int i = 0; i < n; i++)
                if (scripts[i] == null) return false;
            return true;
        }

        public void Tick(float now)
        {
            // Only between rounds: a wizard spawned into a live round would be a roster change
            // made by the test itself.
            if (_phase == Phase.NextRound && !_boot.PumpRejoin(now))
            {
                _host.Finish();
                return;
            }
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.Rendezvous: TickRendezvous(now); break;
                case Phase.GoArena: TickGoArena(now); break;
                case Phase.AwaitArena: TickAwaitArena(now); break;
                case Phase.Duel: TickDuel(now); break;
                case Phase.NextRound: TickNextRound(now); break;
            }
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

        private void TickBoot(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} " +
                               $"role={(_host.IsHostRole ? "host" : "client")} started");
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                if (!_host.IsHostRole) NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= _clients
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole
                    ? $"{NetManager.PeerSlotCount}/{_clients} clients slotted"
                    : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            { _host.Fail("joined", "no mesh in time"); _host.Finish(); }
        }

        private void TickSetup(float now)
        {
            var boot = _boot.Pump(now);
            if (boot == F4HostBootstrapper.Status.Failed) { _host.Finish(); return; }
            if (boot == F4HostBootstrapper.Status.Started) CoverageProbe.Hit("F6.duel.setup");
            if (WizardsPresent(TotalPlayers))
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                CoverageProbe.Hit("F6.duel.ready-gate");
                _host.Pass("slotted-ready", $"{TotalPlayers}/{TotalPlayers} wizards in " +
                                            SceneManager.GetActiveScene().name);
                EnterPhase(Phase.Rendezvous, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            { _host.Fail("slotted-ready", "wizards missing"); _host.Finish(); }
        }

        private void TickRendezvous(float now)
        {
            if (!_host.IsHostRole)
            {
                if (NetManager.PendingDriveGo)
                {
                    NetManager.ConsumeDriveGo();
                    CoverageProbe.Hit("F6.duel.drive-go");
                    _host.Pass("drive-go", "received");
                    EnterPhase(Phase.GoArena, now);
                    return;
                }
                if (now - _phaseStart >= ClientDriveGoDeadlineSec)
                { _host.Fail("drive-go", "no DriveGo in time"); EnterPhase(Phase.GoArena, now); }
                return;
            }
            if (!_guestsReady)
            {
                if (_hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
                _guestsReady = true;
            }
            if (!WizardsPresent(TotalPlayers))
            {
                if (now - _phaseStart > WizardsBackTimeoutSec)
                { _host.Fail("wizards-present", $"a wizard is missing {WizardsBackTimeoutSec:F0}s after the hub was ready"); _host.Finish(); }
                return;
            }
            NetManager.SendMsg(MsgType.DriveGo, new byte[0]);
            EnterPhase(Phase.GoArena, now);
        }

        private void TickGoArena(float now)
        {
            if (!_host.IsHostRole || SceneManager.GetActiveScene().name == ArenaScene ||
                _arenaLoadRequested)
            { EnterPhase(Phase.AwaitArena, now); return; }
            _arenaLoadRequested = true;
            Plugin.Log.LogInfo($"[AUTOTEST] host queuing {ArenaScene} (single-shot)");
            GameController.LoadLevel(ArenaScene);
            EnterPhase(Phase.AwaitArena, now);
        }

        private void TickAwaitArena(float now)
        {
            if (SceneManager.GetActiveScene().name == ArenaScene && !LoadingScreen.loading &&
                WizardsPresent(TotalPlayers))
            {
                CoverageProbe.Hit("F6.duel.arena-entered");
                _host.Pass("arena-entered", $"{TotalPlayers}/{TotalPlayers} wizards in " + ArenaScene);
                EnterPhase(Phase.Duel, now);
                return;
            }
            if (now - _phaseStart > ArenaLoadTimeoutSec)
            {
                _host.Fail("arena-entered", $"never reached {ArenaScene} queued='{GameController.queuedLevelName}'");
                _host.Finish();
            }
        }

        // The bell has rung and the round is not decided yet. On every instance the game's own
        // PvpController runs: playersReady is set once everybody stands still, the bell drops
        // the invulnerability, a death sets matchOver, ResetStage clears both flags.
        private bool RoundLive(PvpController? pc, Player[] scripts)
        {
            if (pc == null || !Flag(pc, "playersReady") || Flag(pc, "matchOver")) return false;
            for (int i = 0; i < TotalPlayers; i++)
            {
                var h = scripts[i].health;
                if (h == null || h.invulnerable || h.CurrentHealthValue <= 0 || IsDead(scripts[i])) return false;
            }
            return true;
        }

        private static bool Flag(PvpController pc, string field) =>
            (bool)AccessTools.Field(typeof(PvpController), field).GetValue(pc);

        private void StartRound(Player[] scripts)
        {
            _duelT0 = Time.unscaledTime;
            _nextTelemetry = _duelT0;
            _endedAt = -1f;
            _rosterBroken = false;
            _shrinkAt = -1f;
            _shrinksLogged = 0;
            _chasing = -1;
            _sidestepUntil = 0f;
            for (int i = 0; i < TotalPlayers; i++)
            {
                _startHp[i] = _lastHp[i] = scripts[i].health.CurrentHealthValue;
                _hits[i] = 0;
                _totalDamage[i] = 0;
            }
            CoverageProbe.Hit("F6.duel.start");
        }

        // Vanilla after a kill: matchOver, victory announcement, ResetStage (destroys every
        // wizard), everybody re-joins, next bell. The confirm/exit prompt only comes after the
        // third win, so two rounds never reach it.
        private void TickNextRound(float now)
        {
            DebugMarkers.StatusText = "phase=next-round (waiting for the round-2 bell)";
            var pc = SceneThings.One<PvpController>();
            if (pc != null && Flag(pc, "matchOver")) _sawMatchOver = true;
            bool present = WizardsPresent(TotalPlayers);
            if (!present) _sawTeardown = true;

            var scripts = GameController.playerScripts;
            if (present && (_sawMatchOver || _sawTeardown) && RoundLive(pc, scripts))
            {
                StartRound(scripts);
                _host.Pass("rematch-complete", $"round {_kills + 1} live - organic combat resumes " +
                                               $"(matchOver seen={_sawMatchOver}, roster re-formed={_sawTeardown})");
                EnterPhase(Phase.Duel, now);
                return;
            }
            if (now - _phaseStart > NextRoundTimeoutSec)
            {
                _host.Fail("rematch-complete", $"no second round within {NextRoundTimeoutSec:F0}s (scene={SceneManager.GetActiveScene().name}, " +
                    $"wizards present={present}, matchOver seen={_sawMatchOver}, roster torn down={_sawTeardown})");
                _host.Finish();
            }
        }

        private void TickDuel(float now)
        {
            var scripts = GameController.playerScripts;
            int valid = 0;
            if (scripts != null)
                for (int i = 0; i < TotalPlayers && i < scripts.Length; i++)
                    if (scripts[i] != null) valid++;
            var pc = SceneThings.One<PvpController>();

            if (_duelT0 < 0f)
            {
                if (valid == TotalPlayers && RoundLive(pc, scripts!))
                {
                    StartRound(scripts!);
                    _host.Pass("duel-start", "bell rang - organic combat begins");
                }
                else if (now - _phaseStart > BellWaitTimeoutSec)
                {
                    _host.Fail("duel-start", $"no live round within {BellWaitTimeoutSec:F0}s ({valid}/{TotalPlayers} wizards)");
                    _host.Finish();
                }
                return;
            }

            if (valid < TotalPlayers)
            {
                _rosterBroken = true;
                if (pc != null && Flag(pc, "matchOver"))
                {
                    Resolve(-1, false);
                    return;
                }
                if (_shrinksLogged < 5)
                {
                    _shrinksLogged++;
                    Plugin.Log.LogInfo($"[DUEL-SHRINK] t={(Time.unscaledTime - _duelT0):F1} valid={valid} " +
                                       $"scene={SceneManager.GetActiveScene().name}");
                    if (_shrinksLogged == 1) _shrinkAt = Time.unscaledTime;
                }
                if (_shrinkAt >= 0f && Time.unscaledTime - _shrinkAt > 12f)
                    Resolve(-1, false);
                return;
            }
            if (_rosterBroken)
            {
                // These may be new wizards: the health of the old ones must not count as damage.
                _rosterBroken = false;
                for (int i = 0; i < TotalPlayers; i++)
                    if (scripts![i].health != null) _lastHp[i] = scripts[i].health.CurrentHealthValue;
            }

            for (int i = 0; i < TotalPlayers; i++)
                if (scripts![i].health != null) TrackDamage(i, scripts[i].health.CurrentHealthValue);
            EmitTelemetry(scripts!);

            // Resolution: at most one living wizard OR vanilla matchOver OR out of time.
            int alive = 0, survivor = -1;
            for (int i = 0; i < TotalPlayers; i++)
            {
                var h = scripts![i].health;
                if (IsDead(scripts[i]) || h != null && h.CurrentHealthValue <= 0) continue;
                alive++;
                survivor = i;
            }
            if (alive != 1) survivor = -1;
            float t = Time.unscaledTime;
            if (alive > 1 && !(pc != null && Flag(pc, "matchOver")))
            {
                _endedAt = -1f;
                if (t - _duelT0 > RoundTimeoutSec) Resolve(-1, true);
                return;
            }
            if (_endedAt < 0f) _endedAt = t;
            if (KilledAllBut(survivor) || t - _endedAt > SettleSec) Resolve(survivor, false);
        }

        private void EmitTelemetry(Player[] scripts)
        {
            if (Time.unscaledTime < _nextTelemetry) return;
            _nextTelemetry = Time.unscaledTime + TelemetrySec;
            var sb = new StringBuilder("[DUEL] t=" + (Time.unscaledTime - _duelT0).ToString("F1"));
            sb.Append(" own casts=").Append(_ownCasts);
            for (int i = 0; i < TotalPlayers && i < scripts.Length; i++)
            {
                if (scripts[i] == null) continue;
                int hp = scripts[i].health != null ? scripts[i].health.CurrentHealthValue : -1;
                sb.Append($" s{i}=({hp}hp,{scripts[i].fsm?.currentStateName})");
            }
            var panels = SceneThings.All<PlayerCharacterSelectUI>()
                .Where(u => u != null && u.activated).Select(u => u.playerID).ToArray();
            sb.Append(" panels=[").Append(string.Join(",", panels.Select(v => v.ToString()).ToArray())).Append(']');
            CoverageProbe.Hit("F6.duel.telemetry");
            Plugin.Log.LogInfo(sb.ToString());
        }

        private void EmitCaptureMarker(string label)
        {
            Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=" + label);
        }

        private void TrackDamage(int slot, int hpNow)
        {
            int prev = _lastHp[slot];
            _lastHp[slot] = hpNow;
            if (hpNow >= prev || prev <= 0) return;
            _totalDamage[slot] += prev - hpNow;
            _hits[slot]++;
            CoverageProbe.Hit("F6.duel.hit");
            Plugin.Log.LogInfo($"[DUEL-HIT] t={(Time.unscaledTime - _duelT0):F1} victim={slot} dmg={prev - hpNow} hp={hpNow}");
        }

        private bool KilledAllBut(int winner)
        {
            if (winner < 0) return false;
            for (int i = 0; i < TotalPlayers; i++)
                if (i != winner && _totalDamage[i] < _startHp[i]) return false;
            return true;
        }

        // See RESOLUTION LAW in the header.
        private void Resolve(int winner, bool timedOut)
        {
            if (_finished) return;
            int traded = _totalDamage.Sum();
            bool killed = KilledAllBut(winner);
            bool won = killed && traded >= MinTradedDamage;

            // First kill: let the game run into its next round and fight that one too.
            if (won && _kills == 0)
            {
                _kills++;
                _host.Pass("duel-round-won", $"slot {winner} won round 1 organically ({traded} traded)");
                Plugin.Log.LogInfo("[DUEL-SUM-R1] t=" + (Time.unscaledTime - _duelT0).ToString("F1") +
                                   " traded=" + traded);
                _sawMatchOver = false;
                _sawTeardown = false;
                EnterPhase(Phase.NextRound, Time.unscaledTime);
                return;
            }
            _finished = true;
            var sb = new StringBuilder($"t={(Time.unscaledTime - _duelT0):F1}s hits=[{string.Join(",", _hits.Take(TotalPlayers).Select(v => v.ToString()).ToArray())}] " +
                                       $"dmg=[{string.Join(",", _totalDamage.Take(TotalPlayers).Select(v => v.ToString()).ToArray())}] own casts={_ownCasts} " +
                                       $"winner={(winner >= 0 ? "slot" + winner : "?")} traded={traded} rounds={_kills + 1}");
            CoverageProbe.Hit("F6.duel.resolved");
            Plugin.Log.LogInfo("[DUEL-SUM] " + sb.ToString());
            EmitCaptureMarker("duel-end");
            if (won)
                _host.Pass("duel-organic-kill", "ORGANIC combat resolution (zero mod damage calls); " + sb);
            else
            {
                CoverageProbe.Hit(timedOut ? "F6.duel.timeout-floor" : "F6.duel.spurious-matchover");
                string why = timedOut ? $"nobody won within {RoundTimeoutSec:F0}s"
                    : winner < 0 ? "the round ended without one wizard left standing (double knock-out, roster loss, or nobody died)"
                    : !killed ? $"slot {winner} is left, but the damage seen does not add up to the others' health"
                    : $"the round ended with only {traded} traded damage";
                _host.Fail("duel-resolved", why + "; " + sb);
            }
            _host.Finish();
        }
    }
}
#endif

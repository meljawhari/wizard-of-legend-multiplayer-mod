#if DEBUG
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── coop-loot-pickup: co-op loot + NPC economy sync oracle (DEBUG ONLY) ──
    //
    // ROADMAP F7 acceptance, driven end-to-end through REAL game objects and
    // the REAL input pipeline (assert resulting state, never absence-of-error):
    //
    //   1. COIN RUN      host drops real gold (LootManager.DropGold) at the
    //                    client wizard's feet → coins home + auto-collect on
    //                    the host (the client's coins are only a picture of them) →
    //                    relayed results must mutate gold identically on BOTH.
    //   2. HEALTH ORB    host pre-damages slot 1 to 50%, drops a real orb →
    //                    heal must land as exactly +healAmount on BOTH. The
    //                    drop is gated on a relayed client edge confirming the
    //                    client baseline snapshot (BaselineHandshake), so the
    //                    heal can never precede either baseline.
    //   3. RELIC         host drops a fixed-ID relic; the scripted wizard
    //                    INTERACTS it through the real relayed-edge path
    //                    (requireInteract = strictest world-interaction case)
    //                    → ContainsItem(id) true on BOTH, object gone on BOTH.
    //   4. RACE SAFETY   single physical object ⇒ single grant; a KindParity
    //                    report carries the host's final send count and the
    //                    client asserts applied == reported.
    //   5. FLOOR         host drops coins, platinum, orbs, a relic and an arcana where
    //                    nobody stands. Orbs, relic and arcana lie still: the guest
    //                    compares them with the host's, same things, same places. Then
    //                    the guest takes the relic, which the host does not confirm because
    //                    nobody stands there: it must go at once and come back. Then
    //                    the host removes them; they must be gone on the guest too.
    //                    Coins and platinum fly to a wizard from anywhere: both screens
    //                    must show each on its way and going to the same wizard, and the
    //                    purse must grow by exactly what was dropped.
    //   6. STORE         purchases are host-executed (NpcOwnershipPatch.OwnsPlayer).
    //                    Both instances put the same relic on a REAL ItemStoreItem
    //                    shelf. The guest walks there and taps Interact through the
    //                    relayed input until the purchase lands. The first taps come
    //                    with too little gold and must change nothing; then the host
    //                    drops the missing gold as real coins. The purchase must
    //                    execute once, on the host only, and wallet, inventory and
    //                    shelf must agree on both instances. It costs no platinum on
    //                    either; the host has another balance than the guest.
    //
    // Setup scaffolding reuses the proven coop-move-smoke bootstrap verbatim.
    internal sealed class CoopLootPickup : IAutoTestScenario
    {
        private enum Phase
        {
            Boot, AwaitConnect, Setup, DrivePending,
            Teleport, BaselineHandshake, DropLoot, LootSettle, FloorCheck,
            StoreSpawn, StoreWalk, StoreServe, StoreSettle,
            Asserting, Finished
        }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;
        private const float SpawnRetrySec = 1f;
        private const float P1SpawnDelaySec = 10f;
        private const float HeartbeatSec = 0.5f;
        private const float RendezvousTimeoutSec = 45f;
        private const string HeartbeatButton = "Confirm";

        private const float TeleportSettleSec = 2.5f;   // stream settles post-teleport
        private const float BaselineTimeoutSec = 30f;   // client ack window (host)
        private const float DropDelaySec = 0.8f;
        private const float LootSettleSec = 9f;
        private const float FloorRestSec = 2.5f;        // hops are over
        private const float FloorTimeoutSec = 15f;
        private const float FloorGoneSec = 2f;
        private const float PutBackSec = 2.5f;          // the guest waits 1.5 s for the host
        private const int HostExtraPlat = 7;
        private const float FloorRadius = 3f;
        private const float FloorTolerance = 0.5f;
        private const float FloorDropDelaySec = 0.5f;   // the host's wizard has moved
        private const float FloorCoinsSec = 8f;         // all coins have reached a wizard
        private const int FloorGold = 16, FloorPlat = 1;
        private const int FloorLying = 4;               // two orbs, a relic, an arcana
        private const float InTheAirDist = 1.5f;        // from every wizard
        // Orbs fly to a hurt wizard, so this is the far end of the hub's west wing, and the host's
        // wizard stands beside the guest's meanwhile. Coins and platinum fly to the nearest wizard from
        // anywhere (the range in their prefab is 999u): they are followed on their way instead.
        private static readonly Vector2 FloorSpot = new Vector2(-17f, 1f);
        private static readonly Vector2 HostAwayOffset = new Vector2(0f, -3f); // from the meet point
        private const float LootTapPeriodSec = 0.8f;    // relic Interact cadence
        private const float StoreWalkTimeoutSec = 50f;   // guest: walk, refused taps, coins, purchase
        private const float StoreServeTimeoutSec = 60f;  // host: outlasts the guest's own timeout
        private const float StoreStockDelaySec = 0.5f;   // ItemStoreItem.Start has run by then
        private const float StoreSettleSec = 3f;
        private const float HostTotalsTimeoutSec = 15f;
        private const int RefusedTaps = 2;
        private const float ClientDoneGraceSec = 25f; // host holds session for the client
        private const float StoreTapPeriodSec = 0.9f;

        // The shelf stands in the hub's west wing. A StoreItem hides itself and drops its
        // shoppers while anything in GameController.enemies is within disableRange (7u), and
        // the hub's five training dummies are in that list; one stands at about (-5, -0.5).
        // Places in the hub do not depend on the meet point, which differs from run to run.
        private static readonly Vector2 StoreSearchFrom = new Vector2(-12f, 0f);
        private const int StoreSearchSteps = 8;
        private const float StoreSearchStep = 0.5f; // to the west
        private const float StoreClearance = 0.4f;  // beyond disableRange
        // The way there, north around that dummy.
        private static readonly Vector2[] StorePath = { new Vector2(-2.5f, 1.5f), new Vector2(-6f, 1.5f) };
        private const float WaypointDist = 0.4f;
        // The host's wizard waits beyond the shelf, away from the pickups and the guest's path.
        private static readonly Vector2 HostParkOffset = new Vector2(-5f, 0f); // from the shelf
        private const float StoreArriveDist = 0.8f;
        private const float StoreTapDist = 1.1f;   // tap while inside trigger range
        private const float DiagPeriodSec = 2f;

        private const float HealBaselineFraction = 0.5f;

        // Fixed real item ids (the game's own static constants): one dropped as
        // ground relic, a DIFFERENT one sold by the store mirror — keeps both
        // inventory assertions simple ContainsItem checks with no counting.
        private static readonly string RelicId = DoctorVial.staticID;
        private static readonly string StoreItemId = CritHealChanceUp.staticID;

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private float _setupT0;
        private bool _gameStarted;
        private bool _dropped;
        private bool _storeSpawned;
        private bool _hostAway, _floorDropped, _floorSent, _floorCompared;
        private float _floorClearedAt;
        private int _floorGold, _floorPlat;
        private float _takenAt;
        private bool _takenShown, _putBackChecked;
        private string _lyingHere = "";
        private string _hostCoins = "";
        private readonly HashSet<int> _seenFlying = new HashSet<int>();
        private bool _endMarkerSent;
        private bool _baselineCaptured;
        private bool _totalsSent;
        private bool _lootCaptureSent;
        private float _nextDiag;
        private ItemStoreItem? _store;
        private bool _storeStocked;
        private bool _shelfCaptureSent;
        private bool _descriptionChecked;
        private bool _refusalChecked;
        private int _price;
        private int _goldAtStore, _platAtStore;
        private int _walkLeg;

        // Rendezvous + baseline handshake share the relayed-edge mechanism.
        private int _heartbeatPhase;
        private float _lastHeartbeat = -10f;
        private int _heartbeatsSent;
        private bool _heartbeatSeen;

        // Loot-leg Interact tap state machine (press poll -> release poll).
        private int _lootTapPhase;
        private float _lastLootTap = -10f;

        // Store engagement (provider steers + taps until bought/gone).
        private bool _storeEngaged;
        private int _storeTapPhase;
        private float _lastStoreTap = -10f;
        private int _storeTaps;

        // Pre-drop baselines — captured on BOTH roles inside the same
        // damage→drop window guaranteed by BaselineHandshake.
        private int _goldBefore;
        private int _levelGoldBefore;
        private int _hpBefore;
        private Vector2 _meetPos;
        private Vector2 _storePos;
        private const float LookEverySec = 0.25f;
        private float _nextLook;
        private int _mostPickups, _mostStores; // that ever were where nothing may be in the end

        public string[] RequiredTags =>
            new[]
            {
                "F7.pickup.gold-relay",
                "F7.pickup.gold-apply",
                "F7.pickup.heal-relay",
                "F7.pickup.heal-apply",
                "F7.pickup.plat-relay",
                "F7.pickup.plat-apply",
                "F7.pickup.item-relay",
                "F7.pickup.item-apply",
                "F7.inject.remote-world-action",
                "F7.store.scope-open",
                "F7.store.buy-owned",
                "F7.store.buy-relay",
                "F7.store.buy-apply",
                "F7.scenario.teleported",
                "F7.scenario.baseline-captured",
                "F7.scenario.dropped",
                "F7.scenario.loot-interact",
                "F7.scenario.loot-settled",
                "F7.scenario.store-spawned",
                "F7.scenario.store-walk",
                "F7.scenario.capture-marker",
            };

        public string[] ResidueTags => ResidueTags_;

        internal static readonly string[] ResidueTags_ =
        {
            // Banker trade + doctor prescription relays execute only inside
            // their NPC dialog FSMs (multi-step Confirm sequences) — not
            // reachable from a PlayerRoom scenario without scripting whole
            // dialog trees. They share the LootEvent apply path proven here.
            "F7.npc.banker-relay",
            "F7.npc.banker-apply",
            "F7.npc.doctor-relay",
            "F7.npc.doctor-apply",
            // Negative-path site: fires only when a relayed event names a slot
            // whose local player is missing (disconnect races).
            "F7.apply.missing-slot-throttled",
        };

        public CoopLootPickup(IScenarioHost host)
        {
            _host = host;
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(PollScriptedInput);
            CoverageProbe.Hit(_host.IsHostRole ? "F1.scenario.setup-host" : "F1.scenario.setup-client");
        }

        // ── Scripted provider ────────────────────────────────────────────────
        // Three disjoint legs, each gated on an explicit scenario phase so no
        // leg ever leaks edges into another's window:
        //   heartbeat  (DrivePending, client): rendezvous + baseline ack edges
        //   loot taps  (LootSettle,   client): Interact edges for the relic
        //   store walk (engaged,      client): closed-loop steer + Interact taps
        private InputState PollScriptedInput()
        {
            var state = new InputState();
            if (_host.IsHostRole) return state;
            if (_phase == Phase.DrivePending) PollHeartbeat(state);
            else if (_phase == Phase.LootSettle) PollLootTaps(state);
            if (_storeEngaged) PollStoreEngagement(state);
            return state;
        }

        private void PollHeartbeat(InputState state)
        {
            if (_heartbeatPhase == 1)
            {
                state.PressedButtons.Add(HeartbeatButton);
                state.HeldButtons.Add(HeartbeatButton);
                _heartbeatPhase = 2;
                return;
            }
            if (_heartbeatPhase == 2)
            {
                state.ReleasedButtons.Add(HeartbeatButton);
                _heartbeatPhase = 0;
            }
        }

        // Relic taps: the relic is snapped to the meet point host-side, so standing
        // taps reach its interact hitbox through the relayed-edge path.
        private void PollLootTaps(InputState state)
        {
            if (_lootTapPhase == 0 && Time.unscaledTime - _lastLootTap >= LootTapPeriodSec)
            {
                _lootTapPhase = 1;
                _lastLootTap = Time.unscaledTime;
            }
            if (_lootTapPhase == 1)
            {
                state.PressedButtons.Add("Interact");
                state.HeldButtons.Add("Interact");
                _lootTapPhase = 2;
                CoverageProbe.Hit("F7.scenario.loot-interact");
                return;
            }
            if (_lootTapPhase == 2)
            {
                state.ReleasedButtons.Add("Interact");
                _lootTapPhase = 0;
            }
        }

        private void PollStoreEngagement(InputState state)
        {
            var scripts = GameController.playerScripts;
            int own = InputCapture.LocalSlot;
            if (scripts == null || own < 0 || own >= scripts.Length || scripts[own] == null) return;
            var rb = scripts[own].GetComponent<Rigidbody2D>();
            Vector2 pos = rb != null ? rb.position : (Vector2)scripts[own].transform.position;

            if (_walkLeg < StorePath.Length)
            {
                Vector2 leg = StorePath[_walkLeg] - pos;
                if (leg.magnitude > WaypointDist) { state.MoveVector = leg.normalized; return; }
                _walkLeg++;
            }

            // Steer to the store's ACTUAL interact-trigger center: the shopper trigger
            // only accepts the wizard's AllyFloorContact feet collider inside that
            // area, so aiming at the shelf itself is not precise enough.
            Vector2 target = _storePos;
            float tapRange = StoreTapDist;
            var trigger = _store != null ? _store.promptTrigger : null;
            if (trigger != null && trigger.enabled)
            {
                Bounds b = trigger.bounds;
                target = new Vector2(b.center.x, b.center.y);
                tapRange = Mathf.Max(0.2f, Mathf.Min(b.extents.x, b.extents.y) * 0.5f);
            }

            // The game takes the press from anybody it counts as a shopper, so that decides when to
            // tap: the counter can keep a wizard further from the centre than the tap range.
            float dist = (target - pos).magnitude;
            if (dist <= tapRange || (Shoppers()?.Contains(scripts[own]) ?? false)) TapInteract(state);
            if (dist > tapRange) state.MoveVector = (target - pos).normalized * (dist > StoreArriveDist ? 1f : 0.35f);
        }

        private void TapInteract(InputState state)
        {
            if (_storeTapPhase == 0 && Time.unscaledTime - _lastStoreTap >= StoreTapPeriodSec)
            {
                _storeTapPhase = 1;
                _lastStoreTap = Time.unscaledTime;
            }
            if (_storeTapPhase == 1)
            {
                state.PressedButtons.Add("Interact");
                state.HeldButtons.Add("Interact");
                _storeTapPhase = 2;
                _storeTaps++;
                CoverageProbe.Hit("F7.scenario.store-walk");
                return;
            }
            if (_storeTapPhase == 2)
            {
                state.ReleasedButtons.Add("Interact");
                _storeTapPhase = 0;
            }
        }

        public void Tick(float now)
        {
            if (_phase == Phase.LootSettle || _phase == Phase.FloorCheck) WatchCoins();
            if (_phase >= Phase.BaselineHandshake && _phase < Phase.Asserting && now >= _nextLook)
            {
                _nextLook = now + LookEverySec;
                _mostPickups = Mathf.Max(_mostPickups, CountActivePickupsNear(_meetPos, 4f) + CountActivePickupsNear(_storePos, 4f));
                _mostStores = Mathf.Max(_mostStores, CountStoresNear(_storePos, 3f));
            }
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.DrivePending: TickDrivePending(now); break;
                case Phase.Teleport: TickTeleport(now); break;
                case Phase.BaselineHandshake: TickBaselineHandshake(now); break;
                case Phase.DropLoot: TickDropLoot(now); break;
                case Phase.LootSettle: TickLootSettle(now); break;
                case Phase.FloorCheck: TickFloorCheck(now); break;
                case Phase.StoreSpawn: TickStoreSpawn(now); break;
                case Phase.StoreWalk: TickStoreWalk(now); break;
                case Phase.StoreServe: TickStoreServe(now); break;
                case Phase.StoreSettle: TickStoreSettle(now); break;
                case Phase.Asserting: RunAssertions(); break;
            }
        }
        private void EnterPhase(Phase p, float now)
        {
            _phase = p;
            _phaseStart = now;
        }

        private void TickBoot(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started");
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
                ? NetManager.PeerSlotCount >= 1
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole
                    ? $"{NetManager.PeerSlotCount}/1 clients slotted"
                    : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            {
                _host.Fail("joined", $"no session within {ConnectTimeoutSec}s (state={NetManager.State})");
                _host.Finish();
            }
        }

        private void TickSetup(float now)
        {
            var scripts = GameController.playerScripts;
            if (_host.IsHostRole) SetupHostSide(now);
            LatchHeartbeat();
            bool ready = BothWizardsReady(scripts) && !LoadingScreen.loading;
            if (ready)
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                // The game doubles 1 heal in 100 at random, on each screen by its own dice: the orb then heals 50 and the
                // check below is off. No critical heals for the collector, so that the amount stays exact. Here, because
                // both games come through this gate at about the same time; the baselines are seconds apart.
                scripts[1].health.critHealModStat.Initialize(0f, true);
                _host.Pass("puppets-ready", $"slots present in {SceneManager.GetActiveScene().name}");
                EnterPhase(Phase.DrivePending, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            {
                _host.Fail("puppets-ready", DescribeSetupState(scripts));
                _host.Finish();
            }
        }

        // Host: the guest sends only three beats, and may do so while this side is still in Setup.
        private void LatchHeartbeat()
        {
            if (_host.IsHostRole && NetManager.RemoteInputs[1].PressedButtons.Contains(HeartbeatButton))
                _heartbeatSeen = true;
        }

        private void TickDrivePending(float now)
        {
            if (!_host.IsHostRole)
            {
                var scripts = GameController.playerScripts;
                if (BothWizardsReady(scripts) && now - _lastHeartbeat >= HeartbeatSec)
                {
                    _lastHeartbeat = now;
                    _heartbeatPhase = 1;
                    _heartbeatsSent++;
                    if (_heartbeatsSent == 1) CoverageProbe.Hit("F1.scenario.ready-heartbeat");
                }
                if (_heartbeatsSent >= 3) EnterPhase(Phase.Teleport, now);
                return;
            }
            LatchHeartbeat();
            if (_heartbeatSeen)
            {
                CoverageProbe.Hit("F1.scenario.rendezvous-met");
                EnterPhase(Phase.Teleport, now);
                return;
            }
            if (now - _phaseStart > RendezvousTimeoutSec)
            {
                _host.Fail("rendezvous", $"no relayed heartbeat within {RendezvousTimeoutSec}s — starting anyway");
                EnterPhase(Phase.Teleport, now);
            }
        }

        // HOST parks its own wizard in the west wing (single-collector geometry: only
        // slot 1 stays inside the pickups' homing/interact range), pre-damages
        // slot 1 to a known fraction, then captures ITS baselines and waits for
        // the client's relayed baseline-ack edge before dropping anything.
        // CLIENT mirrors: waits for the stream to settle, derives meet/store
        // positions from its own body, captures the SAME baseline window, then
        // sends one Confirm edge as the ack.
        private void TickTeleport(float now)
        {
            var scripts = GameController.playerScripts;
            int own = _host.IsHostRole ? 1 : InputCapture.LocalSlot;
            if (scripts == null || scripts.Length < 2 || scripts[0] == null || scripts[1] == null) return;

            if (_host.IsHostRole)
            {
                var rb1 = scripts[1].GetComponent<Rigidbody2D>();
                _meetPos = rb1 != null ? rb1.position : (Vector2)scripts[1].transform.position;
                _storePos = FindStoreSpot();
                PlaceHostWizard(_storePos + HostParkOffset);

                int maxHp = Mathf.Max(1, (int)scripts[1].health.healthStat.ModifiedValue);
                scripts[1].health.CurrentHealthValue = Mathf.CeilToInt(maxHp * HealBaselineFraction);
                CaptureBaselines(scripts[own]);
                CoverageProbe.Hit("F7.scenario.teleported");
                _host.Pass("teleported", $"meet=({_meetPos.x:F1},{_meetPos.y:F1}) hp1={_hpBefore} gold={_goldBefore}");
                EnterPhase(Phase.BaselineHandshake, now);
                return;
            }

            if (now - _phaseStart < TeleportSettleSec || _baselineCaptured) return;
            _baselineCaptured = true;
            var rbOwn = scripts[own].GetComponent<Rigidbody2D>();
            _meetPos = rbOwn != null ? rbOwn.position : (Vector2)scripts[own].transform.position;
            _storePos = FindStoreSpot();
            CaptureBaselines(scripts[own]);
            CoverageProbe.Hit("F7.scenario.baseline-captured");
            Plugin.Log.LogInfo($"[AUTOTEST-ECONOMY] baseline role=client hp={_hpBefore} gold={_goldBefore} " +
                $"meet=({_meetPos.x:F1},{_meetPos.y:F1})");
            PickupSyncPatch.SendScenarioAck(); // deterministic: host may drop now
            EnterPhase(Phase.BaselineHandshake, now);
        }

        private static void PlaceHostWizard(Vector2 at) => HostPlaces.PutQuietly(GameController.playerScripts[0], at);

        // Host and guest find the same spot: the hub and its dummies are the same on both.
        private static Vector2 FindStoreSpot()
        {
            float range = ItemStoreItem.Prefab.GetComponent<ItemStoreItem>().disableRange + StoreClearance;
            Vector2 spot = StoreSearchFrom;
            for (int i = 0; i < StoreSearchSteps; i++, spot.x -= StoreSearchStep)
                if (EnemiesNear(spot, range).Count == 0 && Physics2D.OverlapCircle(spot, 0.5f, 1 << LayerMask.NameToLayer("Wall")) == null)
                    return spot;
            return StoreSearchFrom; // store-spawned names what is in the way
        }

        private void CaptureBaselines(Player collector)
        {
            _hpBefore = collector.health.CurrentHealthValue;
            _goldBefore = Player.goldWallet.balance;
            _levelGoldBefore = GameController.levelGold;
            _baselineCaptured = true;
        }

        // HOST: hold drops until the client's relayed ack edge proves BOTH
        // baselines are captured (the client sent one Confirm on capture).
        private void TickBaselineHandshake(float now)
        {
            if (_host.IsHostRole)
            {
                if (PickupSyncPatch.ScenarioAckReceived)
                {
                    _host.Pass("baseline-handshake", "client baseline ack received (reliable LootEvent) — dropping loot");
                    EnterPhase(Phase.DropLoot, now);
                    return;
                }
                if (now - _phaseStart > BaselineTimeoutSec)
                {
                    _host.Fail("baseline-handshake", $"no client ack within {BaselineTimeoutSec}s — dropping anyway");
                    EnterPhase(Phase.DropLoot, now);
                }
                return;
            }
            // Client: ack is sent — proceed immediately (the host may already
            // be dropping; every second here delays the whole session).
            EnterPhase(Phase.DropLoot, now);
        }

        // HOST drops REAL loot through the game's own spawners. Values roll
        // host-side only; peers learn every grant through LootEvent relays.
        private void TickDropLoot(float now)
        {
            if (!_host.IsHostRole)
            {
                EnterPhase(Phase.LootSettle, now); // client observes via relays
                return;
            }
            if (now - _phaseStart < DropDelaySec) return;
            if (_dropped) return;
            _dropped = true;
            LootManager.DropGold(new Vector3(_meetPos.x, _meetPos.y, 0f), 30);
            LootManager.DropHealth(new Vector3(_meetPos.x, _meetPos.y, 0f), 1);
            // Right on the wizard, like one out of a chest at its feet: taken in the next physics step. The guest must see and hear that too (orb-seen).
            foreach (var orb in SceneThings.All<HealthPowerup>())
            {
                orb.targetVector = _meetPos;
                orb.transform.position = new Vector3(_meetPos.x, _meetPos.y, orb.transform.position.z);
            }
            LootManager.DropItem(new Vector3(_meetPos.x, _meetPos.y, 0f), 1, RelicId, randomLoc: false);
            // Snap the relic onto the meet point: DropItem scatters <= ~1.5u,
            // outside the interact hitbox of a standing wizard. Deterministic
            // geometry keeps the interact test honest. The guest is sent the place
            // it has after the next physics step.
            foreach (var relic in SceneThings.All<ItemDrop>())
            {
                if (relic == null || !relic.gameObject.activeInHierarchy) continue;
                if (((Vector2)relic.transform.position - _meetPos).sqrMagnitude > 9f) continue;
                relic.transform.position = new Vector3(_meetPos.x, _meetPos.y, relic.transform.position.z);
                var rb = relic.GetComponent<Rigidbody2D>();
                if (rb != null) { rb.position = _meetPos; rb.velocity = Vector2.zero; }
            }
            CoverageProbe.Hit("F7.scenario.dropped");
            _host.Pass("loot-dropped", $"gold=30 value, 1 health orb, 1 relic ({RelicId})");
            EnterPhase(Phase.LootSettle, now);
        }

        private void TickLootSettle(float now)
        {
            DebugMarkers.StatusText = $"phase=loot-settle t={now - _phaseStart:F1}s/{LootSettleSec:F0}s";
            if (!_lootCaptureSent && now - _phaseStart >= LootSettleSec * 0.6f)
            {
                _lootCaptureSent = true;
                EmitCaptureMarker("loot-end");
            }
            if (now - _phaseStart >= LootSettleSec)
            {
                CoverageProbe.Hit("F7.scenario.loot-settled");
                LogEconomyState("post-loot");
                if (!_host.IsHostRole)
                {
                    // At least three coins, the orb and the relic of the first drop, each picked up on the host by now.
                    string shown = $"{FloorLootSync.StatShown} drops shown here, {FloorLootSync.StatPredicted} taken at once, {FloorLootSync.StatRestored} put back";
                    if (FloorLootSync.StatShown >= 5 && FloorLootSync.StatRestored == 0) _host.Pass("loot-seen", shown);
                    else _host.Fail("loot-seen", shown);
                    if (FloorLootSync.StatOrbsTaken == 1) _host.Pass("orb-seen", "the orb under the wizard was shown and heard as it was taken");
                    else _host.Fail("orb-seen", $"{FloorLootSync.StatOrbsTaken} orbs shown as they were taken, not 1");
                }
                _floorGold = Player.goldWallet.balance;
                _floorPlat = Player.platWallet.balance;
                PickupSyncPatch.ScenarioAckReceived = false;
                EnterPhase(Phase.FloorCheck, now);
            }
        }

        // What is dropped where nobody stands: relic, arcana and orbs lie still, coins and platinum fly to
        // a wizard. The host names both; the guest answers with an ack once it has compared what lies.
        private void TickFloorCheck(float now)
        {
            DebugMarkers.StatusText = "phase=floor-check";
            Vector2 at = FloorSpot;
            float waited = now - _phaseStart;
            if (_floorClearedAt > 0f)
            {
                // The whole time, so that gold that is paid twice has arrived too.
                if (now - _floorClearedAt < FloorGoneSec) return;
                int left = FloorAt(at).Count;
                int gold = Player.goldWallet.balance, plat = Player.platWallet.balance;
                string detail = $"{left} left, gold {_floorGold} -> {gold}, platinum {_floorPlat} -> {plat}";
                if (left == 0 && gold == _floorGold + FloorGold && plat == _floorPlat + FloorPlat) _host.Pass("floor-cleared", detail);
                else _host.Fail("floor-cleared", $"{detail}, dropped were {FloorGold} gold and {FloorPlat} platinum");
                CheckCoins();
                if (_host.IsHostRole) PlaceHostWizard(_storePos + HostParkOffset);
                EnterPhase(Phase.StoreSpawn, now);
                return;
            }

            if (!_host.IsHostRole)
            {
                string? wanted = PickupSyncPatch.ScenarioFloor;
                if (!_floorCompared)
                {
                    if (wanted == null && waited < FloorTimeoutSec) return;
                    _floorCompared = true;
                    string[] parts = (wanted ?? "|").Split('|');
                    _hostCoins = parts[1];
                    CompareFloor(parts[0], FloorAt(at));
                    EmitCaptureMarker("floor");
                    TakeUnconfirmed(at);
                    _takenAt = now;
                }
                else if (!_putBackChecked)
                {
                    if (now - _takenAt < PutBackSec) return;
                    _putBackChecked = true;
                    string back = Lying(at);
                    string detail = $"gone at once {_takenShown}, put back {FloorLootSync.StatRestored}, before: {_lyingHere} | after: {back}";
                    if (_takenShown && FloorLootSync.StatRestored == 1 && back == _lyingHere) _host.Pass("floor-put-back", detail);
                    else _host.Fail("floor-put-back", detail);
                    PickupSyncPatch.SendScenarioAck();
                }
                // The host clears its floor when it has the ack.
                else if (FloorAt(at).Count == 0 || waited > FloorTimeoutSec + FloorGoneSec) _floorClearedAt = now;
                return;
            }

            if (!_hostAway)
            {
                _hostAway = true;
                PlaceHostWizard(_meetPos + HostAwayOffset);
            }
            else if (!_floorDropped)
            {
                if (waited < FloorDropDelaySec) return;
                _floorDropped = true;
                DropOnFloor(at);
            }
            else if (!_floorSent)
            {
                if (waited < FloorDropDelaySec + FloorRestSec || waited < FloorCoinsSec && FloorLootSync.CoinsNow().Count > 0) return;
                _floorSent = true;
                var floor = FloorAt(at);
                string text = string.Join(";", floor.ConvertAll(Describe).ToArray());
                string detail = $"{floor.Count} lie here: {text} ({DescribeReach()})";
                if (floor.Count == FloorLying && !floor.Exists(IsCoin)) _host.Pass("floor-dropped", detail);
                else _host.Fail("floor-dropped", $"{detail}, expected {FloorLying} and no coin");
                _hostCoins = FloorCoins();
                EmitCaptureMarker("floor");
                PickupSyncPatch.SendScenarioFloor(text + "|" + _hostCoins);
            }
            else if (PickupSyncPatch.ScenarioAckReceived || waited > FloorTimeoutSec)
            {
                foreach (var item in FloorAt(at)) item.Disable();
                _floorClearedAt = now;
            }
        }

        // Guest: what the press of the button does when the own wizard stands at the relic on this screen
        // but not on the host's.
        private void TakeUnconfirmed(Vector2 at)
        {
            _lyingHere = Lying(at);
            var relic = FloorAt(at).Find(item => item is ItemDrop);
            if (relic == null) return;
            Diagnostics.SyncRecorder.StepApart("a relic is taken that the host does not give");
            relic.OnInteract(GameController.playerScripts[InputCapture.LocalSlot]);
            _takenShown = !relic.gameObject.activeSelf;
        }

        private static string Lying(Vector2 at)
        {
            var all = FloorAt(at).ConvertAll(Describe);
            all.Sort(string.CompareOrdinal);
            return string.Join(";", all.ToArray());
        }

        private static bool IsCoin(PickupItem item) => item is Gold || item is Platinum;

        // The game's code never writes this range, so the prefab's own value is the game's.
        private static string DescribeReach()
        {
            float prefab = 0f, dropped = 0f;
            foreach (var item in Resources.FindObjectsOfTypeAll<PickupItem>())
            {
                if (!IsCoin(item)) continue;
                if (item.gameObject.scene.IsValid()) dropped = Mathf.Max(dropped, item.autoPickupRange);
                else prefab = Mathf.Max(prefab, item.autoPickupRange);
            }
            return $"range of coins: prefab {prefab:F0}u, dropped {dropped:F0}u";
        }

        // Notes the coins that are on their way: away from the drop place and not yet at a wizard.
        private void WatchCoins()
        {
            foreach (var coin in FloorLootSync.CoinsNow())
            {
                Vector2 pos = coin.Value.transform.position;
                if (Vector2.Distance(pos, FloorSpot) <= FloorRadius) continue;
                bool away = true;
                foreach (var wizard in GameController.activePlayers)
                    if (wizard != null && Vector2.Distance(wizard.transform.position, pos) <= InTheAirDist) away = false;
                if (away) _seenFlying.Add(coin.Key);
            }
        }

        // The coins of the floor check, each with its id, value and the wizard who took it on this screen.
        private static string FloorCoins()
        {
            var coins = FloorLootSync.CoinEnds.FindAll(c => Vector2.Distance(c.Lay, FloorSpot) <= FloorRadius);
            coins.Sort((a, b) => a.Id.CompareTo(b.Id));
            return string.Join(";", coins.ConvertAll(c => $"{c.Id}:{c.What}:P{c.Taker}").ToArray());
        }

        private void CheckCoins()
        {
            string here = FloorCoins();
            var wrong = new List<string>();
            var ids = new HashSet<string>();
            int gold = 0, plat = 0;
            foreach (string coin in here.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = coin.Split(':');
                if (!ids.Add(parts[0])) wrong.Add(coin + " taken twice");
                if (!_seenFlying.Contains(int.Parse(parts[0]))) wrong.Add(coin + " not seen in the air");
                if (parts[2] == "P" + FloorLootWire.Nobody) wrong.Add(coin + " taken by nobody");
                if (parts[1] == "Platinum") plat++;
                else if (parts[1].StartsWith("Gold")) gold += int.Parse(parts[1].Substring("Gold".Length));
            }
            if (gold != FloorGold || plat != FloorPlat) wrong.Add($"{gold} gold and {plat} platinum instead of {FloorGold} and {FloorPlat}");
            if (here != _hostCoins) wrong.Add($"the host had {_hostCoins}");
            if (wrong.Count == 0) _host.Pass("floor-coins", $"{here}, all seen in the air");
            else _host.Fail("floor-coins", $"{here}: {string.Join(", ", wrong.ToArray())}");
        }

        // 16 gold are at least three coins, of values rolled by the game.
        private static void DropOnFloor(Vector2 at)
        {
            var spawner = GameController.itemSpawner;
            spawner.SpawnGoldValue(FloorGold, at, true, 1f);
            spawner.SpawnItemWithCount(ItemSpawner.PoolType.Platinum, at, FloorPlat, true, 1f);
            spawner.SpawnItemWithCount(ItemSpawner.PoolType.HealthPowerup, at, 2, true, 1f);
            FoundRelic.Drop(ItemSpawner.PoolType.ItemDrop, at, RelicId, flies: true);
            string arcana = "";
            foreach (string id in GameController.playerScripts[1].skillsDict.Keys) { arcana = id; break; }
            FoundRelic.Drop(ItemSpawner.PoolType.SkillDrop, at, arcana + "Empowered", flies: true);
        }

        private static List<PickupItem> FloorAt(Vector2 at)
        {
            var found = new List<PickupItem>();
            foreach (var item in SceneThings.All<PickupItem>())
                if (Vector2.Distance(item.transform.position, at) <= FloorRadius) found.Add(item);
            return found;
        }

        private static string Describe(PickupItem item)
        {
            string what = item.GetType().Name;
            if (item is Gold coin) what += coin.value;
            else if (item is ItemDrop relic) what += ":" + relic.itemID;
            else if (item is SkillDrop card) what += $":{card.skillID}:{card.isSignature}:{card.isEmpowered}";
            Vector2 at = item.transform.position;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return $"{what},{at.x.ToString("F2", c)},{at.y.ToString("F2", c)}";
        }

        private void CompareFloor(string? host, List<PickupItem> here)
        {
            if (string.IsNullOrEmpty(host))
            {
                _host.Fail("floor-agrees", "the host named nothing on its floor");
                return;
            }
            var own = here.ConvertAll(Describe);
            string all = string.Join(";", own.ToArray());
            var missing = new List<string>();
            foreach (string wanted in host!.Split(';'))
            {
                int same = own.FindIndex(o => SameDrop(o, wanted));
                if (same >= 0) own.RemoveAt(same);
                else missing.Add(wanted);
            }
            string detail = $"host: {host} | here: {all}";
            _host.None("floor-agrees", missing.Count + own.Count, host.Split(';').Length, $"drops differ, {missing.Count} missing, {own.Count} too many; {detail}");
        }

        private static bool SameDrop(string a, string b)
        {
            string[] x = a.Split(','), y = b.Split(',');
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return x[0] == y[0] && Vector2.Distance(new Vector2(float.Parse(x[1], c), float.Parse(x[2], c)),
                                                    new Vector2(float.Parse(y[1], c), float.Parse(y[2], c))) <= FloorTolerance;
        }

        // BOTH instances instantiate the REAL store prefab and stock it with the same relic.
        private void TickStoreSpawn(float now)
        {
            if (!_storeSpawned)
            {
                _storeSpawned = true;
                try
                {
                    BuyWatch.Install();
                    var shelf = Object.Instantiate(
                        ItemStoreItem.Prefab, new Vector3(_storePos.x, _storePos.y, 0f), Quaternion.identity);
                    _store = shelf.GetComponent<ItemStoreItem>();
                }
                catch (System.Exception e)
                {
                    _host.Fail("store-spawned", $"store instantiation threw: {Thrown.Short(e)}");
                    _host.Finish();
                    return;
                }
                CoverageProbe.Hit("F7.scenario.store-spawned");
                var enemies = EnemiesNear(_storePos, _store.disableRange);
                if (enemies.Count > 0)
                {
                    string who = string.Join(", ", enemies.ConvertAll(e => $"{e.name} at {(Vector2)e.transform.position}").ToArray());
                    _host.Fail("store-spawned", $"within {_store.disableRange}u of {_storePos}: {who}; this store would stay closed");
                    _host.Finish();
                    return;
                }
                _host.Pass("store-spawned", $"ItemStoreItem at ({_storePos.x:F1},{_storePos.y:F1}), no enemy within {_store.disableRange}u");
            }
            if (!_storeStocked)
            {
                if (now - _phaseStart < StoreStockDelaySec) return;
                _storeStocked = true;
                if (!StockStore())
                {
                    _host.Finish();
                    return;
                }
            }
            if (now - _phaseStart < 2f) return;
            // What the player is shown now: the host's price may have come just after this screen filled its shelf.
            _price = _store!.Cost;
            if (_host.IsHostRole) EnterPhase(Phase.StoreServe, now);
            else { _storeEngaged = true; EnterPhase(Phase.StoreWalk, now); }
        }

        // ItemStoreItem.Start rolls a random relic and a 15% sale, whatever itemID was before,
        // so the fixed relic goes on the shelf afterwards, at its regular price.
        private bool StockStore()
        {
            if (_store == null)
            {
                _host.Fail("store-stocked", "the store item removed itself in Start");
                return false;
            }
            AccessTools.Field(typeof(ItemStoreItem), "itemID").SetValue(_store, StoreItemId);
            _store.costStat.Initialize(LootManager.GetPrice(StoreItemId), true);
            _store.isOnSale = false;
            _store.itemSpriteRenderer.sprite = IconManager.GetItemIcon(StoreItemId);
            _store.itemText.text = TextManager.GetItemName(StoreItemId);
            if (_store.descText != null) _store.descText.text = TextManager.GetItemDescription(StoreItemId, -1);
            _store.UpdatePrice(string.Empty);

            _price = _store.Cost;
            _goldAtStore = Player.goldWallet.balance;
            if (_host.IsHostRole) Player.platWallet.balance += HostExtraPlat;
            _platAtStore = Player.platWallet.balance;
            string detail = $"{StoreItemId} price={_price} platinum={_store.usePlatinumCost} gold={_goldAtStore}";
            if (_store.usePlatinumCost || _price <= _goldAtStore)
            {
                _host.Fail("store-stocked", $"{detail} (expected a gold price above the wallet)");
                return false;
            }
            _host.Pass("store-stocked", detail);
            return true;
        }

        private static List<GameObject> EnemiesNear(Vector2 at, float range) =>
            Entity.GetAllTargetsInRange(GameController.enemies, at, range, false, null, null, false, 0);

        private List<Player>? Shoppers() => _store != null
            ? AccessTools.Field(typeof(StoreItem), "shoppers").GetValue(_store) as List<Player> : null;

        private void LogStoreDiag(float now)
        {
            if (now < _nextDiag) return;
            _nextDiag = now + DiagPeriodSec;
            var scripts = GameController.playerScripts;
            int buyer = _host.IsHostRole ? 1 : InputCapture.LocalSlot;
            var p = scripts != null && buyer >= 0 && buyer < scripts.Length ? scripts[buyer] : null;
            Vector2 pos = p != null ? (Vector2)p.transform.position : Vector2.zero;
            var shoppers = Shoppers();
            // The elapsed time keeps the harness from taking a bounded wait for a hang; the wait
            // still ends in a FAIL at its limit, and a frozen game prints nothing at all.
            float limit = _host.IsHostRole ? StoreServeTimeoutSec : StoreWalkTimeoutSec;
            Plugin.Log.LogInfo($"[AUTOTEST-DIAG] store wait={now - _phaseStart:F0}/{limit:F0}s taps={_storeTaps} slot={buyer} present={p != null} pos=({pos.x:F1},{pos.y:F1}) " +
                $"dist={Vector2.Distance(pos, _storePos):F2} leg={_walkLeg} state={(p != null ? p.fsm.currentStateName : "-")} " +
                $"shoppers={(shoppers != null ? shoppers.Count : -1)} enemiesNear={(_store != null ? EnemiesNear(_storePos, _store.disableRange).Count : -1)} " +
                $"buyCalls={BuyWatch.Calls} bought={BuyWatch.Completed} applied={NpcOwnershipPatch.StoreApplyCount} " +
                $"gold={Player.goldWallet.balance} price={_price}");
        }

        // The guest shops alone, so only the guest reads what the relic does.
        private void CheckDescription(bool expected)
        {
            _descriptionChecked = true;
            string detail = $"{Shoppers()?.Count ?? -1} shopper(s) here, description {(_store != null && OwnPrompts.Shows(_store) ? "shown" : "hidden")}";
            string? wrong = OwnPrompts.Wrong();
            if (wrong == null && _store != null && OwnPrompts.Shows(_store) == expected) _host.Pass("own-description", detail);
            else _host.Fail("own-description", $"{detail}; {wrong}");
        }

        // GUEST: walks and taps (PollStoreEngagement) until the host's purchase arrives.
        private void TickStoreWalk(float now)
        {
            DebugMarkers.StatusText = "phase=store-walk";
            LogStoreDiag(now);
            if (!_shelfCaptureSent && _lastStoreTap > 0f)
            {
                _shelfCaptureSent = true;
                EmitCaptureMarker("store-shelf");
            }
            if (!_descriptionChecked && _store != null && Shoppers()!.Count > 0) CheckDescription(expected: true);
            // A purchase completed by this instance itself also ends the walk; "store-once" fails it.
            bool bought = NpcOwnershipPatch.StoreApplyCount > 0 || BuyWatch.Completed > 0;
            if (!bought && now - _phaseStart < StoreWalkTimeoutSec) return;

            _storeEngaged = false;
            if (bought)
            {
                _host.Pass("store-bought", $"purchase arrived after {now - _phaseStart:F1}s");
                EnterPhase(Phase.StoreSettle, now);
            }
            else
            {
                _host.Fail("store-bought", $"no purchase arrived within {StoreWalkTimeoutSec}s");
                FinishClientLeg(now);
            }
        }

        // HOST: the guest's relayed taps reach the real shopper poll here. The first ones must be
        // refused for lack of gold; then the missing gold drops at the guest's feet.
        private void TickStoreServe(float now)
        {
            DebugMarkers.StatusText = "phase=store-serve";
            LogStoreDiag(now);
            var scripts = GameController.playerScripts;
            var guest = scripts != null && scripts.Length > 1 ? scripts[1] : null;

            if (!_refusalChecked && guest != null && BuyWatch.Calls >= RefusedTaps)
            {
                _refusalChecked = true;
                CheckDescription(expected: false);
                int gold = Player.goldWallet.balance;
                string detail = $"{BuyWatch.Calls} calls, last by slot {BuyWatch.LastSlot}, completed={BuyWatch.Completed}, " +
                    $"gold {_goldAtStore} -> {gold}, price {_price}";
                if (BuyWatch.LastSlot == 1 && BuyWatch.Completed == 0 && gold == _goldAtStore
                    && _store != null && !guest.inventory.ContainsItem(StoreItemId))
                    _host.Pass("store-refused", detail);
                else
                    _host.Fail("store-refused", detail);
                // What LootManager.DropGold does, with a smaller scatter: a wall is 1u south.
                GameController.itemSpawner.SpawnGoldValue(_price - gold, guest.transform.position, true, 0.5f);
            }

            if (BuyWatch.Completed > 0)
            {
                _host.Pass("store-bought", $"host executed slot {BuyWatch.LastSlot}'s purchase after {now - _phaseStart:F1}s");
                EnterPhase(Phase.StoreSettle, now);
            }
            else if (PickupSyncPatch.ScenarioDoneReceived || now - _phaseStart > StoreServeTimeoutSec)
            {
                _host.Fail("store-bought", $"no purchase executed here ({BuyWatch.Calls} calls, " +
                    $"gold={Player.goldWallet.balance}, price={_price})");
                EnterPhase(Phase.StoreSettle, now);
            }
        }

        // The host publishes its final numbers and holds the session open until the guest has
        // compared them with its own.
        private void TickStoreSettle(float now)
        {
            DebugMarkers.StatusText = "phase=store-settle";
            if (now - _phaseStart < StoreSettleSec) return;
            if (_host.IsHostRole)
            {
                if (!_totalsSent)
                {
                    _totalsSent = true;
                    SendHostTotals();
                }
                if (!PickupSyncPatch.ScenarioDoneReceived && now - _phaseStart < StoreSettleSec + ClientDoneGraceSec) return;
            }
            else
            {
                if (PickupSyncPatch.LastParitySentTotal < 0 && now - _phaseStart < HostTotalsTimeoutSec) return;
                PickupSyncPatch.SendScenarioDone();
            }
            EmitCaptureMarker("store-end");
            LogEconomyState("post-store");
            EnterPhase(Phase.Asserting, now);
        }

        // One parity report carries both numbers: relayed loot events * GoldRange + wallet.
        private const int GoldRange = 100000;

        private static void SendHostTotals()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(PickupSyncPatch.KindParity);
                w.Write((byte)0);
                w.Write(PickupSyncPatch.StatSentTotal * GoldRange + Player.goldWallet.balance);
                w.Flush();
                NetManager.SendMsg(MsgType.LootEvent, ms.ToArray());
            }
        }

        // Counts how often the real purchase ran on this instance. A call the mod suppresses
        // counts as a call that did not complete.
        private static class BuyWatch
        {
            internal static int Calls, Completed, LastSlot = -1;

            internal static void Install() => F4Patches.Harmony.Patch(
                AccessTools.Method(typeof(ItemStoreItem), "Buy"),
                postfix: new HarmonyMethod(typeof(BuyWatch), nameof(After)));

            private static void After(Player __0, bool __result)
            {
                Calls++;
                if (__result) Completed++;
                LastSlot = __0 != null ? __0.playerID : -1;
            }
        }

        // Client-side early exit (failed leg): signal done, then assert so the
        // failure evidence still lands in both transcripts.
        private void FinishClientLeg(float now)
        {
            PickupSyncPatch.SendScenarioDone();
            EmitCaptureMarker("store-end");
            LogEconomyState("post-store");
            EnterPhase(Phase.Asserting, now);
        }
        private void RunAssertions()
        {
            DebugMarkers.StatusText = "phase=assert";
            if (!_endMarkerSent)
            {
                _endMarkerSent = true;
                EmitCaptureMarker("assert");
            }
            var scripts = GameController.playerScripts;
            int own = _host.IsHostRole ? 1 : InputCapture.LocalSlot; // the collector slot
            if (scripts == null || own >= scripts.Length || scripts[own] == null)
            {
                _host.Fail("loot-state", $"collector slot {own} has no player at assertion time");
                _host.Finish();
                return;
            }

            // ── 1. GOLD: the wallet holds exactly the collected coins minus one price. ──
            int gold = Player.goldWallet.balance;
            int collected = GameController.levelGold - _levelGoldBefore;
            int goldExpected = _goldBefore + collected - _price;
            string goldDetail = $"wallet {_goldBefore} + collected {collected} - price {_price} = {goldExpected}, actual {gold}";
            if (collected > 0 && gold == goldExpected) _host.Pass("gold-state", goldDetail);
            else _host.Fail("gold-state", goldDetail);

            // A purchase for gold leaves everybody's platinum alone, also the host's, whose wallet is
            // lent to the buyer meanwhile.
            int plat = Player.platWallet.balance;
            if (plat == _platAtStore) _host.Pass("platinum-kept", $"{plat} before and after the purchase");
            else _host.Fail("platinum-kept", $"{_platAtStore} -> {plat}");

            // ── 2. HEALTH: exact heal delta on the collector slot. ───────────
            int hpNow = scripts[own].health.CurrentHealthValue;
            int healExpected = PickupSyncPatch.LastRelayedHealAmount;
            int hpDelta = hpNow - _hpBefore;
            if (healExpected > 0 && hpDelta == healExpected)
                _host.Pass("heal-state", $"hp {_hpBefore} -> {hpNow} (+{hpDelta}, relayed amount {healExpected})");
            else
                _host.Fail("heal-state", $"hp {_hpBefore} -> {hpNow} (delta {hpDelta}, expected {healExpected})");

            // ── 3. RELIC: inventory contains the fixed id on BOTH instances. ──
            bool hasRelic = scripts[own].inventory.ContainsItem(RelicId);
            if (hasRelic) _host.Pass("relic-state", $"{RelicId} present in slot {own} inventory");
            else _host.Fail("relic-state", $"{RelicId} MISSING from slot {own} inventory");

            // ── 4. RACE SAFETY: host sent == client applied (parity report),
            // and no phantom ground items remain near the meet point. ────────
            int sent = PickupSyncPatch.StatSentTotal;
            int applied = PickupSyncPatch.StatAppliedTotal;
            if (_host.IsHostRole)
            {
                if (sent >= 3) _host.Pass("event-parity-host", $"relayed {sent} loot events; client must apply exactly {sent}");
                else _host.Fail("event-parity-host", $"only {sent} loot events relayed (expected >= 3)");
            }
            else
            {
                int totals = PickupSyncPatch.LastParitySentTotal;
                int reported = totals < 0 ? -1 : totals / GoldRange;
                int hostGold = totals < 0 ? -1 : totals % GoldRange;
                if (hostGold == gold) _host.Pass("wallets-agree", $"{gold} gold on both instances");
                else _host.Fail("wallets-agree", $"{gold} gold here, {hostGold} on the host");
                if (reported >= 3 && applied == reported)
                    _host.Pass("event-parity-client", $"applied {applied} == host-reported {reported}");
                else
                    _host.Fail("event-parity-client", $"applied {applied} vs host-reported {reported}");
            }
            int leftovers = CountActivePickupsNear(_meetPos, 4f) + CountActivePickupsNear(_storePos, 4f);
            _host.None("no-phantom-items", leftovers, _mostPickups, "pickups that lay near the meet point and the store are still there");

            // ── 6. STORE: purchased id present on BOTH instances and no store
            // item object survives on EITHER. ────────────────────────────────
            bool storeBought = scripts[own].inventory.ContainsItem(StoreItemId);
            if (storeBought) _host.Pass("store-state", $"{StoreItemId} present in slot {own} inventory");
            else _host.Fail("store-state", $"{StoreItemId} MISSING on this instance");

            int survivingStores = CountStoresNear(_storePos, 3f);
            _host.None("store-consumed", survivingStores, _mostStores, "store items that stood there are still there on this instance");

            // The guest never executes a purchase itself; it applies the host's exactly once.
            int runs = BuyWatch.Completed, applies = NpcOwnershipPatch.StoreApplyCount;
            string onceDetail = $"executed here x{runs}, applied from the relay x{applies}";
            if (runs == (_host.IsHostRole ? 1 : 0) && applies == (_host.IsHostRole ? 0 : 1)) _host.Pass("store-once", onceDetail);
            else _host.Fail("store-once", onceDetail);

            _host.Finish();
        }

        private static bool BothWizardsReady(Player[]? scripts)
        {
            if (scripts == null) return false;
            string scene = SceneManager.GetActiveScene().name;
            if (scene == "InitialLoad" || scene == "TitleScreen") return false;
            int own = InputCapture.LocalSlot;
            if (own < 0 || own >= scripts.Length) return false;
            int other = own == 0 ? 1 : 0;
            if (other >= scripts.Length) return false;
            return scripts[own] != null && scripts[other] != null;
        }

        private static string DescribeSetupState(Player[]? scripts)
        {
            return "wizards missing after timeout: "
                + $"scene={SceneManager.GetActiveScene().name}"
                + $", scripts={(scripts == null ? "null" : scripts.Length.ToString())}";
        }

        private static int CountActivePickupsNear(Vector2 center, float radius)
        {
            int count = 0;
            float r2 = radius * radius;
            foreach (var g in SceneThings.All<Gold>())
                if (g != null && g.gameObject.activeSelf && ((Vector2)g.transform.position - center).sqrMagnitude <= r2)
                    count++;
            foreach (var h in SceneThings.All<HealthPowerup>())
                if (h != null && h.gameObject.activeSelf && ((Vector2)h.transform.position - center).sqrMagnitude <= r2)
                    count++;
            foreach (var i in SceneThings.All<ItemDrop>())
                if (i != null && i.gameObject.activeSelf && ((Vector2)i.transform.position - center).sqrMagnitude <= r2)
                    count++;
            return count;
        }

        private static int CountStoresNear(Vector2 center, float radius)
        {
            int count = 0;
            foreach (var s in SceneThings.All<ItemStoreItem>())
                if (s != null && s.gameObject != null && ((Vector2)s.transform.position - center).sqrMagnitude <= radius * radius)
                    count++;
            return count;
        }

        // Per-instance economy summary — paired-transcript equality evidence.
        private void LogEconomyState(string tag)
        {
            Plugin.Log.LogInfo(
                $"[AUTOTEST-ECONOMY] {tag} role={(_host.IsHostRole ? "host" : "client")} " +
                $"gold={Player.goldWallet.balance} levelGold={GameController.levelGold} " +
                $"totalGold={GameController.totalGold} sent={PickupSyncPatch.StatSentTotal} " +
                $"applied={PickupSyncPatch.StatAppliedTotal}");
        }

        // HOST bootstrap — verbatim coop-move-smoke ordering guards.
        private void SetupHostSide(float now)
        {
            if (!_gameStarted)
            {
                var ts = SceneThings.One<TitleScreen>();
                if (ts == null) return;
                GameController.coopOn = true;
                ts.StartGame(loadPvP: false);
                _gameStarted = true;
                _setupT0 = now;
                _host.Note("game-start-triggered", "TitleScreen.StartGame + coopOn (real title-menu action)");
                return;
            }
            if (now - _setupT0 < P1SpawnDelaySec) return;
            if (GameController.p1Joined) return;
            if (now < _nextRetry) return;
            _nextRetry = now + SpawnRetrySec;
            var ui = CharacterSelectUI.P1CharacterSelectUI;
            if (ui == null || !ui.activated) return;
            try
            {
                var rewired = ReInput.players.GetPlayer(0);
                if (rewired == null) return;
                var dev = new ChaosInputDevice(rewired);
                if (ReInput.controllers.Keyboard != null)
                    dev.SetPrimaryController(ReInput.controllers.Keyboard);
                AccessTools.Field(typeof(PlayerCharacterSelectUI), "playerInputDev").SetValue(ui, dev);
                ui.SpawnPlayer();
                ui.Disable(false);
                _host.Note("host-wizard-spawned", "P1 panel SpawnPlayer executed (real join path)");
            }
            catch (System.Exception e)
            {
                _host.Fail("host-wizard-spawned", $"panel join threw: {Thrown.Short(e)}");
                _host.Finish();
            }
        }

        private void EmitCaptureMarker(string label)
        {
            CoverageProbe.Hit("F7.scenario.capture-marker");
            Plugin.Log.LogInfo($"[AUTOTEST-CAPTURE] label={label}");
        }
    }
}
#endif

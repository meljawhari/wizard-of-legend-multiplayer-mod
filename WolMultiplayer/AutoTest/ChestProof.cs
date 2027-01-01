#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // chest-diag: collects many chest results in one run for the [Chest] diagnostic (ChestSyncPatch).
    // The host loads one floor of every biome in turn; each instance logs its own chests, and the host
    // moves on when every guest has reported its floor complete. Nobody walks or fights.
    // PASS only means that the results were collected. Whether they agree is decided by comparing the
    // "[Chest] final" lines of the instances, so this scenario proves nothing about synchronisation.
    //
    // chest-sync: the same floors, but each guest compares its chests with the host's: where they are,
    // what kind, which elements, and the ids of the mimics. The host raises its own chances, and drops
    // one chest of each kind per floor the way a dying enemy does. On the first floor the host's
    // wizard walks to the plain one and hits it until it opens; it must open on every guest too.
    // On the other floors the host puts all wizards next to some crates or pots and hits one; each
    // guest hits another. What still stands must then be the same everywhere. The host also knocks a barrel away, which must
    // explode in the same place on all screens (compared by the recordings).
    // Guest 1 knocks another one away with a blow of its own. The host pushes a third one on its own screen only, and guest 1 a fourth on
    // its own only: all barrels must come to lie at the same places. When the host's word breaks a barrel, a hit is still waiting there
    // to be carried out, as when both came in one frame: it must stay broken (barrel-stays-broken-*).
    // The broken barrel is also put 3 units aside on the guest's screen, and must still explode where the host's does (barrel-slides-as-the-hosts-*, and the
    // comparison of the recordings for the place). Without the fix: PropSync.cs, Tick without TellSlides() or CarrySlides(): both fail.
    // Without the fixes: PropSync.cs, Tick without TellBarrels() or without CarryBarrels(): same-as-host-* fails where there are barrels.
    // ChestSyncPatch.cs without StandsStill: same-as-host-* fails, the chests that were there from the start hang in the air.
    // PropSync.cs, Break without QueueChangeState(string.Empty, ...): barrel-stays-broken-* fails. Describe with Vector2.zero in place of
    // _push: the comparison of the recordings finds the third screen's explosion elsewhere (3 instances).
    // On each guest a blow of the host's wizard, struck there alone, must leave a prop standing that can have no health, as the shields on
    // walls (others-blow-spares-*), and the own wizard's blow must break the same one after that (own-blow-breaks-*, reported only if not).
    // PropSync.cs, HitPrefix without raising it: the first fails, "died of it". HitFinalizer without RemoveMod: both fail.
    // Real shields hang in few rooms. So on Earth, Fire and Air the host has one for each guest put near the wizards, on every screen, both kinds in
    // turn: others-blow-spares-shield-* and own-blow-breaks-shield-*. The result says which kind it was. same-as-host-* then shows it broken everywhere.
    // mimic-shakes-here: a guest's closed mimics shake when the host's do, and never by themselves. That it is at the same moment the comparison of the
    // recordings says. Without the fix: MimicShake.cs, Show (return at once): none shown. Looks (return true): some by themselves.
    // mimic-first-shakes-told: a mimic shakes in the frame it is made, before it has its number, and the host says so once it has it. Whether the guests show it with the host the comparison of the
    // recordings says. Without the fix: MimicShake.cs, TellTheFirst (return at once): none told.
    // Elemental chests (StruckSync.cs): the host's own copy alone is struck, on the first floor while the guests look on, later in other
    // orders, on the fourth until it opens. Each guest strikes its own copy alone, the first time with a wrong element, then with the
    // right one: that must change nothing. The same with a candle where there are any. Without the fix: elemental-chest-here and same-as-host-* fail.
    // Then guest 1 strikes the elemental chest like a player and knocks a barrel away, as all others see it: OthersBlowsProof.cs.
    // With 3 instances a guest's own blows on the chests are struck on the third screen by its copy of the first guest's wizard.
    // Where tall grass grows (Earth), the host and then each guest cuts some near its own wizard: what still stands must be the same too.
    // On every floor the floor traps must change their phase at the same time as the host's
    // (TrapPhaseWatch); after the rejoin that also shows a joiner falls into step. Spikes that move by
    // themselves must end in the same state.
    // The game throws the first rooms of Earth away and builds them anew, and a thing has broken in them by then (layout-thrown-away): no guest may look for it in the new ones.
    // Without the fix (PropSync.OnLayoutAgain: do nothing) props-Earth fails, "1 not found".
    // On the last floor some trap groups are switched on and off (TrapSwitchRig); the guests must have the
    // same ones on, and after the rejoin without having heard or seen old switches.
    // On the last floor the guests leave, the host opens a chest, and they
    // rejoin, and compare again. A guest dials only when the host has seen that nobody is left. The host's state travels in a file in the temp folder, so the
    // comparison does not depend on the messages under test.
    [Scenario("chest-diag", Diag)]
    [Scenario("chest-sync", Sync)]
    internal sealed class ChestProof : IAutoTestScenario
    {
        private const int Diag = 0, Sync = 1;

        private enum Phase { Boot, Connect, Hub, LeaveHub, Floor, Open, Leave, Redial, Back, Hold, Done }

        private const string TwiceBuiltFloor = "Earth"; // its first rooms are thrown away
        private int _shownBefore, _ownBefore, _lostBefore; // what the props-* of the floors before have judged

        private static readonly string[] Floors = { "Ice", "Earth", "Fire", "Air", "Lightning" };

        private const float ConnectTimeoutSec = 120f;
        private const float RedialSec = 5f;
        private const float HubTimeoutSec = 210f;
        private const float FloorTimeoutSec = 120f;
        private const float GuestsGiveUpSec = 30f; // the host waits longer: a guest gives up a floor and goes on
        private const float SettleSec = 3f;   // Start of the replacements, and mimics sent by the host
        private const float HoldSec = 5f;     // host stays until the guests have finished

        private const float RejoinTimeoutSec = 210f;
        private const float CompareSec = 0.6f;
        private const int WantedMatches = 3;  // in a row
        private const float DropSec = 0.3f;   // the last dropped chest has run Start by then

        private static readonly string StatePath = StageFile.PathOf("chest-sync");
        private static readonly ReadBehind StateFile = new ReadBehind(StatePath);
        private long _published;

        // As long as the one before is not written, this one is left out: the next follows.
        private void Tell(params string[] lines)
        {
            if (WriteBehind.IsOver(_published)) _published = WriteBehind.Put(StatePath, string.Join("\n", lines));
        }
        private static readonly Vector2[] DropAt =
            { new Vector2(3f, 0f), new Vector2(-3f, 0f), new Vector2(0f, 3f), new Vector2(0f, -3f) };

        // One chest or mimic. A mimic moves, so only its id and name count.
        private sealed class Item
        {
            public string What = "";
            public Vector2 At;
            public override string ToString() =>
                string.Format(CultureInfo.InvariantCulture, "{0}|{1:F2}|{2:F2}", What, At.x, At.y);
        }

        private readonly IScenarioHost _host;
        private readonly bool _sync;
        private readonly int _guests;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady;
        private readonly HubRendezvous _beat = new HubRendezvous(0);
        private readonly bool[] _guestReady = new bool[NetManager.MaxSlots];

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextDial;
        private int _floor;
        private bool _floorDone;
        private int _chests;

        // chest-sync
        private int _drops;
        private readonly List<Vector2> _dropped = new List<Vector2>(); // where, on this floor
        private float _nextStep;
        private int _matches;
        private string _difference = "";
        private readonly TrapPhaseWatch _traps = new TrapPhaseWatch();
        private string _hostTraps = "";
        private readonly TrapSwitchRig _switches = new TrapSwitchRig();
        private readonly StageFile _allLeft = new StageFile("chest-sync-left"); // host: "yes" once no guest is there
        private readonly OthersBlowsProof _others;
        private string _hostSwitches = "";

        // chest-sync, first floor: opening the plain chest
        private const string OpenedMark = "opened";
        private const float OpenSec = 30f;        // host: walk there and hit it
        private const float OpenHereSec = 10f;    // guest: after the host's is open
        private const float HitRange = 1.5f;
        private const float HitEverySec = 0.6f;
        private readonly BotWalk _walk = new BotWalk();
        private Vector2 _plainAt;
        private float _openedAt = -1f, _nextHit;
        private bool _openChecked, _openJudged, _hitting;

        public string[] RequiredTags => _sync
            ? new[] { "CH.plain", "CH.party", "CH.elemental", "CH.mimic", "CH.room-mimic", "CH.prop", "CH.shield", "CH.grass", "CH.struck", "CH.rejoin" }
            : new string[0];
        public string[] ResidueTags => new string[0];

        public ChestProof(IScenarioHost host, int mode)
        {
            _host = host;
            _sync = mode == Sync;
            if (_sync && host.IsHostRole)
            {
                StageFile.Remove(StatePath);
                _allLeft.Clear();
            }
            _others = new OthersBlowsProof(host);
            _guests = Plugin.AutoTestExpectedClients.Value;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            _hubReady = new HubRendezvous(_guests);
            InputCapture.SetScriptedProvider(BotInput);
            if (_sync && !host.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PropSync), "Show"),
                    prefix: new HarmonyMethod(typeof(ChestProof), nameof(AHitWaits)), postfix: new HarmonyMethod(typeof(ChestProof), nameof(GoesAstray)));
        }

        // Guest: barrels that the host's word has just broken, with the frame.
        private static readonly List<KeyValuePair<ExplosiveBarrel, int>> _hitAndBroken = new List<KeyValuePair<ExplosiveBarrel, int>>();

        private static void AHitWaits(Destructible __0, PropBroken __1, bool __2)
        {
            if (__2 || __1.End != PropEnd.Killed || !(__0 is ExplosiveBarrel barrel) || barrel.fsm == null || !barrel.fsm.HasState("Hurt")) return;
            Diagnostics.SyncRecorder.StepApart("a broken barrel is hit too");
            barrel.fsm.QueueChangeState("Hurt", false);
            _hitAndBroken.Add(new KeyValuePair<ExplosiveBarrel, int>(barrel, Time.frameCount));
        }

        // Guest: and then it slides somewhere else than the host's, as after a push that only this screen's physics gave it.
        private const float Stray = 3f; // twice what the comparison lets an attack be apart
        private const float SlidesFor = 0.5f; // it explodes a quarter of a second after it broke
        private static readonly List<KeyValuePair<int, float>> _astray = new List<KeyValuePair<int, float>>(); // the shifts until then, and when that was

        private static void GoesAstray(Destructible __0, PropBroken __1, bool __2)
        {
            if (__2 || __1.End != PropEnd.Killed || !(__0 is ExplosiveBarrel barrel) || barrel.rigidbody2D == null) return;
            Diagnostics.SyncRecorder.StepApart("a broken barrel lies elsewhere");
            var at = barrel.transform.position + Stray * Vector3.up;
            barrel.transform.position = at;
            barrel.rigidbody2D.position = at;
            _astray.Add(new KeyValuePair<int, float>(PropSync.StatSlid, Time.time));
        }

        private void LookAtStrayBarrels()
        {
            if (_astray.Count == 0 || Time.time - _astray[0].Value < SlidesFor) return;
            string name = "barrel-slides-as-the-hosts-" + SceneManager.GetActiveScene().name;
            if (PropSync.StatSlid > _astray[0].Key) _host.Pass(name, "it was put right on its way");
            else _host.Fail(name, "it slid on its own way until it exploded");
            _astray.RemoveAt(0);
        }

        private void LookAtHitBarrels()
        {
            LookAtStrayBarrels();
            for (int i = _hitAndBroken.Count - 1; i >= 0; i--)
            {
                var barrel = _hitAndBroken[i].Key;
                if (Time.frameCount < _hitAndBroken[i].Value + 3) continue; // its next Update carries out what waits
                _hitAndBroken.RemoveAt(i);
                string state = barrel == null || barrel.destroyed ? "exploded" : barrel.fsm.currentStateName;
                string name = "barrel-stays-broken-" + SceneManager.GetActiveScene().name;
                if (state == "exploded" || state == "Dead") _host.Pass(name, state);
                else _host.Fail(name, state);
            }
        }

        // A guest taps Confirm while it waits for the host to load the next floor.
        private InputState BotInput()
        {
            var state = new InputState();
            if (_host.IsHostRole)
            {
                if (_phase == Phase.Open && _openedAt < 0f) WalkAndHit(state, _plainAt);
                else LetGo(state);
                return state;
            }
            if (_others.Target is Vector2 at)
            {
                WalkAndHit(state, at);
                return state;
            }
            LetGo(state);
            if (_phase == Phase.Floor && _floor == 0 && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
                _hubReady.Beat(state);
            else if (_phase == Phase.Hold || (_phase == Phase.Floor && _floorDone && !CheckingOpen))
                _beat.Beat(state);
            return state;
        }

        public void Tick(float now)
        {
            LookAtHitBarrels();
            _others.Look();
            if (_sync && Array.IndexOf(Floors, SceneManager.GetActiveScene().name) >= 0 && WizardsPresent())
            {
                _traps.Tick();
                if (SceneManager.GetActiveScene().name == Floors[Floors.Length - 1] && FloorReady) _switches.Tick(now);
            }
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_host.IsHostRole);
                    Enter(Phase.Connect, now);
                    break;
                case Phase.Connect: TickConnect(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.LeaveHub:
                    if (_hubReady.Poll(_host, now - _phaseStart) != Gate.Open) break;
                    if (_sync)
                    {
                        F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), "GetMiscRoom"),
                            prefix: new HarmonyMethod(typeof(ChestProof), nameof(RoomWithChest)));
                        RaiseChances();
                    }
                    LoadFloor(now);
                    break;
                case Phase.Floor: TickFloor(now); break;
                case Phase.Open: TickOpen(now); break;
                case Phase.Leave:
                    if (SceneManager.GetActiveScene().name == "TitleScreen" && !LoadingScreen.loading) Enter(Phase.Redial, now);
                    else if (now - _phaseStart > RejoinTimeoutSec) Abort("left", "never back at the title");
                    break;
                case Phase.Redial: TickRedial(now); break;
                case Phase.Back: TickBack(now); break;
                case Phase.Hold:
                    if (_sync && _host.IsHostRole) Publish(now);
                    if (now - _phaseStart < HoldSec) break;
                    _phase = Phase.Done;
                    if (_chests > 0) _host.Pass("chests-seen", $"{_chests} chests on {Floors.Length} floors");
                    else _host.Fail("chests-seen", $"no chest on {Floors.Length} floors");
                    _host.Finish();
                    break;
            }
        }

        private static bool FloorReady => NetManager.IsHost ? !SpawnSync.HostGenActive : FloorLootSync.GuestFloorReady;

        private void Enter(Phase phase, float now) { _phase = phase; _phaseStart = now; }

        private void Abort(string check, string detail)
        {
            _phase = Phase.Done;
            _host.Fail(check, detail);
            _host.Finish();
        }

        private void TickConnect(float now)
        {
            if (F4Mesh.Joined(_host.IsHostRole, _guests))
            {
                _host.Pass("joined", _host.IsHostRole ? $"{_guests} guests" : $"slot {NetManager.OwnSlot}");
                Enter(Phase.Hub, now);
                return;
            }
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + RedialSec;
                F4Mesh.StartOurRole(false);
            }
            if (now - _phaseStart > ConnectTimeoutSec) Abort("joined", $"not connected in {ConnectTimeoutSec}s");
        }

        private void TickHub(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { _phase = Phase.Done; _host.Finish(); return; }
            if (WizardsPresent())
            {
                Gate gate = ScenarioGates.PollHub(_host, now);
                if (gate == Gate.Failed) _phase = Phase.Done;
                if (gate == Gate.Open) Enter(_host.IsHostRole ? Phase.LeaveHub : Phase.Floor, now);
                return;
            }
            if (now - _phaseStart > HubTimeoutSec) Abort("hub-ready", $"wizards missing after {HubTimeoutSec}s");
        }

        private void LoadFloor(float now)
        {
            _floorDone = false;
            _drops = 0;
            _dropped.Clear();
            _propHit = false;
            _shieldsTold = "";
            _shields.Clear();
            _grassCut = null;
            ForgetReady();
            _host.Note("load-floor", Floors[_floor]);
            if (_sync && Floors[_floor] == MimicFloor) ChestSyncPatch.SetChances(0f, 0f, 2f);
            if (_sync && _floor == Floors.Length - 1) ChestSyncPatch.SetChances(0f, 0f, 0f); // its own chests are plain
            if (_sync && Floors[_floor] == TwiceBuiltFloor) LayoutThrownAway.Arm();
            GameController.LoadLevel(Floors[_floor]);
            Enter(Phase.Floor, now);
        }

        private void TickFloor(float now)
        {
            bool last = _floor == Floors.Length - 1;
            if (_sync && _host.IsHostRole && last && _floorDone && NetManager.PeerSlotCount == 0)
            {
                _host.Pass("guests-left", "every guest left the last floor");
                string first = $"{MimicShake.FirstTold} shakes that came before the mimic had its number";
                if (MimicShake.FirstTold > 0) _host.Pass("mimic-first-shakes-told", first);
                else _host.Fail("mimic-first-shakes-told", first);
                OpenChestForJoiners();
                ForgetReady();
                _allLeft.Write("yes");
                Enter(Phase.Back, now);
                return;
            }
            if (!NetManager.IsConnected && !(_sync && _host.IsHostRole && last))
            {
                Abort("connection", $"lost on floor {Floors[_floor]}");
                return;
            }
            string scene = SceneManager.GetActiveScene().name;

            if (!_floorDone)
            {
                float generatedAt = ChestSyncPatch.GeneratedAt;
                if (scene == Floors[_floor] && !LoadingScreen.loading && WizardsPresent() &&
                    generatedAt >= 0f && Time.unscaledTime - generatedAt > SettleSec &&
                    (!_sync || (_host.IsHostRole ? AllDropped(now) : SameAsHost(now))))
                {
                    _host.Pass("floor-" + scene, $"{ChestSyncPatch.FinalCount} chests");
                    if (_sync && _host.IsHostRole && scene == TwiceBuiltFloor)
                    {
                        if (LayoutThrownAway.Broke != "") _host.Pass("layout-thrown-away", LayoutThrownAway.Broke + " broke in the first rooms");
                        else _host.Fail("layout-thrown-away", "proves nothing: the first rooms stayed, or nothing broke in them");
                    }
                    FloorIsDone(now);
                }
            }
            else if (_host.IsHostRole)
            {
                if (_sync) Publish(now);
                if (!(_sync && last) && AllGuestsReady())
                {
                    if (_sync && _floor == 0 && _openedAt < 0f) Enter(Phase.Open, now);
                    else if (++_floor < Floors.Length) LoadFloor(now);
                    else Enter(Phase.Hold, now);
                    return;
                }
            }
            else if (scene == Floors[_floor + 1]) // the host moved on
            {
                if (_sync && _floor == 0 && !_openChecked)
                {
                    _openChecked = true;
                    _host.Fail("chest-opens-here", "the host moved on before this guest had looked");
                }
                _floor++;
                _floorDone = false;
                Enter(Phase.Floor, now);
                return;
            }

            else if (_sync && _floor == 0 && !_openChecked) CheckOpen(now);

            if (_phase != Phase.Floor || now - _phaseStart <= FloorTimeoutSec + (_sync && _host.IsHostRole ? GuestsGiveUpSec : 0f)) return;
            if (_sync && !_host.IsHostRole && !_floorDone && scene == Floors[_floor] && WizardsPresent())
            {
                // The other floors still have their turn.
                _host.Fail("floor-" + scene, $"not the same after {FloorTimeoutSec}s {_difference}");
                NextFloorAnew();
                Enter(Phase.Floor, now);
                FloorIsDone(now);
                return;
            }
            Abort("floor-" + Floors[_floor], $"{(_floorDone ? "others not ready" : "not complete")} " +
                                                 $"after {FloorTimeoutSec}s, scene={scene} {_difference}");
        }

        private void FloorIsDone(float now)
        {
            _floorDone = true;
            _chests += ChestSyncPatch.FinalCount;
            if (_sync && _floor == 0) GameController.PauseAllPlayers(false); // nobody came through a portal
            if (!_host.IsHostRole && _floor == Floors.Length - 1) LastFloorDone(now);
        }

        // ---- chest-sync, host ----

        private static void RaiseChances() => ChestSyncPatch.SetChances(0.15f, 0.3f, 0.6f);

        // Whether a floor gets a treasure room is chance. On this one the generator gets one in place of
        // the merchant's room, which it always builds, and every chest that can becomes a mimic.
        private const string MimicFloor = "Fire", ChestRoom = "tr_bl_nsew_freeChest";

        // On the last floor it is a plain one, opened for the joiners.
        private static bool RoomWithChest(ref RoomStub __result)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != MimicFloor && scene != Floors[Floors.Length - 1]) return true;
            var rooms = (Dictionary<MapDirections, List<RoomStub>>)AccessTools.Field(typeof(LayoutGenerator), "mainRoomDict").GetValue(null);
            var built = (List<RoomStub>)AccessTools.Field(typeof(LayoutGenerator), "createdRoomsList").GetValue(null);
            foreach (var list in rooms.Values)
            {
                RoomStub room = list.Find(r => r.name.Equals(ChestRoom, StringComparison.OrdinalIgnoreCase));
                if (room == null) continue;
                if (Level.CurrentRoomList.Exists(r => r.name.Equals(ChestRoom, StringComparison.OrdinalIgnoreCase))) return true; // by chance
                // The game builds no room twice in a run and would take it for placed already.
                built.RemoveAll(r => r == room);
                __result = room;
                return false;
            }
            throw new InvalidOperationException("no room " + ChestRoom);
        }

        private static void ProtectWizards() // from the mimics
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null) wizard.health.invulnerable = true;
        }

        private bool SwitchesPressed()
        {
            string state = _switches.Describe();
            _difference = "(" + state + ")";
            if (state != TrapSwitchRig.Mark + TrapSwitchRig.Expected) return false;
            _host.Pass("trap-switches", state);
            return true;
        }

        // One chest of each kind, one after the other, so that each Start meets its own chances.
        private bool AllDropped(float now)
        {
            ProtectWizards();
            if (now < _nextStep) return false;
            _nextStep = now + DropSec;
            if (_drops == DropAt.Length)
            {
                if (_floor == Floors.Length - 1 && !SwitchesPressed()) return false;
                RaiseChances();
                if (_floor > 0) HostHitsProp();
                if (_floor > 0) StrikeElemental(ElementalAt(_dropped[(int)ChestKind.Elemental]), Blows[_floor]);
                StrikeCandle();
                CutGrass(3);
                return true;
            }
            var kind = (ChestKind)_drops;
            ChestSyncPatch.SetChances(kind == ChestKind.Party ? 2f : 0f, kind == ChestKind.Elemental ? 2f : 0f,
                                      kind == ChestKind.Mimic ? 2f : 0f);
            Vector2 at = (Vector2)GameController.playerScripts[0].transform.position + DropAt[_drops++];
            if (kind == ChestKind.Plain) _plainAt = at;
            _dropped.Add(at);
            var chest = (GameObject)UnityEngine.Object.Instantiate(TreasureChest.Prefab, at, Quaternion.identity);
            chest.GetComponent<TreasureChest>().lootTableName = "TreasureChest";
            ChestSyncPatch.HostDropped(at);
            return false;
        }

        // ---- chest-sync, breaking props (every floor but the first) ----

        private const float PropRange = 15f;
        private const float GrassRange = 25f; // a guest's word counts up to 30
        private const float BarrelPush = 15f;
        private bool _propHit;      // by the own wizard, on this floor
        private int? _grassCut;     // the same, null = not tried yet

        // What one hit of a wizard breaks, the nearest first. A barrel would take others with it.
        private static List<Destructible> BreakableFrom(Vector2 from, List<Destructible> breakable)
        {
            var props = breakable.FindAll(p => Vector2.Distance(p.transform.position, from) <= PropRange);
            props.Sort((a, b) => Vector2.Distance(a.transform.position, from).CompareTo(Vector2.Distance(b.transform.position, from)));
            return props;
        }

        // Searches the whole scene: once per step, or the game stands still.
        private List<Destructible> Breakable()
        {
            var props = PropSync.Standing();
            props.RemoveAll(_shields.Contains); // each is for one guest
            props.RemoveAll(p => p is ExplosiveBarrel || p.health == null || p.health.invulnerable || p.health.deathProof.CurrentValue ||
                                 p.fsm == null || !p.fsm.HasState("Dead"));
            return props;
        }

        private static readonly string[] Shields =
            { "Assets/Prefabs/Environment/CastleBase/ShieldAndSwords.prefab", "Assets/Prefabs/Environment/Air/AirShield.prefab" };
        private const float ShieldSec = 2f;       // until every screen has them: a guest reads the host's file every 0.6 s
        private const float ShieldAlone = 1.5f, ShieldWithin = 8f;
        private readonly List<Destructible?> _shields = new List<Destructible?>(); // by guest, on every screen
        private string _shieldsTold = "";         // for each |x|y
        private float _shieldsAt;

        // Host. Away from the other props, by whose place each screen knows them.
        private void PlaceShields(Vector2 near)
        {
            var taken = PropSync.Standing().ConvertAll(p => (Vector2)p.transform.position);
            for (float far = 2f; far <= ShieldWithin; far++)
                for (int angle = 0; angle < 360 && _shieldsTold.Split('|').Length <= 2 * _guests; angle += 30)
                {
                    Vector2 at = near + (Vector2)(Quaternion.Euler(0f, 0f, angle) * new Vector3(far, 0f));
                    if (taken.Exists(t => Vector2.Distance(t, at) < ShieldAlone)) continue;
                    taken.Add(at);
                    _shieldsTold += string.Format(CultureInfo.InvariantCulture, "|{0:F2}|{1:F2}", at.x, at.y);
                }
            MakeShields();
        }

        private void MakeShields()
        {
            string[] part = _shieldsTold.Split('|');
            for (int i = 1; i + 1 < part.Length; i += 2)
            {
                var at = new Vector2(float.Parse(part[i], CultureInfo.InvariantCulture), float.Parse(part[i + 1], CultureInfo.InvariantCulture));
                var made = (GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get(Shields[(_floor + _shields.Count) % Shields.Length]), at, Quaternion.identity);
                var shield = made.GetComponentInChildren<Destructible>();
                // Else an enemy of the room breaks it before its guest strikes: a cyclops's laser (2026-12-30_18-09-02), one that leapt beside it (2026-12-28_20-27-09).
                // A guest's word that it broke comes through all the same (PropSync), and on a guest only the own wizard's blows count.
                if (NetManager.IsHost) shield.health.invulnerable = true;
                _shields.Add(shield);
            }
            _host.Note("shields", $"{_shields.Count} on {Floors[_floor]}: {_shieldsTold}");
        }

        // Guest: its own one, first struck by another wizard and then by the own one.
        private void StrikeShield(Player own)
        {
            if (_shieldsTold == "") return;
            string name = "shield-" + Floors[_floor];
            var shield = _shields.Count >= NetManager.OwnSlot ? _shields[NetManager.OwnSlot - 1] : null;
            if (shield == null) { _host.Fail("others-blow-spares-" + name, $"no shield for this guest, {_shields.Count} made"); return; }
            // One that is dead already takes no blow: the first check would pass for nothing, the second fail.
            if (shield.fsm == null || shield.fsm.currentStateName == "Dead" || shield.destroyed)
            {
                _host.Fail("own-blow-breaks-" + name, $"nothing was tested: {KindOf(shield)} at {PropSync.HomeOf(shield)} was broken before this step");
                return;
            }
            OthersBlowSpares(shield, name);
            if (Hit(shield, own)) _host.Note("shield-hit", $"{KindOf(shield)} at {PropSync.HomeOf(shield)}");
            else _host.Fail("own-blow-breaks-" + name, $"{KindOf(shield)} at {PropSync.HomeOf(shield)} withstood it after another wizard's blow");
            CoverageProbe.Hit("CH.shield");
        }

        private static string KindOf(Destructible prop) => prop.name.Replace("(Clone)", "");

        private static bool Hit(Destructible prop, Player wizard)
        {
            var info = new AttackInfo
            {
                entity = wizard, skillCategory = wizard.skillCategory, skillID = "Test", damage = 9999,
                attackerPosition = wizard.transform.position
            };
            return prop.health.TakeDamage(info, wizard, true);
        }

        private void HostHitsProp()
        {
            var breakable = Breakable();
            Destructible? middle = null;
            int most = 0;
            foreach (var prop in breakable)
            {
                Vector2 from = prop.transform.position;
                int near = 0;
                foreach (var other in breakable)
                    if (((Vector2)other.transform.position - from).sqrMagnitude <= PropRange * PropRange) near++;
                if (near > most) { most = near; middle = prop; }
            }
            var best = middle == null ? breakable : BreakableFrom(middle.transform.position, breakable);
            if (best.Count <= _guests) { _host.Note("props", $"only {best.Count} close together on {Floors[_floor]}"); return; }
            Vector2 beside = (Vector2)best[0].transform.position + new Vector2(0f, -1.5f);
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null) HostPlaces.Put(wizard, beside);
            KnockBarrelAway(beside, 2f * PropRange, float.MaxValue);
            PushBarrel(beside);
            if (_floor < Floors.Length - 1) PlaceShields(beside); // a joiner of the last floor would not have them
            _propHit = Hit(best[0], GameController.playerScripts[0]);
            if (_propHit) _host.Pass("prop-breaks", $"{best[0].GetType().Name} at {PropSync.HomeOf(best[0])}, {best.Count} close together");
            else _host.Fail("prop-breaks", $"{best[0].GetType().Name} at {PropSync.HomeOf(best[0])} withstood the hit");
        }

        // ---- chest-sync, elemental chests and candles ----

        private const string RightOnce = "+", UntilOpen = "open";
        private static readonly string[] Blows = { RightOnce, "+-+", "+-", UntilOpen, RightOnce }; // by floor; - = a wrong element
        private const float NothingComesSec = 1f; // so long after the guest's own blow it must still be as on the host
        private int _blows;                       // each by another arcana
        private float _ownBlowAt = -1f;
        private bool _ownJudged;

        private static TreasureChestElemental? ElementalAt(Vector2 at) =>
            Array.Find(SceneThings.All<TreasureChestElemental>(), c => Vector2.Distance(c.transform.position, at) < 0.5f);

        // On this screen only.
        private void StrikeElemental(TreasureChestElemental? chest, string blows)
        {
            if (chest == null) { _host.Fail("elemental-chest", "none on " + Floors[_floor]); return; }
            byte[] order = ChestSyncPatch.ElementsOf(chest);
            if (blows == UntilOpen) blows = new string('+', order.Length);
            int solved = StruckSync.SolvedOf(chest);
            foreach (char blow in blows)
            {
                if (chest.destroyed) break;
                int element = order[solved % order.Length];
                StrikeAlone(chest, (ElementType)(blow == '+' ? element : (element + 1) % 5));
                solved = blow == '+' ? solved + 1 : 0;
            }
            _host.Note("elemental-struck", $"{blows} on {Floors[_floor]}: {StruckSync.SolvedOf(chest)} of {order.Length} solved, open: {chest.destroyed}");
            CoverageProbe.Hit("CH.struck");
        }

        // By a wizard of a guest's too: on the host by each in turn, on the third screen by the first guest's.
        private void StrikeAlone(Destructible thing, ElementType element)
        {
            int slot = _host.IsHostRole ? (_floor + 1) % (_guests + 1) : Mathf.Min(InputCapture.LocalSlot, 1);
            var wizard = GameController.playerScripts[slot];
            thing.health.TakeDamage(new AttackInfo
            {
                entity = wizard, skillCategory = wizard.skillCategory, skillID = "Test" + _blows++, damage = 1, elementType = element,
                attackerPosition = thing.transform.position + Vector3.down
            }, wizard, true);
        }

        // The host the first one in a fixed order, a guest the last.
        private void StrikeCandle()
        {
            var candles = Array.FindAll(SceneThings.All<Candle>(), c => c.health != null && !StruckSync.Out(c));
            if (candles.Length < 2) { _host.Note("candle", "none on " + Floors[_floor]); return; }
            Array.Sort(candles, (a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x)
                                                                                         : a.transform.position.y.CompareTo(b.transform.position.y));
            var candle = candles[_host.IsHostRole ? 0 : candles.Length - 1];
            StrikeAlone(candle, ElementType.Water);
            _host.Note("candle", $"at {(Vector2)candle.transform.position} on {Floors[_floor]}, out here: {StruckSync.Out(candle)}");
        }

        // As a swing of the own wizard does. Fewer on a guest, so that what the host cut must come from its word.
        private void CutGrass(int most)
        {
            var own = GameController.playerScripts[InputCapture.LocalSlot];
            Vector2 from = own.transform.position;
            var near = Array.FindAll(SceneThings.All<TallGrass>(),
                g => _host.IsHostRole || Vector2.Distance(g.transform.position, from) <= GrassRange);
            Array.Sort(near, (a, b) => Vector2.Distance(a.transform.position, from).CompareTo(Vector2.Distance(b.transform.position, from)));
            _grassCut = Mathf.Min(most, near.Length);
            for (int i = 0; i < _grassCut; i++) near[i].CutGrass(new AttackInfo { entity = own }, own);
            if (_grassCut == 0) return;
            CoverageProbe.Hit("CH.grass");
            _host.Note("grass-cut", $"{_grassCut} of {near.Length} on {Floors[_floor]}");
        }

        // On this screen only, as by a hit that the others did not see. The others' must come to lie there, or a guest's go back.
        private void PushBarrel(Vector2 wizards)
        {
            // The host the farthest one and guest 1 the next: both must not take the same.
            var barrels = PropSync.Standing().FindAll(p => p is ExplosiveBarrel && p.rigidbody2D != null);
            barrels.Sort((a, b) => Vector2.Distance(PropSync.HomeOf(b), wizards).CompareTo(Vector2.Distance(PropSync.HomeOf(a), wizards)));
            int which = _host.IsHostRole ? 0 : 1;
            if (barrels.Count <= which) { _host.Note("barrel-pushed", "none left on " + Floors[_floor]); return; }
            bool went = barrels[which].ApplyKnockback(new AttackInfo { canHitStun = true, knockbackVector = BarrelPush * Vector2.left });
            _host.Note("barrel-pushed", $"at {PropSync.HomeOf(barrels[which])}, {went}");
        }

        // Far from the props that the wizards hit, which its explosion would break. A guest's word counts up to 30 units away.
        private void KnockBarrelAway(Vector2 wizards, float from, float to)
        {
            var barrel = PropSync.Standing().Find(p => p is ExplosiveBarrel && p.health != null && !p.health.invulnerable
                                                       && Vector2.Distance(p.transform.position, wizards) > from
                                                       && Vector2.Distance(p.transform.position, wizards) < to);
            if (barrel == null) { _host.Note("barrel", "none far enough on " + Floors[_floor]); return; }
            var wizard = GameController.playerScripts[InputCapture.LocalSlot];
            bool broke = barrel.health.TakeDamage(new AttackInfo
            {
                entity = wizard, skillCategory = wizard.skillCategory, skillID = "Test", damage = 9999,
                canHitStun = true, knockbackVector = BarrelPush * Vector2.down
            }, wizard, true);
            _host.Note("barrel", $"at {PropSync.HomeOf(barrel)}, broke: {broke}");
        }

        // Guest: another one than the host and the other guests. False while its wizard is not there yet.
        private bool GuestHitsProp()
        {
            var own = GameController.playerScripts[NetManager.OwnSlot];
            var near = BreakableFrom(own.transform.position, Breakable());
            if (near.Count < _guests) return false;
            var prop = near[NetManager.OwnSlot - 1];
            OthersBlowSpares(prop, Floors[_floor]);
            StrikeShield(own);
            _propHit = true;
            if (Hit(prop, own)) _host.Note("prop-hit", $"{prop.GetType().Name} at {PropSync.HomeOf(prop)}");
            else _host.Fail("own-blow-breaks-" + Floors[_floor], $"{prop.GetType().Name} at {PropSync.HomeOf(prop)} withstood it after another wizard's blow");
            if (NetManager.OwnSlot == 1)
            {
                KnockBarrelAway(own.transform.position, PropRange + 5f, 2f * PropRange - 2f);
                PushBarrel(own.transform.position);
            }
            return true;
        }

        // Guest, on this screen only, and not for the recording. A prop that is no shield is made like one for the length of the blow.
        private void OthersBlowSpares(Destructible prop, string where)
        {
            var health = prop.health.healthStat;
            float most = health.ModifiedValue, now = health.CurrentValue;
            bool records = Diagnostics.SyncRecorder.On;
            Diagnostics.SyncRecorder.On = false;
            bool real = most == 0f;
            if (!real) PropSync.SetMost(health, 0f);
            bool likeOne = health.ModifiedValue == 0f && health.CurrentValue == 0f;
            bool died = Hit(prop, GameController.playerScripts[0]);
            string after = $"most {health.ModifiedValue}, now {health.CurrentValue}, protected {prop.health.deathProof.CurrentValue}";
            if (!real)
            {
                PropSync.SetMost(health, most);
                health.CurrentValue = now;
            }
            Diagnostics.SyncRecorder.On = records;
            string name = "others-blow-spares-" + where, what = $"{KindOf(prop)} at {PropSync.HomeOf(prop)}, {(real ? "a real shield" : "made like a shield")}";
            if (_shields.Contains(prop) && !real) { _host.Fail(name, $"{what}: it is none, its most health is {most}"); return; }
            if (!likeOne) _host.Fail(name, what + " could not be made like a shield");
            else if (died) _host.Fail(name, what + " died of it");
            else if (after != "most 0, now 0, protected False") _host.Fail(name, what + " is not as before: " + after);
            else _host.Pass(name, what);
        }

        // Host, while no guest is there. A chest that was dropped is not created for a joiner once it is open (ChestSyncPatch).
        private void OpenChestForJoiners()
        {
            foreach (var chest in SceneThings.All<TreasureChest>())
            {
                if (chest.GetType() != typeof(TreasureChest) || chest.destroyed || _dropped.Exists(at => Vector2.Distance(at, chest.transform.position) < 0.5f)) continue;
                if (Hit(chest, GameController.playerScripts[0])) _host.Pass("open-chest-for-joiners", $"at {(Vector2)chest.transform.position}");
                else _host.Fail("open-chest-for-joiners", $"the one at {(Vector2)chest.transform.position} withstood the hit");
                return;
            }
            _host.Fail("open-chest-for-joiners", "this floor has no plain chest of its own");
        }

        private static TreasureChest? ChestAt(Vector2 at)
        {
            foreach (var chest in SceneThings.All<TreasureChest>())
                if (chest.GetType() == typeof(TreasureChest) && Vector2.Distance(chest.transform.position, at) < 0.5f) return chest;
            return null;
        }

        private void LetGo(InputState state)
        {
            if (_hitting) state.ReleasedButtons.Add("Skill0");
            _hitting = false;
        }

        private void WalkAndHit(InputState state, Vector2 target)
        {
            var own = GameController.playerScripts?[InputCapture.LocalSlot];
            if (own == null) return; // the floor begins, or this game joins again
            Vector2 from = own.transform.position;
            state.AimVector = (target - from).normalized;
            if (_hitting) { LetGo(state); return; }
            if (Vector2.Distance(from, target) > HitRange) { state.MoveVector = _walk.Toward(from, target); return; }
            if (Time.unscaledTime < _nextHit) return;
            _nextHit = Time.unscaledTime + HitEverySec;
            state.PressedButtons.Add("Skill0");
            state.HeldButtons.Add("Skill0");
            _hitting = true;
        }

        // Host: its wizard opens the chest as a player does, then the guests get the word.
        private void TickOpen(float now)
        {
            ProtectWizards();
            if (_openedAt < 0f)
            {
                var chest = ChestAt(_plainAt);
                bool open = chest != null && chest.destroyed;
                if (open || now - _phaseStart > OpenSec)
                {
                    _openedAt = now;
                    if (open) _host.Pass("chest-opens", $"at {_plainAt} after {now - _phaseStart:F1} s");
                    else
                    {
                        _host.Fail("chest-opens", chest == null ? $"no plain chest at {_plainAt}"
                            : $"still closed after {OpenSec:F0} s, wizard at {(Vector2)GameController.playerScripts[0].transform.position}");
                        if (chest != null) Hit(chest, GameController.playerScripts[0]); // for what comes after it
                    }
                    var elementalChest = ElementalAt(_dropped[(int)ChestKind.Elemental]);
                    StrikeElemental(elementalChest, Blows[0]);
                    _others.Begin(elementalChest, _dropped);
                }
                return;
            }
            Vector2 other = _dropped[(int)ChestKind.Elemental];
            var elemental = ElementalAt(other);
            Tell(OpenedMark,
                string.Format(CultureInfo.InvariantCulture, "{0:F2}|{1:F2}", _plainAt.x, _plainAt.y),
                string.Format(CultureInfo.InvariantCulture, "{0:F2}|{1:F2}|{2}", other.x, other.y, elemental == null ? -1 : StruckSync.SolvedOf(elemental)));
            _others.HostTells();
            // From now on a guest reports only after it has looked.
            if (now - _openedAt < SettleSec) { ForgetReady(); return; }
            bool ready = AllGuestsReady();
            if (!ready && now - _openedAt <= OthersBlowsProof.LimitSec) return;
            if (!ready) _host.Fail("guests-blows", "not every guest has judged them");
            _others.HostJudges();
            Enter(Phase.Floor, now);
        }

        private void Publish(float now)
        {
            ProtectWizards();
            if (now < _nextStep) return;
            _nextStep = now + CompareSec;
            foreach (var mimic in SceneThings.All<MimicEnemy>())
            {
                // Rolled while the floor was generated: the guest creates its own copy.
                var netId = mimic.GetComponent<EnemyNetId>();
                if (netId != null && netId.Parent.Kind == SceneEnemySync.PlacedParent.Kind) CoverageProbe.Hit("CH.room-mimic");
            }
            var lines = new List<string> { Floors[_floor] };
            if (_propHit) lines.Add(PropMark + _shieldsTold);
            lines.Add(_traps.Describe());
            lines.Add(_switches.Describe());
            foreach (Item item in Snapshot(_floor > 0)) lines.Add(item.ToString());
            Tell(lines.ToArray());
        }

        private void TickBack(float now)
        {
            Publish(now);
            if (AllGuestsReady())
            {
                _host.Pass("guests-back", "every guest rejoined and compared");
                Enter(Phase.Hold, now);
            }
            else if (now - _phaseStart > RejoinTimeoutSec) Abort("guests-back", "not all guests rejoined and compared");
        }

        // ---- chest-sync, guest ----

        private bool _rejoined;
        private Vector2 _elementalAt;
        private int _elementalSolved;
        private bool _struckOwn; // on this floor

        // A guest that has read the word and is still looking does not report itself ready.
        private bool CheckingOpen => _openedAt >= 0f && !_openChecked;

        private void CheckOpen(float now)
        {
            if (_openedAt < 0f)
            {
                string[] lines = StateFile.Read().Split('\n');
                if (lines.Length < 3 || lines[0] != OpenedMark) return;
                string[] part = lines[2].Split('|');
                _elementalAt = new Vector2(float.Parse(part[0], CultureInfo.InvariantCulture), float.Parse(part[1], CultureInfo.InvariantCulture));
                _elementalSolved = int.Parse(part[2], CultureInfo.InvariantCulture);
                part = lines[1].Split('|');
                _plainAt = new Vector2(float.Parse(part[0], CultureInfo.InvariantCulture), float.Parse(part[1], CultureInfo.InvariantCulture));
                _openedAt = now;
            }
            if (!_openJudged)
            {
                var chest = ChestAt(_plainAt);
                bool open = chest != null && chest.destroyed;
                if (!open && now - _openedAt <= OpenHereSec) return;
                _openJudged = true; // the game takes an opened chest away after a while
                if (open) _host.Pass("chest-opens-here", $"at {_plainAt}");
                else _host.Fail("chest-opens-here", chest == null ? $"no plain chest at {_plainAt}" : $"open on the host, still closed here after {OpenHereSec:F0} s");
            }
            var elemental = ElementalAt(_elementalAt);
            int here = elemental == null ? -1 : StruckSync.SolvedOf(elemental);
            if (_ownBlowAt < 0f)
            {
                bool same = elemental != null && here == _elementalSolved;
                if (!same && now - _openedAt < OpenHereSec) return; // the host's word is still to come
                if (same) StrikeElemental(elemental, "-");
                _ownBlowAt = now;
                return;
            }
            if (now - _ownBlowAt < NothingComesSec) return;
            if (!_ownJudged)
            {
                _ownJudged = true;
                string seen = $"{here} elements solved here, {_elementalSolved} on the host";
                if (here == _elementalSolved && here > 0) _host.Pass("elemental-chest-here", seen);
                else _host.Fail("elemental-chest-here", seen);
            }
            _openChecked = _others.GuestDone(now);
        }

        private void LastFloorDone(float now)
        {
            if (!_sync) { Enter(Phase.Hold, now); return; }
            if (_rejoined)
            {
                CoverageProbe.Hit("CH.rejoin");
                Enter(Phase.Hold, now);
                return;
            }
            _rejoined = true;
            string shakes = $"{MimicShake.Shown} shakes of closed mimics when the host's shook, {MimicShake.ByItself} by themselves";
            if (MimicShake.Shown > 0 && MimicShake.ByItself == 0) _host.Pass("mimic-shakes-here", shakes);
            else _host.Fail("mimic-shakes-here", shakes);
            PumpStages.EndSessionToTitle("Test: leaving.");
            Enter(Phase.Leave, now);
        }

        private void TickRedial(float now)
        {
            if (F4Mesh.Joined(false, _guests))
            {
                _floorDone = false;
                Enter(Phase.Floor, now);
                return;
            }
            if (NetManager.State == ConnectionState.Idle && now >= _nextDial && _allLeft.Read() != "")
            {
                _nextDial = now + RedialSec;
                F4Mesh.StartOurRole(false);
            }
            if (now - _phaseStart > ConnectTimeoutSec) Abort("rejoined", $"not let back in within {ConnectTimeoutSec}s");
        }

        private void NextFloorAnew()
        {
            _matches = 0;
            _difference = "";
            _propHit = false;
            _shieldsTold = "";
            _shields.Clear();
            _grassCut = null;
            _struckOwn = false;
        }

        private bool SameAsHost(float now)
        {
            if (now < _nextStep) return false;
            _nextStep = now + CompareSec;
            List<Item>? theirs = ReadState(Floors[_floor]);
            if (theirs == null) { _difference = "(no state from the host)"; return false; }
            if (_hostHitProp && !_propHit && !_rejoined && _shieldsTold != "")
            {
                if (_shields.Count == 0)
                {
                    MakeShields();
                    _shieldsAt = now;
                }
                if (now - _shieldsAt < ShieldSec) { _difference = "(the shields are new)"; return false; }
            }
            if (_hostHitProp && !_propHit && !_rejoined && !GuestHitsProp())
            {
                _difference = "(no crate or pot in reach of the own wizard)";
                return false;
            }

            if (_grassCut == null && !_rejoined) CutGrass(1);
            if (!_struckOwn && !_rejoined)
            {
                _struckOwn = true;
                foreach (var chest in SceneThings.All<TreasureChestElemental>())
                    if (!chest.destroyed) StrikeElemental(chest, RightOnce);
                StrikeCandle();
            }

            List<Item> mine = Snapshot(_floor > 0);
            var missing = new List<string>();
            int total = theirs.Count;
            foreach (Item item in theirs)
            {
                int found = mine.FindIndex(m => m.What == item.What && Vector2.Distance(m.At, item.At) < 0.5f);
                if (found >= 0) mine.RemoveAt(found);
                else missing.Add(item.ToString());
            }
            string traps = _traps.DifferenceTo(_hostTraps);
            string switches = _switches.Describe();
            bool same = missing.Count == 0 && mine.Count == 0 && traps == "" && switches == _hostSwitches;
            _matches = same ? _matches + 1 : 0;
            if (!same)
                _difference = $"only host [{string.Join("; ", missing.ToArray())}] " +
                              $"only guest [{string.Join("; ", mine.ConvertAll(m => m.ToString()).ToArray())}] traps [{traps}] here {switches}, host {_hostSwitches}";
            if (_matches < WantedMatches) return false;

            foreach (Item item in theirs)
                if (!item.What.StartsWith(StandingProp) && !item.What.StartsWith(PlacedProp)) CoverageProbe.Hit("CH." + item.What.Substring(0, item.What.IndexOf(' ')));
            if (_propHit)
            {
                CoverageProbe.Hit("CH.prop");
                int shown = PropSync.StatShown - _shownBefore, own = PropSync.StatOwn - _ownBefore, lost = PropSync.StatMissing - _lostBefore; // on this floor: one that was not found made all later floors red too
                string seen = $"{shown} broken by the host's word, {own} by the own wizard, {lost} not found";
                if (shown > 0 && own > 0 && lost == 0) _host.Pass("props-" + Floors[_floor], seen);
                else _host.Fail("props-" + Floors[_floor], seen);
                _shownBefore = PropSync.StatShown;
                _ownBefore = PropSync.StatOwn;
                _lostBefore = PropSync.StatMissing;
            }
            NextFloorAnew();
            if (_floor == Floors.Length - 1)
            {
                string how = $"{switches}, {HazardRoomSync.StatQuiet} switched quietly, {HazardRoomSync.StatLoud} not";
                bool old = HazardRoomSync.StatLoud == 0 && HazardRoomSync.StatQuiet >= TrapSwitchRig.SwitchedOn;
                if (!_rejoined || old) _host.Pass("trap-switches-here" + (_rejoined ? "-rejoined" : ""), how);
                else _host.Fail("trap-switches-here-rejoined", how);
            }
            _host.Pass("traps-in-step-" + Floors[_floor] + (_rejoined ? "-rejoined" : ""), $"{_hostTraps}; spikes here: {_traps.Spikes}");
            _host.Pass("same-as-host-" + Floors[_floor] + (_rejoined ? "-rejoined" : ""),
                       $"{total} chests, mimics, standing props and placed objects: " +
                       string.Join("; ", theirs.FindAll(t => !t.What.StartsWith(PlacedProp)).ConvertAll(t => t.ToString()).ToArray()));
            return true;
        }

        private const string PropMark = "prop broken", StandingProp = "standing ", PlacedProp = "placed ";
        private bool _hostHitProp;

        // Null while the host is not done with this floor.
        private List<Item>? ReadState(string floor)
        {
            string[] lines = StateFile.Read().Split('\n');
            if (lines[0] != floor) return null;
            var items = new List<Item>();
            _hostHitProp = lines.Length > 1 && lines[1].StartsWith(PropMark);
            _shieldsTold = _hostHitProp ? lines[1].Substring(PropMark.Length) : "";
            int next = _hostHitProp ? 2 : 1;
            _hostTraps = lines[next++];
            _hostSwitches = lines[next++];
            for (int i = next; i < lines.Length; i++)
            {
                string[] part = lines[i].Split('|');
                items.Add(new Item
                {
                    What = part[0],
                    At = new Vector2(float.Parse(part[1], CultureInfo.InvariantCulture),
                                     float.Parse(part[2], CultureInfo.InvariantCulture))
                });
            }
            return items;
        }

        // ---- chest-sync, both ----

        // What really stands on this instance's floor.
        private static List<Item> Snapshot(bool withProps)
        {
            var items = new List<Item>();
            if (withProps)
                foreach (var prop in PropSync.Standing())
                {
                    items.Add(new Item { What = StandingProp + prop.GetType().Name, At = PropSync.HomeOf(prop) });
                    if (prop is ExplosiveBarrel) items.Add(new Item { What = StandingProp + "lies there", At = prop.transform.position });
                }
            foreach (var grass in SceneThings.All<TallGrass>())
                items.Add(new Item { What = PlacedProp + "tall grass", At = grass.transform.position });
            // Also what cannot break, and by name: a mine track, wall lava, spikes that move by themselves.
            foreach (var placed in DecorationPrefabs.Placed)
                items.Add(new Item { What = PlacedProp + placed.Describe(), At = placed.At });
            foreach (var candle in SceneThings.All<Candle>())
                items.Add(new Item { What = PlacedProp + (StruckSync.Out(candle) ? "candle, out" : "candle"), At = candle.transform.position });
            foreach (var chest in SceneThings.All<TreasureChest>())
            {
                string what = "plain ";
                if (chest is TreasureChestParty) what = "party ";
                else if (chest is TreasureChestElemental elemental)
                    what = $"elemental {string.Join(",", Array.ConvertAll(ChestSyncPatch.ElementsOf(elemental), e => e.ToString()))} solved {StruckSync.SolvedOf(elemental)} ";
                items.Add(new Item { What = what + chest.lootTableName + (chest.destroyed ? " open" : ""), At = chest.transform.position });
                items.Add(new Item { What = "chest's picture", At = chest.spriteRenderer.transform.position }); // it falls as it appears, and must lie then
            }
            foreach (var mimic in SceneThings.All<MimicEnemy>())
            {
                var netId = mimic.GetComponent<EnemyNetId>();
                items.Add(new Item
                {
                    What = $"mimic {(netId == null ? "no id" : "id=" + netId.Id)} {EnemyStateSync.KeyOf(mimic)}"
                });
            }
            return items;
        }

        private void ForgetReady()
        {
            for (int s = 0; s < _guestReady.Length; s++) _guestReady[s] = false;
        }

        private bool AllGuestsReady()
        {
            bool all = true;
            for (int s = 1; s <= _guests; s++)
            {
                if (NetManager.RemoteInputs[s].PressedButtons.Contains("Confirm")) _guestReady[s] = true;
                all &= _guestReady[s];
            }
            return all;
        }

        private bool WizardsPresent()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene == "InitialLoad" || scene == "TitleScreen" || LoadingScreen.loading) return false;
            var wizards = GameController.playerScripts;
            if (wizards == null || wizards.Length <= _guests) return false;
            for (int i = 0; i <= _guests; i++)
                if (wizards[i] == null) return false;
            return true;
        }
    }
}
#endif

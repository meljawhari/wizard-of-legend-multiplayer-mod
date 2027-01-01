#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // card-shuffler (2 instances): a guest plays at the card shuffler, with the same result on both screens.
    //
    // The host loads a floor whose extra room is the shuffler's. The guest's wizard is put in front of
    // it and presses Interact like a player: through the dialogue, then at one card and at a second. Both
    // screens must show the same arcana taken as payment, the same cards at the same places, the same two
    // cards bought, and the shuffler closed with the gold untouched.
    //
    // Then every screen runs the same attack against the guest's wizard: once while it evades, and once as
    // dragon breath that pulls, on the host to the right and on the guest to the left. Only the host's
    // result may count: one evade and a pull to the right on both screens.
    //
    // The screens are compared through files, so the comparison does not depend on the messages under test.
    [Scenario("card-shuffler")]
    internal sealed class CardShufflerProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Floor, Play, Pick, Settle, Attack, End, Done }

        private const string FloorScene = "Ice";
        private const string Go = "pick", Bought = "bought", Attack = "attack", End = "end";
        private const int Buyer = 1;
        private const int PicksAllowed = 2;
        private const int MaxFloorTries = 5;
        private const float LongLimit = 210f, StepLimit = 60f;
        private const float SettleSec = 3f; // presses have ended; late news has arrived
        private const float LastPressSec = 1f; // until then the guest may still press, and that is for the card
        private const float EndSec = 4f;
        private const float PressEverySec = 0.8f;
        private const float EnemyFree = 10f; // the shuffler talks to nobody with an enemy within 8

        private const float BreathSec = 1f;    // the other screen is watching by then
        private const float BreathAway = 6f;   // the pull grows with the distance
        private const float Moved = 0.3f;

        private static readonly Vector2 InFront = new Vector2(0f, -0.8f);
        private static readonly Vector2 HostStands = new Vector2(0f, -4f);

        private readonly IScenarioHost _host;
        private readonly bool _isHost;
        private readonly F4HostBootstrapper _bootstrap;
        private readonly HubRendezvous _hubReady = new HubRendezvous(1);
        private readonly StageFile _step = new StageFile("card-shuffler-step");
        private readonly StageFile _report = new StageFile("card-shuffler-guest");

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextDial;
        private int _floorTries;
        private ShufflerNpc? _npc;
        private string _stage = ""; // host: what the step file has to say
        private string _before = "";
        private int _goldBefore;
        private float _nextPress;
        private bool _pressed;

        private DragonBreath? _breath;
        private bool _watching, _attacked;
        private int _evades;
        private float _stoodAt, _left, _right; // how far the guest's wizard has been pulled

        public string[] RequiredTags => new[] { "CS.shuffled", "CS.closed", "CS.attacked" };
        public string[] ResidueTags => new string[0];

        public CardShufflerProof(IScenarioHost host)
        {
            _host = host;
            _isHost = host.IsHostRole;
            _bootstrap = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            if (_isHost)
            {
                _step.Clear();
                _report.Clear();
            }
            else InputCapture.SetScriptedProvider(GuestInput);
        }

        private InputState GuestInput()
        {
            var state = new InputState();
            if (_phase == Phase.Floor && Scene == ScenarioGates.HubScene) _hubReady.Beat(state);
            if (_pressed)
            {
                _pressed = false;
                state.ReleasedButtons.Add("Interact");
            }
            else if ((_phase == Phase.Play || _phase == Phase.Pick) && Time.unscaledTime >= _nextPress)
            {
                _nextPress = Time.unscaledTime + PressEverySec;
                _pressed = true;
                state.PressedButtons.Add("Interact");
                state.HeldButtons.Add("Interact");
            }
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            if (_phase == Phase.Done) return;
            if (_phase > Phase.Join && !F4Mesh.Joined(_isHost, 1))
            {
                if (_step.Read() == End) Finish(); // the other one is done and gone
                else Abort("session", $"lost in phase {_phase}");
                return;
            }
            if (_isHost && _stage != "") _step.Write(_stage); // again if it was being read
            if (_phase >= Phase.Play && _phase <= Phase.Settle) Place();
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_isHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Floor: TickFloor(now); break;
                case Phase.Play: TickPlay(now); break;
                case Phase.Pick: TickPick(now); break;
                case Phase.Settle: TickSettle(now); break;
                case Phase.Attack: TickAttack(now); break;
                case Phase.End: if (now - _phaseStart > EndSec) Finish(); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void AbortAfter(float now, float limit, string check, string detail)
        {
            if (now - _phaseStart > limit) Abort(check, $"{detail} within {limit:F0}s (scene={Scene})");
        }

        private static string Scene => SceneManager.GetActiveScene().name;

        private static bool WizardsPresent
        {
            get
            {
                var all = GameController.playerScripts;
                return !LoadingScreen.loading && all != null && all.Length > Buyer && all[0] != null && all[Buyer] != null;
            }
        }

        private static T Get<T>(ShufflerNpc npc, string field) => (T)AccessTools.Field(typeof(ShufflerNpc), field).GetValue(npc);

        private void TickJoin(float now)
        {
            if (!_isHost && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + 5f;
                F4Mesh.StartOurRole(false);
            }
            if (!F4Mesh.Joined(_isHost, 1))
            {
                AbortAfter(now, LongLimit, "joined", "no session");
                return;
            }
            _host.Pass("joined", _isHost ? "guest slotted" : $"slot {NetManager.OwnSlot}");
            Enter(Phase.Hub, now);
        }

        private void TickHub(float now)
        {
            if (_isHost && _bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (!WizardsPresent || Scene != ScenarioGates.HubScene)
            {
                AbortAfter(now, LongLimit, "hub", "the wizards never stood in the hub");
                return;
            }
            Gate gate = ScenarioGates.PollHub(_host, now);
            if (gate == Gate.Failed) _phase = Phase.Done;
            if (gate == Gate.Open) Enter(Phase.Floor, now);
        }

        private void TickFloor(float now)
        {
            if (_isHost && _floorTries == 0)
            {
                Gate gate = _hubReady.Poll(_host, now - _phaseStart);
                if (gate == Gate.Failed) _phase = Phase.Done;
                if (gate != Gate.Open) return;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), "GetMiscRoom"),
                    prefix: new HarmonyMethod(typeof(CardShufflerProof), nameof(ShufflersRoom)));
                LoadFloor(now);
                return;
            }
            // The first seconds: the load asked for above has not begun, or rooms have not started.
            bool ready = now - _phaseStart > 5f && Scene == FloorScene && !LayoutGenerator.isGenerating && WizardsPresent &&
                         (_isHost ? !SpawnSync.HostGenActive : FloorLootSync.GuestFloorReady && _step.Read() == "floor" + _floorTries);
            if (!ready)
            {
                // The host may take another floor.
                string step = _step.Read();
                if (!_isHost && step.StartsWith("floor")) _floorTries = int.Parse(step.Substring("floor".Length));
                AbortAfter(now, _isHost ? StepLimit : LongLimit, "floor", "no floor with the shuffler was ready");
                return;
            }
            _npc = SceneThings.All<ShufflerNpc>().FirstOrDefault();
            string found = _npc == null ? "no shuffler" : $"shuffler at {(Vector2)_npc.transform.position}, " +
                $"{EnemiesNear(_npc)} enemies within {EnemyFree}";
            if (_npc == null || (_isHost && EnemiesNear(_npc) > 0))
            {
                if (_isHost && _floorTries < MaxFloorTries) LoadFloor(now);
                else Abort("floor", $"{found} on floor {_floorTries}");
                return;
            }
            GameController.PauseAllPlayers(state: false);
            _before = Loadout();
            _goldBefore = Player.goldWallet.balance;
            _host.Pass("floor", $"{found}; the guest carries {_before}");
            _stage = "floor" + _floorTries;
            Enter(Phase.Play, now);
        }

        private void LoadFloor(float now)
        {
            _floorTries++;
            GameController.LoadLevel(FloorScene);
            _phaseStart = now;
        }

        private static bool ShufflersRoom(ref RoomStub __result)
        {
            __result = (RoomStub)AccessTools.Field(typeof(LayoutGenerator), "shufflerRoom").GetValue(null);
            return false;
        }

        private static int EnemiesNear(ShufflerNpc npc) => Entity.GetAllTargetsInRange(GameController.enemies,
            npc.transform.position, EnemyFree, false, null, null, false, 0).Count;

        // On both screens, every frame; the host moves them: the guest's wizard at the shuffler, later at the card it takes.
        private void Place()
        {
            if (_npc == null || !WizardsPresent) return;
            Vector2 at = _npc.transform.position;
            Put(GameController.playerScripts[0], at + HostStands);
            Vector2? buyer = at + InFront;
            if (_phase == Phase.Pick)
            {
                var card = Get<SkillStoreItem[]>(_npc, "skillItems").FirstOrDefault(c => c != null);
                if (card != null) buyer = HostPlaces.Before(card);
            }
            else if (_phase == Phase.Settle && Time.unscaledTime - _phaseStart < LastPressSec) buyer = null;
            Put(GameController.playerScripts[Buyer], buyer);
        }

        private static void Put(Player wizard, Vector2? at)
        {
            wizard.health.invulnerable = true;
            HostPlaces.Keep(wizard, at);
        }

        // The dialogue and the shuffle, until the cards lie open.
        private void TickPlay(float now)
        {
            if (_npc == null) { Abort("shuffled", "the shuffler is gone"); return; }
            if (!Get<bool>(_npc, "pickingInProgress"))
            {
                AbortAfter(now, StepLimit, "shuffled", $"no open cards (begun: {Get<bool>(_npc, "cardShuffleInitiated")}, " +
                    $"talking to: {(_npc.player != null ? _npc.player.playerID.ToString() : "nobody")}, " +
                    $"guest's wizard {GameController.playerScripts[Buyer].fsm.currentStateName})");
                return;
            }
            string seen = Cards() + " | " + Loadout();
            if (!_isHost)
            {
                _report.Write(seen);
                if (_step.Read() != Go)
                {
                    AbortAfter(now, 2f * StepLimit, "shuffled", "the host never went on");
                    return;
                }
                _host.Pass("shuffled", seen);
                Enter(Phase.Pick, now);
                return;
            }
            string theirs = _report.Read();
            if (theirs == "")
            {
                AbortAfter(now, 2f * StepLimit, "shuffled", "the guest never saw open cards");
                return;
            }
            bool paid = Loadout() != _before;
            if (theirs != seen || !paid)
            {
                // Its loadout can follow a moment later.
                AbortAfter(now, 2f * StepLimit, "shuffled", $"paid: {paid}, here [{seen}], guest [{theirs}]; not equal");
                return;
            }
            CoverageProbe.Hit("CS.shuffled");
            _host.Pass("shuffled", $"{_before} -> {seen}");
            _stage = Go;
            Enter(Phase.Pick, now);
        }

        private void TickPick(float now)
        {
            if (_npc == null) { Abort("picked", "the shuffler is gone"); return; }
            int picks = Get<int>(_npc, "pickCounter");
            if (picks >= PicksAllowed) Enter(Phase.Settle, now);
            else AbortAfter(now, StepLimit, "picked", $"{picks} of {PicksAllowed} cards taken");
        }

        private void TickSettle(float now)
        {
            if (_npc == null) { Abort("closed", "the shuffler is gone"); return; }
            if (now - _phaseStart < SettleSec) return;
            string seen = $"{Bought} picks {Get<int>(_npc, "pickCounter")}, open {Get<bool>(_npc, "pickingInProgress")}, " +
                          $"left {Cards()}, gold {Player.goldWallet.balance - _goldBefore:+0;-0;0} | {Loadout()}";
            if (!_isHost)
            {
                _report.Write(seen);
                if (_step.Read() == Attack)
                {
                    _host.Pass("closed", seen);
                    Enter(Phase.Attack, now);
                }
                else AbortAfter(now, 2f * StepLimit, "closed", $"the host never agreed with [{seen}]");
                return;
            }
            string theirs = _report.Read();
            int left = Get<SkillStoreItem[]>(_npc, "skillItems").Count(c => c != null);
            bool right = left == CardShuffleNews.Cards - PicksAllowed && !Get<bool>(_npc, "pickingInProgress") &&
                         Player.goldWallet.balance == _goldBefore;
            if (theirs != seen || !right)
            {
                AbortAfter(now, StepLimit, "closed", $"as expected: {right}, here [{seen}], guest [{theirs}]; not equal");
                return;
            }
            CoverageProbe.Hit("CS.closed");
            _host.Pass("closed", seen);
            _host.Pass("interaction.ShufflerNpc-guest", seen);
            _stage = Attack;
            Enter(Phase.Attack, now);
        }

        // The attack's own code is called directly: whether it touches a wizard is up to the game.
        private void TickAttack(float now)
        {
            Diagnostics.SyncRecorder.EndFile(); // from here on the screens are made to differ
            Player wizard = GameController.playerScripts[Buyer];
            if (!_watching)
            {
                _watching = true;
                _stoodAt = wizard.transform.position.x;
                wizard.health.evadeEventHandlers += () => _evades++;
            }
            if (_breath == null && !_attacked)
            {
                if (now - _phaseStart < BreathSec) return;
                Vector3 side = _isHost ? Vector3.right : Vector3.left;
                _breath = Object.Instantiate(DragonBreath.Prefab, wizard.transform.position + side * BreathAway, Quaternion.identity)
                    .GetComponent<DragonBreath>();
                _breath.attackVector = -side;
                _breath.attack.SetAttackInfo(GameController.playerScripts[0].skillCategory, "UseDragonBreath", 1, false);
            }
            else if (!_attacked) // the next frame: its Start has run, and it still pulls instead of pushing
            {
                _attacked = true;
                var evade = new NumVarStatMod("AutoTestEvade", 2f, 10, VarStatModType.Additive, false);
                wizard.health.evadeStat.AddMod(evade);
                AccessTools.Method(typeof(Attack), "ExecuteAttack").Invoke(_breath!.attack,
                    new object[] { wizard.hurtBoxTransform.GetComponent<Collider2D>() });
                wizard.health.evadeStat.RemoveMod(evade);
                AccessTools.Method(typeof(DragonBreath), "OnTargetHit").Invoke(_breath, new object[] { wizard });
            }
            float moved = wizard.transform.position.x - _stoodAt;
            _right = Mathf.Max(_right, moved);
            _left = Mathf.Min(_left, moved);

            if (now - _phaseStart < BreathSec + SettleSec) return;
            string seen = $"evaded {_evades}, pulled right {_right > Moved}, left {_left < -Moved}";
            string detail = $"{seen} ({_left:F2} to {_right:F2})";
            const string Right = "evaded 1, pulled right True, left False";
            if (!_isHost)
            {
                _report.Write(seen);
                if (_step.Read() != End)
                {
                    AbortAfter(now, StepLimit, "attacked", $"the host never agreed with [{detail}]");
                    return;
                }
                _host.Pass("attacked", detail);
                Finish();
                return;
            }
            string theirs = _report.Read();
            if (seen != Right || theirs != Right)
            {
                AbortAfter(now, StepLimit / 2f, "attacked", $"here [{detail}], guest [{theirs}], both should be [{Right}]");
                return;
            }
            CoverageProbe.Hit("CS.attacked");
            _host.Pass("attacked", detail);
            _stage = End;
            Enter(Phase.End, now);
        }

        // What lies where, from the objects themselves.
        private string Cards()
        {
            Vector2 at = _npc!.transform.position;
            return string.Join(" ", Get<SkillStoreItem[]>(_npc, "skillItems").Select(card => card == null ? "taken"
                : string.Format(CultureInfo.InvariantCulture, "{0}{1}@{2:F1}", card.skillID, card.isEmpowered ? "+" : "",
                    card.transform.position.x - at.x)).ToArray());
        }

        private static string Loadout()
        {
            Player wizard = GameController.playerScripts[Buyer];
            var skills = new List<Player.SkillState>(wizard.assignedSkills) { wizard.stockSkill };
            return string.Join(" ", skills.Select(s => s == null ? "-" : s.skillID + (s.IsEmpowered ? "+" : "")).ToArray());
        }
    }
}
#endif

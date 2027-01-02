#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // join-state (2 instances): a guest that rejoins in the middle of a floor gets the floor as it
    // is now, not as it was generated.
    //
    //   1. Both on a tier floor; the guest leaves. The host, alone, kills placed enemies, clears
    //      the first wave of a survival room and leaves the next wave alive.
    //      The guest rejoins: living enemy ids, cleared waves, closed gates and layout equal the
    //      host's, and at least one gate is closed.
    //      running-statuses   an enemy that was rooted and set on fire, and the host's wizard that was slowed, while the guest was
    //                         away are so on the guest too, for as long as is left on the host
    //      Without the fix (RunRestore.OnTaken, no TellOfRunning): the guest has none of the three. Without SetClock: they are
    //      there and end after a few seconds.
    //      standing-things    six of the seven swords of Chaos Weapons around the host's wizard, in their places, its clone that has dashed twice waits, and its Stun Shield rests
    //      charm-and-buff     the same enemy fights for the wizards, by an arrow of Cupid, and the host's wizard has its Overcharge aura
    //                         (UseElectricAura), both begun while the guest was away. Without StatusKind.Charm in EnemyStatusSync.KindOf the enemy is a
    //                         foe there; without RefusedCasts.GoOn there is no aura.
    //      statuses-ended     then the host ends charm, slow and buff before their time, and they end on the guest. Without TellOfEnded: charm and slow stay.
    //                         (Up to 651 this test ended the slow on the host alone, and nobody told the guest: 2026-12-28_19-20-22.)
    //      shield-of-a-knight   a frost knight that had called up its ice shield before the guest came: as much left, the same maximum
    //                         (more than the usual 100, as on a harder floor), and the ice before it
    //      blow-put, last-blow   join-state: the host's wizard was stunned before the guest left (alone, the host numbers no blow), and the guest that comes back,
    //                         which forgot everything as it left, knows the number of that blow again, by which every screen names casts.
    //                         Without the fix (in WizardHitSync, OnPeerJoined returns at once): 0, and a copy may strike with the other hand (cast-hands).
    //      outfit-of-the-host   the host changed its outfit while the guest was away, and the guest sees the new one
    //      Without the fix: in EnemyStateSync.cs, Describe, leave out MaxShield: the guest has 100 of 100. In ClientDrive leave out
    //      KnightBarrier.Raise: no ice.
    //   2. The host clears the other waves: the same comparison, now without a closed gate, first on
    //      the guest that is there, then after it has left and rejoined once more.
    //   3. The guest leaves again and the host moves to the next stage (same scene name).
    //      The guest rejoins: the layout equals the new floor, not the one it left.
    //
    // join-quick-host: the host starts the game as soon as it hosts, before the mod's patches are all in place, and is
    // alone up to the fight of 1; the guest joins for the first time in the middle of it.
    //   patches-behind-loading   the host: what was left of them came behind the loading screen, not in play
    //   same-as-host-fought      as above, on a floor that was made before any guest had ever been there
    // Then the guest leaves and plays a game alone, which must be the original's again:
    //   bars-at-title, bars-alone   no row of a friend at the health bar; it and the bar below are its wizard's
    //
    // join-held: no fight. The guest comes back twice to a host's wizard that has held an arcana since before the guest dialled, first on this floor, then on the next.
    //   held-basic         its basic arcana, with the relic that makes it go on for as long as the button is down: the guest sees it swing, and knows that press
    //   held-cast          a Wind Ball: the guest sees it charge, with the ball in its hand
    //   held-cast-ends     then the host lets go, and so does the guest's copy
    //   held-through-*     the host: its wizard held it all the time that the guest was there, so the guest cannot have heard of the press as it was made. The host was
    //                      alone at that press, and it has a number all the same
    //   Without the fix: in Network/CopiedCast.cs let MissedHeld begin with "return false;". Expected then: held-basic, held-cast and held-cast-ends fail, nothing else.
    //   Without the word: in InputStreams.Joined leave out "Add(_out[slot, player], press)". Expected then: the same, with "press 0".
    //   Without the number: let NetManager.CountsInputs be IsConnected alone. Expected then: held-basic, held-cast, held-cast-ends and both held-through-* fail, "press 0".
    //   helper-of-a-friend the host's wizard has a water minion since then, and the guest has it at that wizard. The words about helpers are taken for 1 s older, as
    //                      on a computer that shows the level so much later. Without the fix (WizardHelpers.IsHere always true) it is not there: "not created".
    //   helpers-in-their-form  that minion is an upgraded one, and it called a Chaos Minion by a signature and an upgraded flame seeker too: the guest, which saw none of those casts, has all three
    //                      like that. Without the fix (WizardHelpers.Create goes by the guest's own arcana) none of them is.
    //   helpers-stay       the host: the three were there all that time, and the seeker could not go off at a monster. Without KeepFromHunting it fails: "sees 10.00 units far"
    //   shots-told         the host: as it told the guest what stands, one shot of a fire minion's kind had just burst and lay there for its last half second, and another one
    //                      lay there and could still strike
    //   shot-that-is-over  the guest has no copy of the first, and no smoke of it. Without the fix (StandingThings.IsOver always false): there for good, "1 that is over"
    //   shot-that-lies     it has one of the second, with its blow and its smoke. Fails if StandingThings left out more than what is over
    //   The recordings end as the guest leaves: until the copy begins, some tenths of a second, the screens differ by design.
    //
    // The host writes its state to a file in the temp folder and the guest compares itself with
    // it, so the comparison does not depend on the messages under test.
    [Scenario("join-state")]
    [Scenario("join-quick-host", 1)]
    [Scenario("join-held", 2)]
    internal sealed class JoinStateProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Floor, Blow, Alone, Helpers, Fight, Shield, Serve, Ended, Clear, ServeCleared, NextFloor, ServeNext, Hold,
                             Leave, Redial, Compare, Swings, Held, LetGo, Title, Solo, Done }

        private const string Floor = "Ice";
        private const string StageLeave = "leave", StageFought = "fought", StageEnded = "ended", StageCleared = "cleared", StageNext = "next", StageHeld = "held";
        private const float LongLimit = 210f;
        private const float StepLimit = 90f;
        private const int MaxFloorTries = 8;
        private const int WantedKills = 3;
        private const int WantedMatches = 3;

        private static readonly string StatePath = StageFile.PathOf("join-state");
        private readonly StageFile _running = new StageFile("join-state-running"); // kind, whom, and when it ends
        private readonly StageFile _shielded = new StageFile("join-state-shield"); // which knight, shield, maximum
        private readonly StageFile _blow = new StageFile("join-state-blow"); // the number of the last one that stunned the host's wizard
        private readonly StageFile _forms = new StageFile("join-state-forms"); // which is which of those
        private readonly StageFile _helpers = new StageFile("join-state-helpers"); // the host's own
        private readonly StageFile _overOnHost = new StageFile("join-state-over"); // how many shots that were over lay there as the guest was told
        private readonly StageFile _guestSaw = new StageFile("join-state-guest"); // the stage it compared last

        private readonly IScenarioHost _host;
        private readonly bool _isHost, _quick, _held;
        private readonly F4HostBootstrapper _bootstrap, _solo;
        private readonly HubRendezvous _hubReady = new HubRendezvous(1);

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextStep;

        // host
        private string _stage = "";
        private int _floorTries;
        private SurvivalRoom[] _waves = new SurvivalRoom[0];
        private static JoinStateProof? _builds;
        private int _asked;
        private readonly HashSet<int> _placed = new HashSet<int>();
        private int _kills;
        private string _firstLayout = "";

        // guest
        private string _awaited = StageFought;
        private bool _cameBack; // for StageCleared
        private int _matches;
        private string _difference = "";

        public string[] RequiredTags => _held ? new[] { "JS.rejoin-cleared", "JS.rejoin-next-stage" } : _quick ? new[] { "JS.fought", "JS.rejoin-midfloor" } :
            new[] { "JS.fought", "JS.rejoin-midfloor", "JS.gates-open", "JS.rejoin-cleared", "JS.rejoin-next-stage" };

        public string[] ResidueTags => new string[0];

        public JoinStateProof(IScenarioHost host, int arg)
        {
            _quick = arg == 1;
            _held = arg == 2;
            if (_held)
            {
                _awaited = StageCleared;
                _cameBack = true;
            }
            _host = host;
            _isHost = host.IsHostRole;
            if (_held && _isHost)
            {
                _shots = this;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(StandingThings), "Tell"), prefix: new HarmonyMethod(typeof(JoinStateProof), nameof(BeforeTold)));
            }
            _bootstrap = new F4HostBootstrapper(host, "hub");
            _solo = new F4HostBootstrapper(host, "bars-alone", alone: true);
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            if (_isHost)
            {
                StageFile.Remove(StatePath);
                _guestSaw.Clear();
                _running.Clear();
                _shielded.Clear();
                _blow.Clear();
                _helpers.Clear();
                _overOnHost.Clear();
                _forms.Clear();
                if (!Asks) return;
                _builds = this;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), "GetAvailableRoom"),
                    postfix: new HarmonyMethod(typeof(JoinStateProof), nameof(AfterRoom)));
            }
            else InputCapture.SetScriptedProvider(GuestInput);
        }

        // Tells the host that this guest is past its hub checks.
        private InputState GuestInput()
        {
            var state = new InputState();
            if (_phase == Phase.Floor && Scene == ScenarioGates.HubScene) _hubReady.Beat(state);
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            if (_held && !_isHost && !_formSeen.All(one => one != null)) WatchForms();
            switch (_phase)
            {
                case Phase.Boot:
                    if (_quick)
                    {
                        if (!TitleScreenPatch.IsQuiet) return;
                        if (_isHost) NetManager.StartHost();
                        Enter(_isHost ? Phase.Hub : Phase.Leave, now);
                        return;
                    }
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_isHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Floor: if (_isHost) TickHostFloor(now); else TickGuestFloor(now); break;
                case Phase.Blow: TickBlow(now); break;
                case Phase.Alone: TickAlone(now); break;
                case Phase.Helpers: TickHelpers(now); break;
                case Phase.Fight: TickFight(now); break;
                case Phase.Shield: TickShield(now); break;
                case Phase.Serve: TickServeFight(now); break;
                case Phase.Ended: if (_isHost) TickEnded(now); else TickSeeEnd(now); break;
                case Phase.Clear: TickClear(now); break;
                case Phase.ServeCleared: TickServe(now); break;
                case Phase.NextFloor: TickNextFloor(now); break;
                case Phase.ServeNext: TickServe(now); break;
                case Phase.Leave: TickLeave(now); break;
                case Phase.Redial: TickRedial(now); break;
                case Phase.Compare: TickCompare(now); break;
                case Phase.Swings: TickSwings(now); break;
                case Phase.Held: TickHeld(now); break;
                case Phase.LetGo: TickLetGo(now); break;
                case Phase.Title: TickTitle(now); break;
                case Phase.Solo: TickSolo(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
            _nextStep = now;
        }

        private bool StepDue(float now, float interval)
        {
            if (now < _nextStep) return false;
            _nextStep = now + interval;
            return true;
        }

        private bool TimedOut(float now, float limit, string check, string detail)
        {
            if (now - _phaseStart <= limit) return false;
            _host.Fail(check, $"{detail} within {limit:F0}s (scene={Scene}, state={NetManager.State})");
            Finish();
            return true;
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private void TickJoin(float now)
        {
            if (!_isHost && NetManager.State == ConnectionState.Idle && StepDue(now, 5f))
                NetManager.StartClient(Plugin.HostIP.Value);
            if (F4Mesh.Joined(_isHost, 1))
            {
                _host.Pass("joined", _isHost ? "guest slotted" : $"slot {NetManager.OwnSlot}");
                Enter(Phase.Hub, now);
                return;
            }
            TimedOut(now, LongLimit, "joined", "no session");
        }

        private void TickHub(float now)
        {
            if (_quick && !_begun)
            {
                _begun = true; // the frame after hosting: the patches need many
                if (Plugin.PatchesLeft == 0)
                {
                    _host.Fail("patches-behind-loading", "they were all in place already, so this run shows nothing");
                    Finish();
                    return;
                }
            }
            if (_isHost && _bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed)
            {
                Finish();
                return;
            }
            if (!WizardsPresent())
            {
                TimedOut(now, LongLimit, "hub", "the wizards never appeared");
                return;
            }
            Gate gate = ScenarioGates.PollHub(_host, now);
            if (gate == Gate.Waiting) return;
            if (gate == Gate.Failed) { Finish(); return; }
            if (_quick)
            {
                string how = $"{Plugin.PatchesLeft} left, {Plugin.PatchedWhere}";
                if (Plugin.PatchesLeft == 0 && Plugin.PatchedWhere == "behind the loading screen") _host.Pass("patches-behind-loading", how);
                else _host.Fail("patches-behind-loading", how);
                Enter(Phase.Floor, now);
                LoadFloor(now); // nobody to wait for
                return;
            }
            Enter(Phase.Floor, now);
        }

        private static string Scene => SceneManager.GetActiveScene().name;

        private bool _begun;

        private bool WizardsPresent()
        {
            var wizards = GameController.playerScripts;
            return Scene != "InitialLoad" && Scene != "TitleScreen" && !LoadingScreen.loading &&
                   wizards != null && wizards.Length >= 2 && wizards[0] != null
                   && (wizards[1] != null || (_quick && _isHost && NetManager.PeerSlotCount == 0));
        }

        private static bool OnFloor =>
            Scene == Floor && !LoadingScreen.loading && !LayoutGenerator.isGenerating;

        // ---- host ----

        private void TickHostFloor(float now)
        {
            if (_floorTries == 0)
            {
                Gate gate = _hubReady.Poll(_host, now - _phaseStart);
                if (gate == Gate.Failed) _phase = Phase.Done;
                if (gate == Gate.Open) LoadFloor(now);
                return;
            }
            // The first seconds: the load asked for above has not begun, or rooms have not started.
            if (now - _phaseStart < 5f || !OnFloor || SpawnSync.HostGenActive || !WizardsPresent())
            {
                TimedOut(now, StepLimit, "floor", "the floor was never ready");
                return;
            }
            _waves = FindWaves();
            bool isHard = _waves.Length > 0 && IsHard(_waves[0]);
            if (!_held && (_waves.Length == 0 || (Asks && !isHard && _floorTries < HardFloorTries)))
            {
                if (_floorTries >= MaxFloorTries)
                {
                    _host.Fail("floor", $"no survival room with two waves on {MaxFloorTries} floors");
                    Finish();
                    return;
                }
                LoadFloor(now);
                return;
            }
            string shared = SurvivalRoomSync.DebugSharedKeys();
            if (shared != "")
            {
                _host.Fail("floor", "waves that cannot be told apart: " + shared);
                Finish();
                return;
            }
            GameController.PauseAllPlayers(state: false);
            _firstLayout = LayoutHash();
            _host.Pass("floor", $"floor {_floorTries} has a survival room with {_waves.Length} waves"
                + (isHard ? ", whose strip does not reach its middle" : ""));
            if (Asks && !isHard) _host.Note("easy-room", $"none of {_floorTries} floors had {HardRoom}: whoever is put into the middle of this room is noticed");
            _stage = StageLeave;
            Enter(_quick || _held ? Phase.Alone : Phase.Blow, now);
        }

        // Before the guest leaves: blows are numbered only while somebody is there to hear of them. Leaving takes the number from the guest again.
        private void TickBlow(float now)
        {
            var me = GameController.playerScripts[0];
            var by = GameController.playerScripts[1];
            string state = me.fsm.currentStateName;
            ushort number = WizardHitSync.LastBlow(0);
            bool stands = state == "Idle" || state == "Run";
            if (number != 0 && stands)
            {
                _blow.Write(number.ToString());
                _host.Pass("blow-put", "number " + number);
                Enter(Phase.Alone, now);
                return;
            }
            if (TimedOut(now, StepLimit, "blow-put", $"the host's wizard was never stunned: \"{state}\", number {number}, {NetManager.PeerSlotCount} guests, "
                + $"shield {me.health.CurrentShieldValue}, health {me.health.CurrentHealthValue}, no stun {me.health.IgnoreHurtState}")) return;
            if (number != 0 || !stands || NetManager.PeerSlotCount == 0 || !StepDue(now, 0.5f)) return;
            bool before = me.health.invulnerable;
            me.health.invulnerable = false;
            me.health.TakeDamage(new AttackInfo { skillID = "JoinStateTest", skillCategory = by.skillCategory, damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                entity = by, attackerPosition = by.transform.position, targetPosition = me.transform.position }, by, false);
            me.health.invulnerable = before;
        }

        private void LoadFloor(float now)
        {
            _floorTries++;
            GameController.LoadLevel(Floor);
            _phaseStart = now;
        }

        // join-state plays the room whose fight begins at a strip away from its middle, so that a way into rooms that misses the strip fails every time
        // and not once in fifteen runs. join-quick-host takes what comes.
        private const string HardRoom = "tr_ge_sew_southWalledPlatformRelicDrop";
        private const int HardFloorTries = 3;

        private bool Asks => _isHost && !_quick && !_held;

        private static bool IsHard(SurvivalRoom room) => !Ground.IsInside(room, room.transform.position);

        private static void AfterRoom(MapDirections __1, bool __2, ref RoomStub? __result)
        {
            if (_builds == null || __2 || __result == null || _builds._phase != Phase.Floor) return;
            if (++_builds._asked % 2 == 0) return; // where it does not fit, the generator asks again
            var rooms = Traverse.Create(typeof(LayoutGenerator));
            if (rooms.Field("treasureRoomCreated").GetValue<bool>() || rooms.Field("createdRoomsList").GetValue<List<RoomStub>>().Exists(room => room.name == HardRoom)) return;
            __result = rooms.Field("mainRoomDict").GetValue<Dictionary<MapDirections, List<RoomStub>>>()[__1].Find(room => room.name == HardRoom) ?? __result;
        }

        // The waves of one room, in order; empty when this floor has no room with two real waves.
        private static SurvivalRoom[] FindWaves()
        {
            var easy = new SurvivalRoom[0];
            foreach (var room in SceneThings.All<SurvivalRoom>())
            {
                var waves = Traverse.Create(room).Field("survivalRooms").GetValue<SurvivalRoom[]>();
                if (room.order != 0 || waves == null || waves.Length < 2) continue;
                if (waves[0].roomCleared || waves[1].roomCleared) continue;
                if (IsHard(waves[0])) return waves;
                if (easy.Length == 0) easy = waves;
            }
            return easy;
        }

        private const string HostOutfit = "Vigor"; // nobody begins with it

        private void TickAlone(float now)
        {
            Publish(now);
            if (NetManager.PeerSlotCount > 0)
            {
                TimedOut(now, StepLimit, "guest-left", "the guest is still here");
                return;
            }
            _host.Pass("guest-left", "the host is alone");
            if (_held)
            {
                WolMultiplayer.Diagnostics.SyncRecorder.EndFile();
                InputCapture.SetScriptedProvider(HostInput);
                Enter(Phase.Helpers, now);
                return;
            }
            Outfit.OutfitDict[HostOutfit].unlocked = true; // in the sandbox save only
            if (!GameController.playerScripts[0].EquipOutfit(HostOutfit)) _host.Fail("changed-outfit", HostOutfit + " was refused");
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (Alive(pair.Value)) _placed.Add(pair.Key);
            Enter(Phase.Fight, now);
        }

        // ---- helpers that were called while the guest is away (join-held) ----

        private const string OwnHelper = "UseWaterMinion";
        private BasicMinion? _helper;

        private void TickHelpers(float now)
        {
            ProtectWizards();
            if (TimedOut(now, StepLimit, "helpers-put", _helper == null ? "the wizard has no helper" : $"its helper is in \"{_helper.fsm?.currentStateName}\"")) return;
            if (_helper == null)
            {
                var me = GameController.playerScripts[0];
                if (!me.skillsDict.TryGetValue(OwnHelper, out var skill) || !(skill is Player.UseBaseMinion arcana)) return;
                arcana.summonDuration = StatusSec;
                arcana.summonHealth = 100;
                arcana.spawnLocation = me.transform.position;
                arcana.SetEmpowered(true, EmpowerStatMods.DefaultEmpowerMod);
                _helper = arcana.SummonMinion();
                arcana.SetEmpowered(false, EmpowerStatMods.DefaultEmpowerMod);
                CallTheOthers(me);
                _bursts = PutShot(me);
                _lies = PutShot(me);
                return;
            }
            var id = _helper.GetComponent<EnemyNetId>();
            if (_helper.fsm?.currentState == null || id == null) return;
            _helper.health.invulnerable = true;
            KeepFromHunting();
            var others = new Entity?[] { _signatures, _seeker }.Select(one => one == null ? null : one.GetComponent<EnemyNetId>()).ToArray();
            if (others.Any(one => one == null)) return;
            _forms.Write($"{id.Id};{others[0]!.Id};{others[1]!.Id};end");
            _helpers.Write(id.Id + ";end");
            _host.Pass("helpers-put", "id " + id.Id);
            _stage = StageCleared;
            Enter(Phase.ServeCleared, now);
        }

        private BasicMinion? _signatures;
        private Seeker? _seeker;

        private void CallTheOthers(Player me)
        {
            if (me.skillsDict.TryGetValue("UseChaosMinion", out var chaos) && chaos is Player.UseBaseMinion minions)
            {
                minions.summonDuration = StatusSec;
                minions.summonHealth = 100;
                minions.spawnLocation = me.transform.position;
                minions.isUltimate = true;
                _signatures = minions.SummonMinion();
                minions.isUltimate = false;
                _signatures.health.invulnerable = true;
            }
            if (!me.skillsDict.TryGetValue("UseFlameSeekers", out var flames) || !(flames is Player.UseSeekers seekers)) return;
            seekers.duration = StatusSec;
            seekers.spawnHealth = 100;
            seekers.SetEmpowered(true, EmpowerStatMods.DefaultEmpowerMod);
            seekers.CreateSeeker(me.transform.position, Vector2.zero);
            seekers.SetEmpowered(false, EmpowerStatMods.DefaultEmpowerMod);
            _seeker = seekers.currentSeeker;
            _seeker.SetTransforms(me.transform, me.transform, me.playerSummonsList);
            _seeker.health.invulnerable = true;
        }

        // ---- shots that stand there as the guest is told (join-held) ----

        private const string Burst = "a shot of a fire minion bursts on the host as the guest is told what stands";
        private static readonly AccessTools.FieldRef<FireMinionProjectile, bool> IsSpent = AccessTools.FieldRefAccess<FireMinionProjectile, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<FireMinionProjectile, ParticleEffect> SmokeOf = AccessTools.FieldRefAccess<FireMinionProjectile, ParticleEffect>("smokeEmitter");
        private static JoinStateProof? _shots;
        private FireMinionProjectile? _bursts, _lies;
        private float _burstAt = -1f;
        private string _shotsTold = "the guest was told of nothing";

        // As FireMinionAttackState.FireProjectile makes one, but it does not move, and its clocks run until the guest is back.
        private static FireMinionProjectile PutShot(Player me)
        {
            var shot = (FireMinionProjectile)Globals.ChaosInst<Projectile>(FireMinionProjectile.Prefab, null, me.transform.position, Quaternion.identity);
            shot.parentEntity = me;
            shot.parentObject = me.gameObject;
            shot.attackBox.SetAttackInfo(me.skillCategory, "UseFireMinion", 1, false);
            shot.flyTime = shot.lifeTime = StatusSec;
            shot.moveVector = Vector2.right;
            shot.moveSpeed = 0f;
            shot.Show();
            return shot;
        }

        // Host: a burst shot lies there for half a second, so it bursts in this very moment, as one of a minion that goes on shooting may.
        private static void BeforeTold()
        {
            var test = _shots;
            if (test == null || test._phase != Phase.ServeCleared || test._burstAt >= 0f) return;
            test._burstAt = Time.unscaledTime;
            if (test._bursts == null || test._lies == null)
            {
                test._shotsTold = $"the one that bursts is {(test._bursts == null ? "gone" : "there")}, the one that lies is {(test._lies == null ? "gone" : "there")}";
                return;
            }
            WolMultiplayer.Diagnostics.SyncRecorder.StepApart(Burst, more: "snd/FireArcEnd,cos/FireExplosion");
            test._bursts.ResetProjectile();
            float left = ChaosStopwatch.GetRemainingTime(test._bursts.flyStopwatchID);
            bool good = IsSpent(test._bursts) && left > 2f && !IsSpent(test._lies);
            test._shotsTold = $"{(good ? "" : "not as it should be: ")}one {(IsSpent(test._bursts) ? "over" : "not over")}, its clock runs for {left:F0} s yet; one {(IsSpent(test._lies) ? "over" : "that lies")}";
            test._shotsGood = good;
            if (good) test._overOnHost.Write("1;end");
        }

        private bool _shotsGood;

        private void TellOfShots()
        {
            if (_shotsGood) _host.Pass("shots-told", _shotsTold);
            else _host.Fail("shots-told", "nothing was tested: " + _shotsTold);
        }

        // Guest, some seconds after it was told.
        private void CheckShots()
        {
            var all = SceneThings.All<FireMinionProjectile>().Where(shot => shot != null).ToList();
            int over = all.Count(shot => IsSpent(shot)), lie = all.Count - over;
            int onHost = _overOnHost.Read() == "1;end" ? 1 : 0;
            if (onHost == 0) _host.Fail("shot-that-is-over", "nothing was tested: none was over on the host as it told of what stands");
            else if (onHost > 0 && over == 0) _host.Pass("shot-that-is-over", $"no copy of the {onHost} that was over on the host");
            else _host.Fail("shot-that-is-over", $"{over} that is over, its smoke {string.Join(", ", all.Where(shot => IsSpent(shot)).Select(SmokeIs).ToArray())}");
            string detail = lie == 0 ? "none" : string.Join(", ", all.Where(shot => !IsSpent(shot)).Select(shot => $"its blow {(shot.attackBox.gameObject.activeInHierarchy ? "on" : "off")}, its smoke {SmokeIs(shot)}").ToArray());
            if (detail == "its blow on, its smoke on") _host.Pass("shot-that-lies", detail);
            else _host.Fail("shot-that-lies", $"{lie} there: {detail}");
        }

        private static string SmokeIs(FireMinionProjectile shot) => SmokeOf(shot) != null && SmokeOf(shot).followTransform == shot.transform ? "on" : "off";

        private const float SeesNobody = 0.01f; // units

        // Host, in every frame, as the game sets it when a seeker starts. A seeker ends by its own hit, whatever its health: one went off at a monster 10 units away while
        // the guest was still behind the loading screen, and so it was not there to be looked at (join-held 2027-01-01_12-46-53).
        private void KeepFromHunting()
        {
            if (_seeker != null) _seeker.homingRadius = SeesNobody;
        }

        // Host, as the guest has looked at them. If this fails, helpers-in-their-form says nothing about the mod.
        private void TellWhoStayed()
        {
            bool here = new Entity?[] { _helper, _signatures, _seeker }.All(one => one != null && one.fsm?.currentStateName != "Dead");
            string detail = $"{OneOf(_helper)}; {OneOf(_signatures)}; {OneOf(_seeker)}, which sees {(_seeker == null ? 0f : _seeker.homingRadius):F2} units far";
            if (here && _seeker!.homingRadius <= SeesNobody) _host.Pass("helpers-stay", detail);
            else _host.Fail("helpers-stay", detail);
        }

        private static string OneOf(Entity? one) => one == null ? "gone" : $"{one.name} in \"{one.fsm?.currentStateName}\"";

        // Guest.
        private readonly string?[] _formSeen = new string?[3];
        private readonly bool[] _formRight = new bool[3];

        private void WatchForms()
        {
            string[] ids = _forms.Read().Split(';');
            if (ids.Length != 4) return;
            for (int i = 0; i < 3; i++)
            {
                if (_formSeen[i] != null) continue;
                var one = EnemyStateSync.EntityOf(int.Parse(ids[i]));
                if (one is BasicMinion minion)
                {
                    _formRight[i] = i == 0 ? minion.isEmpowered && !minion.isUltimate : minion.isUltimate;
                    _formSeen[i] = $"{minion.name} {(minion.isEmpowered ? "upgraded" : "ordinary")}{(minion.isUltimate ? ", of a signature" : "")}";
                }
                else if (one is Seeker seeker)
                {
                    _formRight[i] = seeker.isEmpowered;
                    _formSeen[i] = $"{seeker.name} {(seeker.isEmpowered ? "upgraded" : "ordinary")}";
                }
            }
        }

        // Guest.
        private bool HasHelper(out string detail)
        {
            string[] parts = _helpers.Read().Split(';');
            var minion = parts.Length == 2 ? EnemyStateSync.EntityOf(int.Parse(parts[0])) as BasicMinion : null;
            detail = parts.Length != 2 ? "the host has none" : $"id {parts[0]}: {(minion == null ? "nobody" : $"{minion.name}, health {minion.health.CurrentHealthValue}, in \"{minion.fsm?.currentStateName}\"")}";
            return minion != null && !minion.isEnemy && minion.parentTrans == GameController.playerScripts[0].transform;
        }

        private bool? _stepIn;
        private Vector2 _outside;

        private void TickFight(float now)
        {
            var me = GameController.playerScripts[0];
            me.health.invulnerable = true;
            if (!StepDue(now, 0.5f)) return;

            bool firstCleared = _waves[0].roomCleared;
            int waveAlive = 0, placedAlive = 0;
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (!Alive(pair.Value)) continue;
                bool placed = _placed.Contains(pair.Key);
                if (placed) placedAlive++; else waveAlive++;
                if (pair.Value.gameObject.activeInHierarchy && (placed ? placedAlive <= WantedKills && _kills < WantedKills : !firstCleared))
                    pair.Value.health.TakeDamage(new AttackInfo { skillID = "JoinStateTest", damage = 9999 });
            }
            _kills = _placed.Count - placedAlive;

            if (!_waves[0].triggered)
            {
                var body = me.GetComponent<Rigidbody2D>();
                // Out and in again: the room only notices a wizard that comes in, and one that was in before it was ready never does.
                // In is its strip (SurvivalRoom.OnTriggerEnter2D), as in the room sweep: that need not reach the middle of the room.
                if (!(Ground.Inside(_waves[0]) is Vector2 strip))
                {
                    _host.Fail("fought", "nobody can stand in the strip of the room");
                    Finish();
                    return;
                }
                if (_stepIn == null) _outside = body.position;
                _stepIn = !(_stepIn ?? false);
                HostPlaces.PutQuietly(me, _stepIn.Value ? strip : _outside);
            }

            // The next wave is there as soon as the first is won, but stands up only a moment later.
            int stands = firstCleared ? Standing() : -1;
            if (stands >= 0 && _kills >= WantedKills)
            {
                CoverageProbe.Hit("JS.fought");
                _host.Pass("fought", $"{_kills} placed enemies killed, first wave cleared, {waveAlive} alive in the next");
                PutStatuses(stands);
                _knight = Enemy.Spawn("FrostKnight", _marked!.transform.position, Level.levelContainer, false, true, false, true, false) as FrostKnight;
                Enter(Phase.Shield, now);
                return;
            }
            TimedOut(now, StepLimit, "fought",
                $"kills={_kills} triggered={_waves[0].triggered} firstCleared={firstCleared} waveAlive={waveAlive} standing={stands} wizard at {(Vector2)me.transform.position} in \"{me.fsm?.currentStateName}\", "
                + $"room at {(Vector2)_waves[0].transform.position}, strip at {Ground.Inside(_waves[0])}, active={_waves[0].gameObject.activeInHierarchy}, time runs at {Time.timeScale}; not done");
        }

        // ---- statuses that begin while the guest is away ----

        private const float StatusSec = 300f, StatusSlack = 6f; // the guest is back long before; its clock stands still while it loads
        private static readonly AccessTools.FieldRef<DoTEffect, int> ClockOf = AccessTools.FieldRefAccess<DoTEffect, int>("damageStopwatchID");
        private static readonly AccessTools.FieldRef<DoTEffect, float> IntervalOf = AccessTools.FieldRefAccess<DoTEffect, float>("damageInterval");
        private Enemy? _marked;

        // An enemy of the wave that has woken up, or -1.
        private int Standing()
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (Alive(pair.Value) && pair.Value.gameObject.activeInHierarchy && !_placed.Contains(pair.Key)
                    && pair.Value.fsm != null && pair.Value.fsm.currentState != null && pair.Value.dotManager != null) return pair.Key;
            return -1;
        }

        private void PutStatuses(int id)
        {
            _marked = EnemyStateSync.SnapshotIds().First(pair => pair.Key == id, "the enemy " + id).Value;
            _marked.health.invulnerable = true; // the fire must not kill it
            var me = GameController.playerScripts[0];
            var root = Put(_marked, new RootDotEffect("Player0", "RootStatus", 1, _marked, me, true, StatusSec));
            var fire = Put(_marked, new BurnDoTEffect("Player0", 1, _marked, me));
            int hits = Mathf.Min(MostHits, Mathf.CeilToInt(StatusSec / IntervalOf(fire)));
            ChaosStopwatch.RefreshIntervals(ClockOf(fire), hits);
            var slow = Put(me, new SlowDotEffect("Enemy", 1, me, _marked));
            ChaosStopwatch.Refresh(ClockOf(slow), StatusSec);
            _host.Pass("statuses-put", $"enemy {id}: root and fire, {hits} hits; wizard 0: slow");
            _running.Write($"{id};{Ends(root)};{Ends(fire)};{Ends(slow)};end");
        }

        // A fire has 200 hits at most (a byte tells of them), which is 50 s, and on a full computer a guest took longer to come back (join-quick-host 2026-12-31_21-59-29: the fire
        // was out on the host 3 s before). So it burns on until the guest has been told of it (20 to 26 s after it was let in); from then on it is left alone, and must end there as it does here.
        private void KeepFire(float now)
        {
            if (_marked == null || EnemyStatusSync.HasTold || now < _nextFire) return;
            _nextFire = now + 1f;
            var fire = EnemyStatusSync.RunningOn(_marked.dotManager).Values.FirstOrDefault(status => status is BurnDoTEffect);
            string[] said = _running.Read().Split(';');
            if (fire == null || said.Length != 5) return;
            ChaosStopwatch.RefreshIntervals(ClockOf(fire), Mathf.Min(MostHits, Mathf.CeilToInt(StatusSec / IntervalOf(fire))));
            said[2] = Ends(fire).ToString();
            _running.Write(string.Join(";", said));
        }

        private const int MostHits = 200;
        private float _nextFire;

        // After the shield: a charmed enemy and the aura's sparks hit the knight out of calling it up.
        private void PutCharmAndBuff()
        {
            KeepWave(true);
            Put(_marked!, new MindControlCloudDotEffect(_marked!, StatusSec, false));
            var me = GameController.playerScripts[0];
            me.AssignSkillSlot(BuffSlot, Buff, false, false); // the guest dresses the wizard so when it comes
            if (!RefusedCasts.GoOn(me, me.assignedSkills[BuffSlot], StatusSec)) _host.Fail("buff-put", $"{Buff} did not begin");
            PutStanding(me);
        }

        // ---- what stands around a wizard while the guest is away ----

        private const string Swords = "UseChaosWeapons";
        private const int SwordSlot = 4, SwordPlaces = 7; // the first place is empty, as after a swing
        private static readonly AccessTools.FieldRef<Player.UseChaosWeapons, ChaosWeapon[]> SwordsOf =
            AccessTools.FieldRefAccess<Player.UseChaosWeapons, ChaosWeapon[]>("cwArray");
        private static readonly System.Reflection.MethodInfo MakeSword = AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "CreateChaosWeapon");

        private const int DashesMade = 2; // of three
        private static readonly AccessTools.FieldRef<ChaosClone, int> CloneDashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly AccessTools.FieldRef<ChaosClone, Player> CloneOf = AccessTools.FieldRefAccess<ChaosClone, Player>("parentPlayer");
        private static readonly AccessTools.FieldRef<ChaosClone, FSM> StatesOf = AccessTools.FieldRefAccess<ChaosClone, FSM>("fsm");
        private static readonly System.Reflection.FieldInfo CloneClock = AccessTools.Field(typeof(ChaosClone.CloneIdleState), "delayStopwatchID");

        private static int WaitOf(ChaosClone clone) => (int)CloneClock.GetValue(StatesOf(clone).GetState("Idle"));

        // It slides and dashes first; then it waits for a second, and here until the guest is back.
        private static System.Collections.IEnumerator KeepWaiting(ChaosClone clone)
        {
            while (StatesOf(clone) == null || StatesOf(clone).currentStateName != "Idle") yield return null;
            ChaosStopwatch.Refresh(WaitOf(clone), StatusSec);
        }

        private void PutStanding(Player me)
        {
            me.AssignSkillSlot(SwordSlot, Swords, false, false);
            var arcana = (Player.UseChaosWeapons)me.assignedSkills[SwordSlot];
            if (!RefusedCasts.GoOn(me, arcana, StatusSec)) _host.Fail("swords-put", "the buff did not begin");
            for (int i = 1; i < SwordPlaces; i++)
            {
                var sword = (ChaosWeapon)MakeSword.Invoke(arcana, new object[] { (Vector2)me.attackOriginTrans.position, i });
                sword.lifeTime = StatusSec; // the guest is away for longer than their ten seconds
                SwordsOf(arcana)[i] = sword;
            }
            var clone = Globals.ChaosInst<ChaosClone>(ChaosClone.Prefab, null, me.transform.position);
            clone.Initialize(me, Player.ChaosCloneDash.staticID, Vector2.right, me.facingDirection);
            CloneDashes(clone) = DashesMade - 1; // its first slide goes straight into a dash, before it waits for the first time
            AccessTools.DeclaredMethod(typeof(ChaosClone), "SetEventHandlers").Invoke(clone, new object[] { false }); // a dash of the host's wizard would use it up
            clone.StartCoroutine(KeepWaiting(clone));
            me.inventory.AddItem(StunShield.staticID, false, true);
            if (!TimedRelics.GoOn(me, new StandingThingsMessage.Relic { Id = StunShield.staticID, Left = StatusSec })) _host.Fail("relic-put", "the shield does not rest");
        }

        // In play they end by their clocks on every screen; the test has made these longer.
        private static void EndSwords()
        {
            foreach (var clone in SceneThings.All<ChaosClone>())
                if (clone.GetType() == typeof(ChaosClone) && StatesOf(clone) != null) ChaosStopwatch.Stop(WaitOf(clone));
            if (!(GameController.playerScripts[0].assignedSkills[SwordSlot] is Player.UseChaosWeapons arcana)) return;
            if (RefusedCasts.BuffClock(arcana) is int buff) ChaosStopwatch.Stop(buff);
            foreach (var sword in SwordsOf(arcana))
                if (sword != null) ChaosStopwatch.Stop(sword.flyStopwatchID);
        }

        // Guest.
        private void CheckStanding()
        {
            var wizard = GameController.playerScripts[0];
            var wrong = new List<string>();
            int seen = 0;
            if (!(wizard.assignedSkills[SwordSlot] is Player.UseChaosWeapons arcana)) wrong.Add("the host's wizard has no " + Swords);
            else
            {
                if (RefusedCasts.BuffLeft(arcana) <= 0f) wrong.Add("the buff does not run");
                string places = string.Join("", SwordsOf(arcana).Select(s => s != null ? "x" : "-").ToArray());
                if (places != "-xxxxxx") wrong.Add("swords " + places);
                int all = SceneThings.All<ChaosWeapon>().Count(s => s != null);
                if (all != SwordPlaces - 1) wrong.Add(all + " swords in the scene");
                foreach (var sword in SwordsOf(arcana))
                {
                    if (sword == null) continue;
                    seen++;
                    float left = ChaosStopwatch.GetRemainingTime(sword.flyStopwatchID), away = Vector2.Distance(sword.transform.position, wizard.transform.position);
                    if (left > StatusSec - 1f || left < StatusSec / 3f) wrong.Add($"a sword for {left:F1} s yet");
                    if (away > 4f) wrong.Add($"a sword {away:F1} away");
                }
            }
            var clones = SceneThings.All<ChaosClone>().Where(c => c.GetType() == typeof(ChaosClone)).ToList();
            if (clones.Count != 1) wrong.Add(clones.Count + " clones");
            else
            {
                var clone = clones[0];
                float waits = ChaosStopwatch.GetRemainingTime(WaitOf(clone));
                if (CloneOf(clone) != wizard) wrong.Add("the clone is not the host's");
                if (StatesOf(clone).currentStateName != "Idle") wrong.Add("the clone is in " + StatesOf(clone).currentStateName);
                if (CloneDashes(clone) != DashesMade) wrong.Add($"the clone has dashed {CloneDashes(clone)} times");
                if ((bool)AccessTools.Field(typeof(ChaosClone.CloneSlideState), "firstSlide").GetValue(StatesOf(clone).GetState("Slide"))) wrong.Add("the clone would dash twice without a wait");
                if (waits > StatusSec - 1f || waits < StatusSec / 3f) wrong.Add($"the clone waits for {waits:F1} s yet");
            }
            if (!TimedRelics.Of(wizard).Any(r => r.Id == StunShield.staticID)) wrong.Add("the shield is ready here and rests on the host");
            if (seen > 0 && wrong.Count == 0) _host.Pass("standing-things", "six swords around the host's wizard, the first place empty; its clone waits with one dash left; its shield rests");
            else _host.Fail("standing-things", string.Join(", ", wrong.ToArray()));
        }

        // ---- a shield that was called up while the guest is away ----

        private const string IceShield = "FrostKnightIceShield";
        private const int ShieldMax = 125, ShieldLeft = 110; // the most that the game gives it, on the hardest floors
        private FrostKnight? _knight;

        private void TickShield(float now)
        {
            ProtectWizards();
            if (_knight != null && _knight.fsm != null && _knight.fsm.currentState != null && _knight.currentGroup != null)
            {
                if (!KnightBarrier.Has(_knight) && _knight.fsm.currentStateName != IceShield && !EnemyKept.Attacks(_knight.fsm.currentState) && _knight.UpdateTargetInfo(-1f, false) != null)
                    _knight.fsm.ChangeState(IceShield, true);
                if (KnightBarrier.Has(_knight) && _knight.fsm.currentStateName != IceShield)
                {
                    _knight.health.shieldStat.ModifiedValue = ShieldMax;
                    _knight.health.shieldStat.CurrentValue = ShieldLeft;
                    int id = EnemyStateSync.SnapshotIds().First(pair => ReferenceEquals(pair.Value, _knight), "the id of the knight").Key;
                    _shielded.Write($"{id};{ShieldLeft};{ShieldMax};end");
                    _host.Pass("shield-called", $"knight {id}: {ShieldLeft} of {ShieldMax}");
                    PutCharmAndBuff();
                    _stage = StageFought;
                    Enter(Phase.Serve, now);
                    return;
                }
            }
            TimedOut(now, StepLimit, "shield-called", $"the knight is in \"{(_knight == null || _knight.fsm == null ? "no state" : _knight.fsm.currentStateName)}\"; no ice");
        }

        // Guest, back in the level.
        private void CheckShield()
        {
            string[] parts = _shielded.Read().Split(';');
            if (parts.Length != 4) { _host.Fail("shield-of-a-knight", "the host has called up none"); return; }
            if (!(EnemyStateSync.EntityOf(int.Parse(parts[0])) is FrostKnight knight)) { _host.Fail("shield-of-a-knight", $"no knight {parts[0]}"); return; }
            string here = $"{knight.health.CurrentShieldValue} of {(int)knight.health.shieldStat.ModifiedValue}", host = $"{parts[1]} of {parts[2]}";
            bool ice = KnightBarrier.Has(knight);
            if (here == host && ice) _host.Pass("shield-of-a-knight", here + ", with its ice");
            else _host.Fail("shield-of-a-knight", $"here {here}, {(ice ? "with" : "without")} its ice, on the host {host}");
        }

        private static DoTEffect Put(Entity on, DoTEffect status)
        {
            on.dotManager.AddDot(status);
            return EnemyStatusSync.RunningOn(on.dotManager)[status.ID];
        }

        private const string Buff = "UseElectricAura"; // it washes off poison, not the slow
        private const int BuffSlot = 2;
        private const float EndLimit = 10f;

        // A charmed enemy fights the others, and with all of them dead the wave would be won before the guest comes.
        private void KeepWave(bool safe)
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (Alive(pair.Value) && !_placed.Contains(pair.Key) && pair.Value.health != null) pair.Value.health.invulnerable = safe;
        }

        private static bool Has<T>(Entity? on) where T : DoTEffect => on != null && on.dotManager != null && EnemyStatusSync.RunningOn(on.dotManager).Values.Any(s => s is T);

        private static bool IsBuffed => RefusedCasts.BuffLeft(GameController.playerScripts[0].assignedSkills[BuffSlot]) > 0f;

        // Guest.
        private void CheckCharmAndBuff()
        {
            string id = _running.Read().Split(';')[0];
            var enemy = int.TryParse(id, out int number) ? EnemyStateSync.EntityOf(number) as Enemy : null;
            bool charmed = Has<MindControlCloudDotEffect>(enemy) && enemy!.currentGroup == GameController.allies;
            string what = $"enemy {id} {(charmed ? "fights for the wizards" : "is a foe")}, the host's wizard {(IsBuffed ? "has" : "lacks")} its {Buff}";
            if (charmed && IsBuffed) _host.Pass("charm-and-buff", what);
            else _host.Fail("charm-and-buff", what);
        }

        private bool StatusesEnded(out string left)
        {
            string id = _running.Read().Split(';')[0];
            var enemy = int.TryParse(id, out int number) ? EnemyStateSync.EntityOf(number) : null;
            left = $"enemy {(enemy != null ? "there" : "gone")}, charm {Has<MindControlCloudDotEffect>(enemy)}, slow {Has<SlowDotEffect>(GameController.playerScripts[0])}";
            return enemy != null && !Has<MindControlCloudDotEffect>(enemy) && !Has<SlowDotEffect>(GameController.playerScripts[0]);
        }

        private void EndStatuses()
        {
            if (_marked != null) _marked.dotManager.RemoveDot(MindControlCloudDotEffect.mindControlStr);
            var buff = GameController.playerScripts[0].assignedSkills[BuffSlot];
            if (RefusedCasts.BuffClock(buff) is int clock) ChaosStopwatch.Stop(clock);
            EndSwords();
            foreach (var status in EnemyStatusSync.RunningOn(GameController.playerScripts[0].dotManager).Values)
                if (status is SlowDotEffect) ChaosStopwatch.Refresh(ClockOf(status), 0f);
        }

        // By the clock of this PC, in seconds of today.
        private static int Ends(DoTEffect status)
        {
            int clock = ClockOf(status);
            float left = Mathf.Max(0f, ChaosStopwatch.GetRemainingTime(clock));
            if (!(status is SlowDotEffect || status is RootDotEffect)) left += (ChaosStopwatch.GetRemainingIntervals(clock) - 1) * IntervalOf(status);
            return Mathf.RoundToInt((float)DateTime.UtcNow.TimeOfDay.TotalSeconds + left);
        }

        // Guest, back in the level.
        private void CheckStatuses()
        {
            string[] parts = _running.Read().Split(';');
            if (parts.Length != 5) { _host.Fail("running-statuses", "the host has put none"); return; }
            var wrong = new List<string>();
            var enemy = EnemyStateSync.EntityOf(int.Parse(parts[0]));
            Compare<RootDotEffect>(wrong, "root", enemy, parts[1]);
            Compare<BurnDoTEffect>(wrong, "fire", enemy, parts[2]);
            Compare<SlowDotEffect>(wrong, "slow", GameController.playerScripts[0], parts[3]);
            if (wrong.Count == 0) _host.Pass("running-statuses", "root, fire and slow end when the host's do");
            else _host.Fail("running-statuses", string.Join(", ", wrong.ToArray()));
        }

        private static void Compare<T>(List<string> wrong, string name, Entity? on, string ends) where T : DoTEffect
        {
            if (on == null) { wrong.Add(name + ": nobody there"); return; }
            foreach (var status in EnemyStatusSync.RunningOn(on.dotManager).Values)
            {
                if (!(status is T)) continue;
                int off = Ends(status) - int.Parse(ends);
                if (Mathf.Abs(off) > StatusSlack) wrong.Add($"{name}: ends {off} s after the host's");
                return;
            }
            wrong.Add(name + ": none");
        }

        private static void ProtectWizards()
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && wizard.health != null) wizard.health.invulnerable = true;
        }

        private void TickServeFight(float now)
        {
            ProtectWizards();
            KeepWave(true);
            KeepFire(now);
            Publish(now);
            if (_guestSaw.Read() != StageFought)
            {
                TimedOut(now, LongLimit, "served-fight", "the guest did not rejoin and compare itself");
                return;
            }
            CoverageProbe.Hit("JS.rejoin-midfloor");
            OutfitWays.Worn(_host, "Join", 0, 1);
            EndStatuses();
            if (_quick) Finish();
            else Enter(Phase.Ended, now);
        }

        // Until the guest has seen the statuses end, with the enemy alive.
        private void TickEnded(float now)
        {
            ProtectWizards();
            KeepWave(true);
            Publish(now);
            if (_guestSaw.Read() != StageEnded)
            {
                TimedOut(now, StepLimit, "statuses-ended", "no word from the guest");
                return;
            }
            KeepWave(false); // it goes now
            Enter(Phase.Clear, now);
        }

        // Guest.
        private void TickSeeEnd(float now)
        {
            bool ended = StatusesEnded(out string left);
            if (!ended && now - _phaseStart < EndLimit) return;
            if (ended) _host.Pass("statuses-ended", left);
            else _host.Fail("statuses-ended", $"{left}, {EndLimit:F0} s after the host was told to end them");
            _guestSaw.Write(StageEnded);
            Enter(Phase.Compare, now);
        }

        // With the guest there, until the last wave is won.
        private void TickClear(float now)
        {
            ProtectWizards();
            if (Array.TrueForAll(_waves, wave => wave.roomCleared))
            {
                _host.Pass("room-won", $"all {_waves.Length} waves cleared with the guest there");
                _stage = StageCleared;
                Enter(Phase.ServeCleared, now);
                return;
            }
            if (StepDue(now, 0.5f))
                foreach (var pair in EnemyStateSync.SnapshotIds())
                    if (Alive(pair.Value) && pair.Value.gameObject.activeInHierarchy && !_placed.Contains(pair.Key))
                        pair.Value.health.TakeDamage(new AttackInfo { skillID = "JoinStateTest", damage = 9999 });
            TimedOut(now, StepLimit, "room-won", "waves left");
        }

        // Until the guest has compared itself with this stage after a rejoin and left.
        private void TickServe(float now)
        {
            ProtectWizards();
            Publish(now);
            string saw = _guestSaw.Read();
            WatchHold();
            if (_held && _phase == Phase.ServeCleared) KeepFromHunting();
            if (_burstAt >= 0f && Time.unscaledTime - _burstAt > 1f) WolMultiplayer.Diagnostics.SyncRecorder.StepOver(Burst);
            if (_held && _phase == Phase.ServeCleared && _hold < 0 && NetManager.PeerSlotCount == 0 && saw != StageCleared) Hold(0, HeldBasic);
            if (_phase == Phase.ServeNext && saw == StageHeld) EndHold(HeldBall);
            if (saw != _stage)
            {
                TimedOut(now, LongLimit, "served", $"the guest did not compare itself with stage '{_stage}'");
                return;
            }
            if (NetManager.PeerSlotCount > 0)
            {
                TimedOut(now, LongLimit, "served", "the guest did not leave");
                return;
            }
            _host.Pass("served", $"the guest compared itself with stage '{_stage}'");
            if (_phase == Phase.ServeNext)
            {
                CoverageProbe.Hit("JS.rejoin-next-stage");
                Finish();
                return;
            }
            CoverageProbe.Hit("JS.rejoin-cleared");
            if (_held)
            {
                TellWhoStayed();
                TellOfShots();
            }
            EndHold(HeldBasic);
            GameController.LoadLevel(Floor);
            Enter(Phase.NextFloor, now);
        }

        private void TickNextFloor(float now)
        {
            if (now - _phaseStart < 5f || !OnFloor || SpawnSync.HostGenActive)
            {
                TimedOut(now, StepLimit, "next-floor", "the next floor was never ready");
                return;
            }
            GameController.PauseAllPlayers(state: false);
            if (LayoutHash() == _firstLayout)
            {
                _host.Fail("next-floor", "the next floor has the layout of the first");
                Finish();
                return;
            }
            _host.Pass("next-floor", "a new layout under the same scene name");
            _stage = StageNext;
            if (_held) Hold(BallSlot, HeldBall);
            Enter(Phase.ServeNext, now);
        }

        private void Publish(float now)
        {
            if (!StepDue(now, 0.5f)) return;
            if (WriteBehind.IsOver(_published)) _published = WriteBehind.Put(StatePath, _stage + "\n" + Snapshot());
        }

        // ---- guest ----

        private void TickGuestFloor(float now)
        {
            if (OnFloor && WizardsPresent() && ReadState(out string stage, out _) && stage == StageLeave)
            {
                _host.Pass("floor", "on the host's floor");
                Leave(now);
                return;
            }
            TimedOut(now, MaxFloorTries * StepLimit, "floor", "the host's floor was never ready");
        }

        private void Leave(float now)
        {
            if (_held) WolMultiplayer.Diagnostics.SyncRecorder.EndFile();
            PumpStages.EndSessionToTitle("Test: leaving.");
            Enter(Phase.Leave, now);
        }

        private void TickLeave(float now)
        {
            if ((_quick ? TitleScreenPatch.IsQuiet : Scene == "TitleScreen" && !LoadingScreen.loading) &&
                ReadState(out string stage, out _) && stage == _awaited)
            {
                Enter(Phase.Redial, now);
                return;
            }
            TimedOut(now, _quick ? 2f * LongLimit : LongLimit, "left", $"no title screen or no stage '{_awaited}'");
        }

        private void TickRedial(float now)
        {
            if (NetManager.State == ConnectionState.Idle && StepDue(now, 5f))
                NetManager.StartClient(Plugin.HostIP.Value);
            WizardHelpers.NamedEarlierSec = _held ? MinionPairs<Entity>.CreateSec : 0f;
            if (F4Mesh.Joined(false, 1))
            {
                _host.Pass("rejoined", $"slot {NetManager.OwnSlot} for stage '{_awaited}'");
                _matches = 0;
                _difference = "never on the floor";
                Enter(Phase.Compare, now);
                return;
            }
            TimedOut(now, StepLimit, "rejoined", "not let back in");
        }

        // Enemies come and go on the host, so the two sides have to agree several times in a row,
        // not at one given moment.
        private void TickCompare(float now)
        {
            if (!StepDue(now, 0.6f)) return;
            if (OnFloor && WizardsPresent() && ReadState(out string stage, out string theirs) && stage == _awaited)
            {
                string mine = Snapshot();
                // The host has cleared a wave by then, so an empty list means the check sees nothing.
                bool same = mine == theirs && (_held || stage == StageNext || !theirs.Contains("\ncleared=\n")) &&
                            (_held || stage == StageNext || theirs.Contains(NoGates) == (stage == StageCleared));
                _matches = same ? _matches + 1 : 0;
                if (!same) _difference = $"host [{OneLine(theirs)}] guest [{OneLine(mine)}]";
                if (_matches == WantedMatches)
                {
                    _host.Pass("same-as-host-" + _awaited, OneLine(mine));
                    if (_awaited == StageNext)
                    {
                        CoverageProbe.Hit("JS.rejoin-next-stage");
                        if (_held)
                        {
                            Enter(Phase.Held, now);
                            return;
                        }
                        _guestSaw.Write(StageNext);
                        NetManager.Disconnect();
                        Finish();
                        return;
                    }
                    if (_awaited == StageFought)
                    {
                        CheckStatuses();
                        CheckCharmAndBuff();
                        CheckStanding();
                        CheckShield();
                        if (!_quick) // there no guest had ever been, so no blow has a number
                        {
                            string blow = WizardHitSync.LastBlow(0).ToString(), theBlow = _blow.Read();
                            if (blow == theBlow && blow != "0") _host.Pass("last-blow", "number " + blow);
                            else _host.Fail("last-blow", $"number {blow} here, {theBlow} on the host");
                        }
                        string worn = GameController.playerScripts[0].outfitID;
                        if (worn == HostOutfit) _host.Pass("outfit-of-the-host", worn);
                        else _host.Fail("outfit-of-the-host", $"here {worn}, on the host {HostOutfit}");
                        OutfitWays.Worn(_host, "Join", 0, 1);
                        CoverageProbe.Hit("JS.rejoin-midfloor");
                        _guestSaw.Write(StageFought);
                        // The host ends its own now. In play a buff ends by its clock on every screen; the test has made this one longer.
                        EndSwords();
                        if (RefusedCasts.BuffClock(GameController.playerScripts[0].assignedSkills[BuffSlot]) is int buff) ChaosStopwatch.Stop(buff);
                        if (_quick)
                        {
                            PumpStages.EndSessionToTitle("Test: leaving.");
                            Enter(Phase.Title, now);
                            return;
                        }
                        _awaited = StageCleared;
                        _matches = 0;
                        Enter(Phase.Ended, now);
                        return;
                    }
                    if (!_cameBack)
                    {
                        CoverageProbe.Hit("JS.gates-open");
                        _cameBack = true;
                    }
                    else
                    {
                        CoverageProbe.Hit("JS.rejoin-cleared");
                        if (_held)
                        {
                            Enter(Phase.Swings, now);
                            return;
                        }
                        _guestSaw.Write(StageCleared);
                        _awaited = StageNext;
                    }
                    Leave(now);
                    return;
                }
            }
            TimedOut(now, StepLimit, "same-as-host-" + _awaited, _difference + "; no match" + GatesWanted);
        }

        // ---- what the host's wizard holds as the guest joins ----

        // Without this relic a held basic arcana ends with its row of three swings, and the next one needs a press.
        private const string HeldBasic = "ShockTouchBasic", HeldBall = "UseWindBall", FullAuto = "AttackSpeedItem";
        private const int BallSlot = 3, WantedSwings = 5;
        private const float HeldLimit = 8f, PressAgainSec = 1.5f, LapseSec = 0.5f;
        private int _hold = -1;   // host: the button that is held, -1 = none
        private int _downNow = -1;
        private float _downAt, _castingAt, _lapse;
        private int _heldLooks;   // host: frames in which the guest was there and the button down
        private bool _heldSeen;   // guest: the copy held the ball

        private static Player.SkillState? CastOf(int skill)
        {
            var wizard = GameController.playerScripts[0];
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && ReferenceEquals(cast, wizard.assignedSkills[skill]) ? cast : null;
        }

        private void Hold(int skill, string arcana)
        {
            var wizard = GameController.playerScripts[0];
            wizard.AssignSkillSlot(skill, arcana, false, false);
            if (arcana == HeldBasic && !wizard.inventory.ContainsItem(FullAuto)) wizard.inventory.AddItem(FullAuto, false, true);
            _hold = skill;
            _lapse = 0f;
            _heldLooks = 0;
        }

        private InputState HostInput()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            int wanted = _hold;
            // The wizard was not ready for that press. Only while nobody is there to hear of the next one.
            if (_downNow >= 0 && wanted == _downNow && NetManager.PeerSlotCount == 0 && now - _downAt > PressAgainSec && now - _castingAt > PressAgainSec) wanted = -1;
            if (_downNow >= 0 && wanted != _downNow)
            {
                state.ReleasedButtons.Add(InputCapture.GameplayActions[_downNow]);
                _downNow = -1;
                return state;
            }
            if (wanted < 0) return state;
            if (_downNow < 0)
            {
                state.PressedButtons.Add(InputCapture.GameplayActions[wanted]);
                _downAt = now;
            }
            _downNow = wanted;
            state.HeldButtons.Add(InputCapture.GameplayActions[wanted]);
            return state;
        }

        // Host, every frame.
        private void WatchHold()
        {
            if (_hold < 0 || CastOf(_hold) != null) _castingAt = Time.unscaledTime;
            if (_hold < 0 || NetManager.PeerSlotCount == 0) return;
            _heldLooks++;
            _lapse = Mathf.Max(_lapse, Time.unscaledTime - _castingAt);
        }

        private void EndHold(string arcana)
        {
            if (_hold < 0) return;
            string detail = $"longest gap {_lapse:F2} s in {_heldLooks} frames, press {NetManager.LastPress(0, _hold)}";
            if (_heldLooks > 0 && _lapse < LapseSec && NetManager.LastPress(0, _hold) != 0) _host.Pass("held-through-" + arcana, detail);
            else _host.Fail("held-through-" + arcana, detail);
            if (arcana == HeldBasic) GameController.playerScripts[0].inventory.RemoveItem(FullAuto, true, false);
            _hold = -1;
        }

        // Guest: the host's wizard, by the press that was made before this guest dialled.
        private void TickSwings(float now)
        {
            ushort press = NetManager.LastPress(0, 0);
            int swings = AttackDice.CastsSincePress(0, 0);
            string detail = $"{swings} swings of the host's {GameController.playerScripts[0].assignedSkills[0]?.skillID}, press {press}";
            bool seen = swings >= WantedSwings && press != 0 && CastOf(0)?.skillID == HeldBasic;
            bool helper = HasHelper(out string helperIs);
            if (!(seen && helper && _formSeen.All(one => one != null)) && now - _phaseStart < HeldLimit) return;
            if (seen) _host.Pass("held-basic", detail);
            else _host.Fail("held-basic", detail);
            if (helper) _host.Pass("helper-of-a-friend", helperIs);
            else _host.Fail("helper-of-a-friend", helperIs);
            string forms = string.Join("; ", _formSeen.Select(one => one ?? "not there").ToArray());
            if (_formRight.All(right => right)) _host.Pass("helpers-in-their-form", forms);
            else _host.Fail("helpers-in-their-form", forms);
            CheckShots();
            _guestSaw.Write(StageCleared);
            _awaited = StageNext;
            Leave(now);
        }

        private void TickHeld(float now)
        {
            ushort press = NetManager.LastPress(0, BallSlot);
            var cast = CastOf(BallSlot) as Player.ProjectileHoldAttackState;
            bool ball = cast != null && cast.currentProjectile != null;
            bool seen = cast != null && cast.skillID == HeldBall && cast.holdStarted && !cast.holdReleased && ball && press != 0;
            if (!seen && now - _phaseStart < HeldLimit) return;
            string detail = $"the host's wizard is in \"{GameController.playerScripts[0].fsm?.currentStateName}\" {(ball ? "with" : "without")} a ball, press {press}, {now - _phaseStart:F1} s after the floor was the same";
            _heldSeen = seen;
            if (seen) _host.Pass("held-cast", detail);
            else _host.Fail("held-cast", detail);
            _guestSaw.Write(StageHeld);
            Enter(Phase.LetGo, now);
        }

        private void TickLetGo(float now)
        {
            bool down = NetManager.RemoteInputs[0].HeldButtons.Contains(InputCapture.GameplayActions[BallSlot]), casts = CastOf(BallSlot) != null;
            if ((down || casts) && now - _phaseStart < HeldLimit) return;
            string detail = $"button {(down ? "down" : "up")}, the copy {(casts ? "still casts" : "is through")} after {now - _phaseStart:F1} s";
            if (_heldSeen && !down && !casts) _host.Pass("held-cast-ends", detail);
            else _host.Fail("held-cast-ends", detail);
            _guestSaw.Write(StageNext);
            NetManager.Disconnect();
            Finish();
        }

        // ---- the guest alone afterwards ----

        private void TickTitle(float now)
        {
            if (Scene != "TitleScreen" || !TitleScreenPatch.IsQuiet || now - _phaseStart < 3f)
            {
                TimedOut(now, StepLimit, "bars-at-title", "the title screen was not reached");
                return;
            }
            CheckBars("bars-at-title", null);
            GameController.coopOn = false;
            SceneThings.One<TitleScreen>().StartGame(loadPvP: false);
            Enter(Phase.Solo, now);
        }

        private void TickSolo(float now)
        {
            var own = GameController.playerScripts?[0];
            if (Scene == "TitleScreen" || LoadingScreen.loading || own == null || own.fsm == null)
            {
                // As a person does it: the panel asks for a button.
                if (Scene != "TitleScreen" && !LoadingScreen.loading && now - _phaseStart > 5f && !_solo.PumpRejoin(now)) { Finish(); return; }
                TimedOut(now, StepLimit, "bars-alone", "no wizard");
                return;
            }
            if (_soloSince < 0f) _soloSince = now;
            if (now - _soloSince < 3f) return;
            CheckBars("bars-alone", own);
            Finish();
        }

        private float _soloSince = -1f;

        private void CheckBars(string check, Player? own)
        {
            var bar = GameController.playerStatusBars != null ? GameController.playerStatusBars[0] : null;
            if (bar == null) { _host.Fail(check, "no health bar"); return; }
            var wrong = new List<string>();
            foreach (Transform part in bar.transform)
                if (part.name.StartsWith("FriendBar", StringComparison.Ordinal)) wrong.Add(part.name);
            if (own != null)
            {
                if (OwnStatusBar.HolderOf(bar) != own) wrong.Add("the health bar is not its wizard's");
                if (PlayerStatusBar.ItemWindows[0] != bar.itemStatusBar.itemWindow) wrong.Add("the relics are not at the health bar");
                if (GameUI.P1Hud.player != own) wrong.Add("the bar below is not its wizard's");
            }
            string text = string.Join(", ", wrong.ToArray());
            if (text == "") _host.Pass(check, "as in the original");
            else _host.Fail(check, text);
        }

        // Equal states are not enough: see TickCompare.
        private string GatesWanted => _awaited == StageFought ? " with a closed gate"
            : _awaited == StageCleared ? " with every gate open" : "";

        private static readonly ReadBehind StateFile = new ReadBehind(StatePath);
        private long _published;

        private static bool ReadState(out string stage, out string state)
        {
            stage = state = "";
            string text = StateFile.Read();
            int split = text.IndexOf('\n');
            if (split < 0) return false;
            stage = text.Substring(0, split);
            state = text.Substring(split + 1);
            return true;
        }

        // ---- the compared state ----

        private static string Snapshot()
        {
            var ids = new List<int>();
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (Alive(pair.Value)) ids.Add(pair.Key);
            ids.Sort();
            return "alive=" + string.Join(",", ids.ConvertAll(i => i.ToString()).ToArray()) +
                   "\ncleared=" + SurvivalRoomSync.DebugCleared() +
                   "\n" + ClosedGates() +
                   "\nlayout=" + LayoutHash();
        }

        private const string NoGates = "\ngates=\n";

        // What bars the way now, read from the colliders: the gates of survival rooms and the walls
        // that come out of the ground.
        private static string ClosedGates()
        {
            var closed = new List<string>();
            foreach (var room in SceneThings.All<SurvivalRoom>())
                foreach (Transform part in room.transform)
                    if (part.name.EndsWith("Gate", StringComparison.Ordinal)) AddClosed(closed, part);
            foreach (var wall in SceneThings.All<RetractableWall>()) AddClosed(closed, wall);
            closed.Sort(string.CompareOrdinal);
            return "gates=" + string.Join(" ", closed.ToArray());
        }

        private static void AddClosed(List<string> closed, Component part)
        {
            int barriers = 0;
            // An open gate is switched off as a whole; its colliders stay enabled and are still found.
            foreach (var collider in part.GetComponentsInChildren<Collider2D>())
                if (collider.enabled && collider.gameObject.activeInHierarchy) barriers++;
            Vector3 at = part.transform.position;
            if (barriers > 0) closed.Add($"{part.name}@{Mathf.RoundToInt(at.x)},{Mathf.RoundToInt(at.y)}*{barriers}");
        }

        private static string OneLine(string state) => state.Replace('\n', ' ');

        private static bool Alive(Enemy enemy) =>
            enemy != null && !(enemy is TrainingDummy) && (enemy.fsm == null || enemy.fsm.currentStateName != "Dead");

        internal static string LayoutHash()
        {
            var text = new StringBuilder();
            foreach (var room in Level.GridRoomTupleList) Append(text, room.Second);
            foreach (var hall in Level.GridHallTupleList) Append(text, hall.Second);
            return $"{Level.GridRoomTupleList.Count}/{Level.GridHallTupleList.Count}/{text.ToString().GetHashCode():X8}";
        }

        private static void Append(StringBuilder text, Component part)
        {
            if (part == null) { text.Append("none;"); return; }
            Vector3 at = part.transform.position;
            text.Append(part.name).Append('@').Append(Mathf.RoundToInt(at.x)).Append(',')
                .Append(Mathf.RoundToInt(at.y)).Append(';');
        }
    }
}
#endif

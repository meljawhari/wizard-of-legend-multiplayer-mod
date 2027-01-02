#if DEBUG
using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boss-sync: the host's wizard walks into the trigger of the ice boss's room. That starts the fight, and the game
    // calls the guest's in, which waits a few steps before it.
    //   walked-in      a wizard set off the trigger
    //   called-apart   host: nobody was called to a place where another wizard stands, though the game's draw is the unlucky one (SetDownWatch).
    //                  Without the fix: leave out the patch in SetDownBeside.cs.
    //   boss-bar       while he fights, his health bar is on this screen with his name and the host's share of health (picture)
    //   boss-bar-back  guest: the same after it came back in the middle of the fight (picture)
    //   bar-gone       the bar left with him
    //   back-in-cast   the host's ice boss used his Water Barrage while the guest came back
    //   no-ring        the orbs that the guest's boss did not let go in time do not go on circling around him
    //   called-in      guest: its wizard stands where the host's game put it as soon as the host says so
    //   boss-bound     both sides have a boss, and it has an id
    //   first-state    guest: as soon as he has it, he is in the state of the host's, and not in the one that he waited in. Not after
    //                  coming back: that news has no state.
    //                  Without the fix: in EnemyStateSync.cs, HostAnnouncePlaced, without the line with WithState.
    //   hp-stream      the host sets an HP value no fight produces; the guest's boss shows it
    //   states         the boss goes through several states
    //   back-outline   guest, last form: the outline of his armor is there at once, not only from his next round of attacks on
    //   back-in-fight  the guest left in mid-fight and the host set another HP value. Back again it has
    //                  the wall, one boss with the host's id and HP, and the music it heard before
    //   no-intro       guest: meanwhile the boss did not appear once more, and nobody talked
    //   same-boss      guest: the boss has the id it has on the host
    //   same-states    guest: its boss showed no state that the host's never was in. Without the fix: in WatchState, return before _noted is written: it fails in
    //                  about half of the runs, when a new attack begins just before the end
    //   no-unbound     no enemy without an id at the end of the fight, and none that was without one for 5 s at any time, so nothing was spawned
    //                  twice. Of all that were seen since the boss: at the end he and his orbs can be gone already
    //   boss-died      the boss enters Dead exactly once
    //   boss-left      the boss left and its room noticed. The exit is not checked: in co-op the
    //                  game first starts a duel, and opens it when one wizard is left
    //   orbs           the ice boss shoots his Water Barrage at wizards that the host moves to and fro: the guest's orbs
    //                  burst where the host's do (ShotPlaceSync). The guest's boss wants the stronger barrage each time, as
    //                  the game's own choice can leave it, and must shoot as many as the host's all the same.
    //                  Without the fix: in EnemyStateSync.cs, TakeState, set queueUltimate only if entry.Ultimate.
    //   orb-stopped    guest: one orb of each barrage was stopped as it was let go, as by an icicle that no longer stands on the host, and
    //                  heard only later where the host's burst. "orbs" shows that it burst there too.
    //                  Without the fix: in ShotPlaceSync.cs, MustWait, without the line with WaitSec: "orbs" fails.
    //   perfect        before he falls, both wizards get the relic that grows with each boss beaten unhurt, and full health. On both screens it is worth 10 % more
    //                  for both, though the guest came into the middle of the fight and calls none perfect itself.
    //                  Without the fix: in RunNumbersSync.cs, GuestTake, without TakePerfect: the guest's stay at 0.
    //   weakness       boss-sync: they also get the one that pays for a boss who falls to the element he is weak to. His last blow is of that element: it has
    //                  paid and is gone on both screens
    // -last1, -last2, -last3: the last boss. While the guest is away the host beats his first form, or his
    // first two, and the guest comes back to the second or third: also the arena, his look and the
    // weaker evasion of the wizards. "Dead" is then entered once per form on the host.
    // -last1: it comes back to the first form, after he called his shield, and sees the barrier around him too.
    // -last2: his armor is off on the host while the guest comes back: it is off there too, and nobody sees it break (armor-gone-quietly).
    //                  Without the fix: in LastBossPuppet.cs, Prepare, false in place of first.
    // Then the host beats two forms with the guest there. The third form
    // is switched on by the test, because it needs a save that has beaten him.
    //   armor-off      he calls his first shield without armor, on both sides
    //   stands-firm    first form: half a second later nothing can push him, on every screen. Without the fix: in LastBossPuppet.cs let StandFirm
    //                  begin with "return;"
    //   shield-gone    -last1: in his second form no barrier is left around him. Without the fix: in LastBossPuppet.cs, RaiseBarrier, boss.transform.parent
    //                  in place of boss.bossObjects: the guest that came back has one. The same without "firstForm &&" in BossForms.LacksBarrier
    //   shield-follows first form: the host then takes part of his shield away (and stays in the fight until that is judged); every guest sees so within 3 s. Without the fix: in EnemyStateSync.cs
    //                  leave out "enemy.health.shieldStat.CurrentValue = b.Entry.Shield;": a guest's stays full
    //   volley         -last3, host: with a wizard close by he uses his strongest chaos balls, two at a time until one
    //                  touches somebody. The comparison of the screens counts the balls
    //   orbs-charge    -last3: he calls the laser orbs of his ultimate. Each charges as long on the guest as on the host, and at least one for 1 s.
    //                  Without the fix: in LaserOrbs.cs, Arm, leave out the assignment: 0.75 s on the guest.
    // Three locked fights and a portal lie between the arrival and his throne room, so the wizards are
    // put into it, the host's first, and walk the last steps to the trigger themselves.
    // The kill is forced through the boss's own Dead state: the bots do not fight. The
    // host keeps both wizards healthy. The boss dialog is skipped, except that the returning guest
    // would show it if the room's intro ran there.
    [Scenario("boss-sync")]
    [Scenario("boss-sync-last1", 1)]
    [Scenario("boss-sync-last2", 2)]
    [Scenario("boss-sync-last3", 3)]
    internal sealed class BossSyncProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GoBoss, AwaitScene, Enter, Fight, Death,
                             Alone, Serve, Leave, Redial, Back }

        private const float FormSec = 6f; // from one fall to the next: the intro between takes three
        private const float ArenaSize = 30f; // from one side to the other
        private const string DeadState = "Dead";
        private const int MarkerHp = 321;
        private const int AwayHp = 222;
        private const string Fighting = "fighting", Leaving = "leave", Away = "away";
        private const int StatesWanted = 3;
        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;
        private const float SceneTimeoutSec = 60f;
        private const float EnterTimeoutSec = 90f;
        private const float FightTimeoutSec = 60f;
        private const float HostFightSec = 10f;
        private const float VolleySec = 6f; // into the fight: the comparison leaves out the seconds after a load
        private const float VolleyUnits = 1.5f;
        private const float WaitUnits = 5f;     // below the trigger's edge, so that the call moves the guest's wizard far enough to see
        private const float CalledUnits = 1.5f; // no wizard goes that far between two states of the host
        private const float ThereUnits = 0.5f, ThereSec = 0.1f; // without the count of the host it took 0.25 s
        private const float DeathTimeoutSec = 60f;
        private const float RejoinTimeoutSec = 120f;

        private readonly IScenarioHost _host;
        private readonly int _lastForm; // the last boss's form at the return, 0 = another boss
        private readonly string BossScene;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(1);
        private readonly System.Collections.Generic.List<string> _states =
            new System.Collections.Generic.List<string>();
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private BossRoomEventHandler? _room;
        private readonly BotWalk _walk = new BotWalk();
        private Collider2D? _trigger; // not at the room object's own position, which is the arrival platform
        private bool _entered;
        private Vector2? _hostHad; // guest: where the host last had its wizard
        private float _calledAt = -1f; // unscaled time
        private bool _calledIn;
        private Boss? _boss;
        private const float BarBeginSec = 3f; // it fades in and fills up, 1.25 s
        private const float BarLateSec = 0.5f; // the host's news, and this file's
        private const float BarOff = 0.01f;
        private readonly StageFile _hostsHealth = new StageFile("boss-sync-health"); // his share of health, "" while he does not fight
        private bool _barRight;
        private float _barWrongAt = -1f, _barStaysAt = -1f;
        private string _barFault = "", _pictured = "";
        private string _lastState = "";
        private int _deaths;
        private readonly StageFile _hostFight = new StageFile("boss-sync"); // "id;state,state,...;stage;hp"
        private readonly StageFile _guestIsBack = new StageFile("boss-sync-guest");
        private string _stage = Fighting; // host
        private bool _rejoined;           // the guest left and came back
        private string _music = "";       // guest: in the fight, before it left
        private string _arena = "";       // likewise: what stands in the last boss's arena
        private int _introLooks;
        private string _intro = "";       // guest: what it saw of one after it came back
        private bool _marked;
        private bool _killed;
        private const float GivenSec = 2f, PaidSec = 5f; // until the guest carries them; until its relics are the host's
        private float _givenAt = -1f, _leftAt = -1f;
        private bool _volley;
        private const float SummonSec = 9f, ChargesSec = 15f, SameCharge = 0.1f; // into the fight: his balls are over; the orbs have fired twice at most
        private const float SlowCharge = 0.9f; // the others take 0.75 s
        private const string None = "-";
        private bool _summoned;
        private static readonly System.Collections.Generic.Dictionary<LaserOrb, float> _charging = new System.Collections.Generic.Dictionary<LaserOrb, float>();
        private static readonly System.Collections.Generic.SortedDictionary<int, float> _charges = new System.Collections.Generic.SortedDictionary<int, float>(); // of the first attack of each orb, by its id
        private bool _sawArmor;
        private const int ShieldLeft = 500; // of 700
        private const float FirmSec = 0.5f, FollowSec = 3f;
        private float _armorSeenAt;
        private bool _judgedFirm, _judgedShield;
        private const string Barrage = "IceBossWaterBarrage";
        private const float OrbsSec = 2f, LandedSec = 1f, MoveSec = 0.15f, MoveUnits = 2f, SamePlace = 0.5f;
        private const int StoppedOrb = 1;
        private bool _orbs;
        private float _barrageAt = -1f; // when the boss was last seen in it
        private bool _backInCast;       // guest
        private int _ringLooks; // after a barrage that was seen here
        private const float LookSec = 0.2f;
        private float _nextLook;
        private int _rings, _ringSeen; // looks in a row with orbs circling around a boss who does something else; the most orbs
        private float _nextMove;
        private Vector2[]? _stood; // host: the wizards, before it moved them
        private readonly int[] _wizardHp = new int[2];

        public string[] RequiredTags =>
            new[] { "W1L.boss.scene", "W1L.boss.bound", "W1L.boss.hp", "W1L.boss.rejoin", "W1L.boss.died", "W1L.boss.left" };

        public string[] ResidueTags => new string[0];

        public BossSyncProof(IScenarioHost host, int lastForm)
        {
            _host = host;
            _lastForm = lastForm;
            if (lastForm == 3)
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LaserOrb.LaserOrbAttackState), "OnEnter"), postfix: new HarmonyMethod(typeof(BossSyncProof), nameof(OrbCharges)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LaserOrb.LaserOrbAttackState), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(BossSyncProof), nameof(OrbFires)));
                _next.Clear();
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss), "TransitionToNextState"), prefix: new HarmonyMethod(typeof(BossSyncProof), nameof(PicksNext)));
            }
            if (lastForm == 2)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss), "AllowHurtState"), prefix: new HarmonyMethod(typeof(BossSyncProof), nameof(ArmorChanges)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "CheckForPerfectFight"), prefix: new HarmonyMethod(typeof(BossSyncProof), nameof(UnhurtAsItIsJudged)));
            BossScene = lastForm > 0 ? "FinalBossLevel" : "IceBossLevel";
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            if (host.IsHostRole)
            {
                _hostFight.Clear();
                _hostsHealth.Clear();
                _guestIsBack.Clear();
            }
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(BotPolicy);
        }

        // ---- his armor, as the guest comes back ----

        private static bool _armorStaysOff; // host
        private static int _armorBroke;     // for all to see
        private bool _sawFirstArmor;

        private static bool ArmorChanges(FinalBoss __instance, bool __0)
        {
            if (_armorStaysOff && !__0) return false;
            if (__0 && !__instance.chaosMode && !EnemyArmor.IsOff(__instance)) _armorBroke++;
            return true;
        }

        // Guest, every frame after its return: what the host's first news did. Later his armor may break as on the host.
        private void WatchFirstArmor()
        {
            if (_lastForm != 2 || _sawFirstArmor || _boss == null || !(_boss.GetComponent<EnemyNetId>()?.AppliedSeq >= 0)) return;
            _sawFirstArmor = true;
            if (!EnemyArmor.IsOff(_boss)) _host.Fail("armor-gone-quietly", "nothing was tested, or the host's news was not followed: his armor is on");
            else if (_armorBroke > 0) _host.Fail("armor-gone-quietly", "it broke here once more");
            else _host.Pass("armor-gone-quietly", "off, and nobody saw it break");
        }

        private InputState BotPolicy()
        {
            var state = new InputState();
            if (!_host.IsHostRole && _phase == Phase.AwaitScene
                && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
                _hubReady.Beat(state);
            if (_phase != Phase.Enter || _trigger == null || !_trigger.enabled) return state;
            if (_lastForm > 0 && FarFromTrigger(_trigger, OwnPosition())) return state; // see EnterThroneRoom
            Vector2 to = (Vector2)_trigger.bounds.center - OwnPosition();
            DebugMarkers.StatusText = $"walking to the boss trigger d={to.magnitude:F1}";
            // The guest's must not cross it first: then the game calls the host's wizard to it.
            if (_host.IsHostRole ? to.magnitude > 0.1f : OwnPosition().y < _trigger.bounds.min.y - WaitUnits) state.MoveVector = _walk.Toward(OwnPosition(), _trigger.bounds.center);
            return state;
        }

        private static Vector2 OwnPosition()
        {
            var scripts = GameController.playerScripts;
            int slot = InputCapture.LocalSlot;
            var me = scripts != null && slot < scripts.Length ? scripts[slot] : null;
            return me != null ? (Vector2)me.transform.position : Vector2.zero;
        }

        // Guest: from the host's news of the call to the own wizard being there.
        private void WatchCall(float now)
        {
            int own = NetManager.OwnSlot;
            if (_calledIn || own < 1 || _trigger == null || !PlayerStateSync.HasStreamPos[own]) return;
            Vector2 host = PlayerStateSync.LastStreamPos[own];
            // From far away it is not a call: see EnterThroneRoom.
            if (_calledAt < 0f && _hostHad != null && !FarFromTrigger(_trigger, _hostHad.Value) && Vector2.Distance(host, _hostHad.Value) > CalledUnits) _calledAt = now;
            _hostHad = host;
            if (_calledAt < 0f) return;
            float off = Vector2.Distance(OwnPosition(), host), took = now - _calledAt;
            if (off > ThereUnits && took <= ThereSec) return;
            _calledIn = true;
            if (off <= ThereUnits) _host.Pass("called-in", $"after {took * 1000f:0} ms at {host}");
            else _host.Fail("called-in", $"after {took * 1000f:0} ms still {off:F1} units from {host}");
        }

        public void Tick(float now)
        {
            if (!_host.IsHostRole && (_phase == Phase.Enter || _phase == Phase.Fight) && !_rejoined) WatchCall(now);
            if (_phase is Phase.Fight or Phase.Alone or Phase.Serve or Phase.Death) WatchBar(now);
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.GoBoss: TickGoBoss(now); break;
                case Phase.AwaitScene: TickAwaitScene(now); break;
                case Phase.Enter: TickEnter(now); break;
                case Phase.Fight: TickFight(now); break;
                case Phase.Death: TickDeath(now); break;
                case Phase.Alone: TickAlone(now); break;
                case Phase.Serve: TickServe(now); break;
                case Phase.Leave: TickLeave(now); break;
                case Phase.Redial: TickRedial(now); break;
                case Phase.Back: TickBack(now); break;
            }
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

        private bool TimedOut(float now, float limit, string check, string why)
        {
            if (now - _phaseStart <= limit) return false;
            _host.Fail(check, why);
            _host.Finish();
            return true;
        }

        private static bool WizardsPresent()
        {
            if (LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            return scripts != null && scripts.Length >= 2 && scripts[0] != null && scripts[1] != null;
        }

        private void TickBoot(float now)
        {
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= 1
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole ? "guest slotted" : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            TimedOut(now, ConnectTimeoutSec, "joined", "no session in time");
        }

        private void TickSetup(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { _host.Finish(); return; }
            if (WizardsPresent() && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                DebugMenu.godModeOn = true; // only read by the boss room: no dialog
                EnterPhase(_host.IsHostRole ? Phase.GoBoss : Phase.AwaitScene, now);
                return;
            }
            TimedOut(now, SetupTimeoutSec, "hub", "wizards missing");
        }

        private void TickGoBoss(float now)
        {
            if (LoadingScreen.loading || _hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
            GameController.LoadLevel(BossScene);
            EnterPhase(Phase.AwaitScene, now);
        }

        private void TickAwaitScene(float now)
        {
            if (SceneManager.GetActiveScene().name == BossScene && WizardsPresent())
            {
                _room = SceneThings.One<BossRoomEventHandler>();
                if (_room == null) { _host.Fail("boss-scene", "no boss room"); _host.Finish(); return; }
                _trigger = _room.GetComponent<Collider2D>();
                CoverageProbe.Hit("W1L.boss.scene");
                _host.Pass("boss-scene", $"{BossScene}, {Where()}");
                if (_host.IsHostRole) SetDownWatch.Arm();
                EnterPhase(Phase.Enter, now);
                return;
            }
            TimedOut(now, SceneTimeoutSec, "boss-scene", $"never reached {BossScene}");
        }

        internal static bool FarFromTrigger(Collider2D trigger, Vector2 at) => at.y < trigger.bounds.min.y - 10f;

        // The last boss: to the steps between the health crystal and the trigger. Every instance calls it.
        internal static void EnterThroneRoom(Collider2D trigger, int players)
        {
            var wizards = GameController.playerScripts;
            if (!trigger.enabled) return;
            for (int slot = 0; slot < players; slot++)
                if (wizards[slot] == null || wizards[slot].fsm == null || !(wizards[slot].fsm.currentStateName is "Idle" or "Run"))
                    return; // still arriving
            if (!NetManager.IsHost && FarFromTrigger(trigger, wizards[0].transform.position)) return;
            for (int slot = 0; slot < players; slot++)
            {
                var wizard = wizards[slot];
                if (!NetManager.IsHost && slot != NetManager.OwnSlot || !FarFromTrigger(trigger, wizard.transform.position)) continue;
                float side = slot == 0 ? -1.5f : slot == 1 ? 1.5f : 0f;
                var to = new Vector2(trigger.bounds.center.x + side, trigger.bounds.min.y - 3f);
                HostPlaces.Put(wizard, to);
                Plugin.Log.LogInfo($"[AUTOTEST] wizard {slot} put into the throne room at {to}");
            }
        }

        private void TickEnter(float now)
        {
            if (_lastForm > 0) EnterThroneRoom(_trigger!, 2);
            if (!_entered && !_trigger!.enabled) // the room switches it off when a wizard enters
            {
                _entered = true;
                _host.Pass("walked-in", Where());
                if (_host.IsHostRole)
                {
                    string seen = $"{SetDownWatch.Called} time(s) called;{SetDownWatch.Wrong}";
                    if (SetDownWatch.Called > 0 && SetDownWatch.Wrong == "") _host.Pass("called-apart", seen);
                    else _host.Fail("called-apart", seen);
                }
            }
            _boss = RoomBoss();
            var netId = _boss != null ? _boss.GetComponent<EnemyNetId>() : null;
            if (netId != null)
            {
                CoverageProbe.Hit("W1L.boss.bound");
                _host.Pass("boss-bound", $"{_boss!.name} id {netId.Id}");
                if (!_host.IsHostRole && !_rejoined)
                {
                    string shows = $"state {netId.AppliedSeq} of the host's, {_boss.fsm.currentStateName}";
                    if (netId.AppliedSeq >= 0) _host.Pass("first-state", shows);
                    else _host.Fail("first-state", shows);
                }
                EnterPhase(Phase.Fight, now);
                return;
            }
            if (!_entered) TimedOut(now, EnterTimeoutSec, "walked-in", "nobody reached the trigger: " + Where());
            else TimedOut(now, EnterTimeoutSec, "boss-bound", _boss == null ? "no boss appeared" : "boss has no id");
        }

        private string Where() =>
            $"own wizard at {OwnPosition()}, trigger {_trigger!.bounds.center} size {_trigger.bounds.size}";

        private Boss? RoomBoss() =>
            AccessTools.Field(typeof(BossRoomEventHandler), "boss").GetValue(_room) as Boss;

        private bool RoomFlag(string field) =>
            (bool)AccessTools.Field(typeof(BossRoomEventHandler), field).GetValue(_room);

        // ---- his health bar ----

        private string BarCheck => !_host.IsHostRole && _rejoined ? "boss-bar-back" : "boss-bar";

        private bool BossFights() =>
            _boss != null && _boss.fsm != null && _boss.fsm.currentStateName != DeadState
            && RoomFlag("bossSpawned") && !RoomFlag("bossDefeated") && (_lastForm == 0 || Form != 0);

        private void WatchBar(float now)
        {
            bool fights = BossFights();
            if (_host.IsHostRole) _hostsHealth.Write(fights ? _boss!.health.HealthPercentage.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) : "");
            string hosts = _hostsHealth.Read();
            string wrong = "";
            if (fights && hosts.Length > 0)
            {
                wrong = BarWrong(float.Parse(hosts, System.Globalization.CultureInfo.InvariantCulture));
                if (wrong.Length == 0 && !_barRight)
                {
                    _barRight = true;
                    if (_pictured != BarCheck) Picture.Take(BarCheck);
                    _pictured = BarCheck;
                }
            }
            if (wrong.Length == 0) { _barWrongAt = -1f; return; }
            if (_barWrongAt < 0f) _barWrongAt = now;
            if (_barFault.Length == 0 && now - _barWrongAt > (_barRight ? BarLateSec : BarBeginSec)) _barFault = wrong;
        }

        private string BarWrong(float hosts)
        {
            var bar = _boss!.healthBar;
            if (bar == null || !bar.isActiveAndEnabled) return "no bar";
            if ((bool)AccessTools.Field(typeof(EnemyHealthBar), "fillingIn").GetValue(bar)) return "it still fills up";
            foreach (string part in new[] { "enemyNameText", "HPBarFill" })
            {
                var graphic = MenuDriver.Get<UnityEngine.UI.Graphic>(bar, part);
                if (graphic == null || !graphic.isActiveAndEnabled || graphic.canvasRenderer.GetAlpha() < 0.9f) return part + " cannot be seen";
            }
            string name = MenuDriver.Get<UnityEngine.UI.Text>(bar, "enemyNameText")!.text;
            if (name.Length == 0 || name != _boss.BossDisplayName) return $"the name '{name}' instead of '{_boss.BossDisplayName}'";
            float shown = MenuDriver.Get<UnityEngine.UI.Image>(bar, "HPBarFill")!.fillAmount;
            return Mathf.Abs(shown - hosts) <= BarOff ? "" : $"it shows {shown:F3} of his health, the host has {hosts:F3}";
        }

        // As the guest leaves, and at the end.
        private void JudgeBar()
        {
            if (_barRight && _barFault.Length == 0) _host.Pass(BarCheck, $"'{_boss!.BossDisplayName}', health as on the host");
            else _host.Fail(BarCheck, _barFault.Length > 0 ? _barFault : "it was never right");
            _barRight = false;
            _barFault = "";
            _barWrongAt = -1f;
        }

        // Host. "perfect" is about what the relic is worth after a fight without a hit. The game judges that in the frame after his death, and what he had made still strikes then: a beam of his hit
        // the host's wizard 23 ms after he fell, and the relic was worth nothing for either (boss-sync-last3 2026-12-30_19-52-16). That is the game's own, with one player too.
        private static void UnhurtAsItIsJudged(int[] ___playerStartHealthValues)
        {
            if (!NetManager.IsHost || ___playerStartHealthValues == null) return;
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard == null || wizard.playerID >= ___playerStartHealthValues.Length) continue;
                int atStart = ___playerStartHealthValues[wizard.playerID], now = wizard.health.CurrentHealthValue;
                if (now <= 0 || now >= atStart) continue;
                Plugin.Log.LogInfo($"[AUTOTEST] note P{wizard.playerID} was struck as the boss fell, {now} of {atStart}: made whole before the fight is judged");
                wizard.health.CurrentHealthValue = atStart;
            }
        }

        // Host: a wizard's HP is the host's to set, so this reaches the guest as well.
        private void KeepWizardsHealthy()
        {
            for (int i = 0; i < _wizardHp.Length; i++)
            {
                var wizard = GameController.playerScripts[i];
                if (wizard == null) continue;
                if (_wizardHp[i] == 0) _wizardHp[i] = wizard.health.CurrentHealthValue;
                else wizard.health.CurrentHealthValue = _wizardHp[i];
            }
        }

        private void WatchState()
        {
            if (_boss == null || _boss.fsm == null) return;
            string state = _boss.fsm.currentStateName;
            if (state == Barrage) _barrageAt = Time.unscaledTime;
            if (_lastForm == 0) WatchRing((IceBoss)_boss);
            // The relic that pays for his weakness asks the table on every screen. Of an element that is not in it nobody could show that.
            if (_lastForm == 0 && !Health.eleWheelDict.ContainsKey(_boss.health.entityElement))
            {
                _host.Note("boss-element", $"{_boss.health.entityElement} is weak to nothing; Water for this test");
                _boss.health.entityElement = ElementType.Water;
            }
            // The last boss stands in his room with his arms crossed, in this state, from the start. On a guest he does so until
            // the host's first news of him. An entrance after that counts, also for "no-intro".
            if (_lastForm > 0 && state == BossForms.Entrance && _boss.GetComponent<EnemyNetId>() is EnemyNetId own && own != null
                && !_host.IsHostRole && own.AppliedSeq < 0) return;
            if (state == _lastState) return;
            _lastState = state;
            if (state == DeadState) _deaths++;
            if (_states.Contains(state)) return;
            _states.Add(state);
            // Whatever step the host is in: the boss goes on fighting after the last note (28 December: in the 2 s in which the wizards get their relics).
            if (_noted == null) return;
            _noted[1] = string.Join(",", _states.ToArray());
            _hostFight.Write(string.Join(";", _noted));
        }

        private string[]? _noted; // host: the parts of its last note to the guest

        private bool OrbsHaveLanded(float now) => now - _barrageAt > LandedSec;

        private void WatchRing(IceBoss boss)
        {
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + LookSec;
            int circling = 0;
            if (ShotPlaceSync.BarrageIsOver(boss))
                foreach (var orb in SceneThings.All<WaterBarrage>())
                    if (ShotPlaceSync.Circles(orb)) circling++;
            if (_barrageAt >= 0f && ShotPlaceSync.BarrageIsOver(boss)) _ringLooks++;
            _rings = circling > 0 ? _rings + 1 : 0;
            if (_rings > 1) _ringSeen = Mathf.Max(_ringSeen, circling);
        }

        // What the game does as his Idle ends, or he could be stunned out of it on the host only.
        private void BeginBarrage()
        {
            _boss!.AllowHurtState(false);
            _boss.fsm.ChangeState(Barrage, true);
            WatchState();
        }

        private const float WithoutIdSec = 5f;
        private readonly System.Collections.Generic.HashSet<int> _idsSeen = new System.Collections.Generic.HashSet<int>(), _leftWithoutId = new System.Collections.Generic.HashSet<int>();
        private readonly System.Collections.Generic.Dictionary<int, float> _withoutId = new System.Collections.Generic.Dictionary<int, float>(); // since when

        private static System.Collections.Generic.List<Enemy> Unbound()
        {
            var all = new System.Collections.Generic.List<Enemy>();
            SceneEnemySync.UnboundInto(all);
            return all;
        }

        private void WatchIds()
        {
            foreach (int id in EnemyStateSync.SnapshotIds().Keys) _idsSeen.Add(id);
            foreach (var one in Unbound())
            {
                int key = one.GetInstanceID();
                if (!_withoutId.TryGetValue(key, out float since)) _withoutId[key] = Time.unscaledTime;
                else if (Time.unscaledTime - since > WithoutIdSec) _leftWithoutId.Add(key);
            }
        }

        private void TickFight(float now)
        {
            WatchState();
            WatchIds();
            if (_boss == null) { _host.Fail("hp-stream", "the boss disappeared"); _host.Finish(); return; }
            if (_lastForm > 0 && !_rejoined) WatchArmor((FinalBoss)_boss);
            bool timeUp = now - _phaseStart > HostFightSec;
            if (_host.IsHostRole)
            {
                KeepWizardsHealthy();
                TellGuest();
                if (!_marked && RoomFlag("bossSpawned"))
                {
                    _marked = true;
                    _phaseStart = now; // the fight starts here
                    _boss.health.CurrentHealthValue = MarkerHp;
                    if (_lastForm == 3)
                    {
                        AccessTools.Field(typeof(FinalBossRoomEventHandler), "superModeAvailable").SetValue(_room, true);
                        ((FinalBoss)_boss).superModeAvailable = true;
                    }
                    CoverageProbe.Hit("W1L.boss.hp");
                    _host.Pass("hp-stream", $"boss HP set to {MarkerHp}");
                    return;
                }
                if (_rejoined && _lastForm == 0 && (_orbs || now - _phaseStart > OrbsSec && OrbsHaveLanded(now))) Orbs(now);
                if (_rejoined && _lastForm == 3 && !_volley && now - _phaseStart > VolleySec) Volley();
                if (_rejoined && _lastForm == 3 && !_summoned && now - _phaseStart > SummonSec) Summon();
                if (_marked && timeUp && ShieldJudged(_boss as FinalBoss) && (!_rejoined || _lastForm > 0 && (_lastForm < 3 || _next.Count == 0 && now - _phaseStart > ChargesSec) || _orbs && OrbsHaveLanded(now)))
                {
                    if (_rejoined) { FinishFight(now); return; }
                    _stage = Leaving;
                    TellGuest();
                    EnterPhase(Phase.Alone, now);
                    return;
                }
            }
            else
            {
                if (!_marked && _boss.health.CurrentHealthValue == MarkerHp)
                {
                    _marked = true;
                    CoverageProbe.Hit("W1L.boss.hp");
                    _host.Pass("hp-stream", $"boss HP follows the host: {MarkerHp}");
                    if (!_calledIn) _host.Fail("called-in", "the host did not call the own wizard in");
                }
                if (_marked && !_rejoined && HostSays(2) == Leaving)
                {
                    JudgeBar();
                    _music = Music();
                    _arena = Arena();
                    PumpStages.EndSessionToTitle("Test: leaving.");
                    EnterPhase(Phase.Leave, now);
                    return;
                }
                if (_rejoined && _lastForm == 0 && _lastState != Barrage && _boss.fsm.GetState(Barrage) is Boss.BossUltimateState barrage)
                    AccessTools.Field(typeof(Boss.BossUltimateState), "queueUltimate").SetValue(barrage, true);
                // Its own late orbs of the barrage before have burst by then, and the first of this one has not.
                if (_rejoined && ShotPlaceSync.Places == null && HostSays(5) == Counting)
                {
                    ShotPlaceSync.Places = new System.Collections.Generic.List<Vector2>();
                    ShotPlaceSync.Stopped = 0;
                    Diagnostics.SyncRecorder.StepApart("an orb of the barrage stops");
                    ShotPlaceSync.StopsOrb = StoppedOrb;
                }
                if (_deaths > 0)
                {
                    if (!_marked) { _host.Fail("hp-stream", $"never saw {MarkerHp} HP"); _host.Finish(); return; }
                    string told = _hostFight.Read();
                    if (told.Length == 0) { TimedOut(now, FightTimeoutSec, "same-boss", "the host wrote nothing"); return; }
                    CompareWithHost(told);
                    FinishFight(now);
                    return;
                }
            }
            TimedOut(now, FightTimeoutSec, "states", "the fight did not end");
        }

        // He has no id yet when he takes it off.
        private void WatchArmor(FinalBoss boss)
        {
            if (_sawArmor)
            {
                JudgeShield(boss);
                return;
            }
            if (_lastState != BossForms.Shielding) return;
            if (!_host.IsHostRole && boss.GetComponent<EnemyNetId>().AppliedSeq < 0) return;
            _sawArmor = true;
            _armorSeenAt = Time.unscaledTime;
            if (boss.evadeMode) _host.Pass("armor-off", _lastState);
            else _host.Fail("armor-off", "he has it on in " + _lastState);
        }

        // While his shield holds: nothing pushes him, and what is left of it is the host's.
        private void JudgeShield(FinalBoss boss)
        {
            float since = Time.unscaledTime - _armorSeenAt;
            if (!boss.chaosMode) return; // only his first shield is meant to hold him
            if (!_judgedFirm && since >= FirmSec && boss.health.CurrentShieldValue > 0)
            {
                _judgedFirm = true;
                if (boss.health.ignoreKnockbackVarStat.CurrentValue) _host.Pass("stands-firm", $"shield {boss.health.CurrentShieldValue}");
                else _host.Fail("stands-firm", $"he can be pushed with a shield of {boss.health.CurrentShieldValue}");
                if (_host.IsHostRole) boss.health.CurrentShieldValue = Mathf.Min(boss.health.CurrentShieldValue, ShieldLeft);
            }
            if (_host.IsHostRole || _judgedShield || since < FollowSec) return;
            _judgedShield = true;
            int here = boss.health.CurrentShieldValue;
            if (here > 0 && here <= ShieldLeft) _host.Pass("shield-follows", $"{here} left");
            else _host.Fail("shield-follows", $"{here} here, the host took it down to {ShieldLeft}");
        }

        // A guest that left before the look at the shield would never take it.
        private bool ShieldJudged(FinalBoss? boss) => !_sawArmor || boss == null || !boss.chaosMode || Time.unscaledTime - _armorSeenAt > FollowSec + 1f;

        private void Orbs(float now)
        {
            if (!_orbs)
            {
                _orbs = true;
                _stood = new[] { (Vector2)GameController.playerScripts[0].transform.position, (Vector2)GameController.playerScripts[1].transform.position };
                ShotPlaceSync.Places = new System.Collections.Generic.List<Vector2>();
                BeginBarrage();
            }
            if (now < _nextMove) return;
            _nextMove = now + MoveSec;
            Vector2 aside = (int)(now / MoveSec) % 2 == 0 ? MoveUnits * Vector2.up : Vector2.zero;
            for (int slot = 0; slot < 2; slot++) HostPlaces.Put(GameController.playerScripts[slot], _stood![slot] + aside);
        }

        internal static string Bursts()
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var at in ShotPlaceSync.Places!) parts.Add($"{F(at.x)},{F(at.y)}");
            return string.Join("/", parts.ToArray());
        }

        private static string F(float v) => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>"" = all of the host's places ("x,y/x,y") are here too, and no other.</summary>
        internal static string CompareShots(string hosts)
        {
            var here = new System.Collections.Generic.List<Vector2>(ShotPlaceSync.Places!);
            if (hosts.Length == 0) return "none on the host";
            string[] there = hosts.Split('/');
            if (there.Length != here.Count) return $"{here.Count} here, {there.Length} on the host";
            foreach (string place in there)
            {
                string[] xy = place.Split(',');
                var at = new Vector2(float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture));
                int same = here.FindIndex(p => Vector2.Distance(p, at) < SamePlace);
                if (same < 0) return $"none here at ({place})";
                here.RemoveAt(same);
            }
            return "";
        }

        // Both as the game itself does it, in an order that it rolls: where one of his attacks is over and it picks the next. Sent off in the middle of a scythe attack, his copy
        // struck once more, 2 ms before the word of the balls was there, and the host's never did (boss-sync-last3 2026-12-30_07-32-00, second recording, 9.2 s). In the game no attack
        // cuts another short. Guard: NumberedWordsTests.AnAttackOfTheLastBossBeginsWhereTheGamePicksIt.
        private void Volley()
        {
            _volley = true;
            SendOffNext("FinalBossChaosBall", () =>
            {
                var own = GameController.playerScripts[0];
                Vector2 near = (Vector2)_boss!.transform.position + VolleyUnits * Vector2.down;
                HostPlaces.PutQuietly(own, near);
            }, began =>
            {
                if (began) _host.Pass("volley", $"boss at {(Vector2)_boss!.transform.position}, wizard at {(Vector2)GameController.playerScripts[0].transform.position}");
                else _host.Fail("volley", "the boss is in " + _boss!.fsm.currentStateName);
            });
        }

        // He does it by himself only in his last form, once his ultimate is ready.
        private void Summon()
        {
            _summoned = true;
            SendOffNext("FinalBossChaosSummon", () => { }, began =>
            {
                if (!began) _host.Fail("orbs-charge", "the boss is in " + _boss!.fsm.currentStateName);
            });
        }

        private static readonly System.Collections.Generic.Queue<Func<Boss, bool>> _next = new System.Collections.Generic.Queue<Func<Boss, bool>>();

        private void SendOffNext(string attack, Action before, Action<bool> after) => _next.Enqueue(boss =>
        {
            if (!ReferenceEquals(boss, _boss)) return false;
            before();
            AccessTools.Field(typeof(Boss.BossUltimateState), "queueUltimate").SetValue(boss.fsm.GetState(attack), true);
            boss.fsm.ChangeState(attack, true);
            WatchState();
            after(boss.fsm.currentStateName == attack);
            return true;
        });

        private static bool PicksNext(FinalBoss __instance)
        {
            if (_next.Count == 0 || !_next.Peek()(__instance)) return true;
            _next.Dequeue();
            return false;
        }

        private static void OrbCharges(LaserOrb ___parent) => _charging[___parent] = Time.time;

        private static void OrbFires(LaserOrb ___parent)
        {
            var netId = ___parent.GetComponent<EnemyNetId>();
            if (netId != null && _charging.TryGetValue(___parent, out float since) && !_charges.ContainsKey(netId.Id)) _charges[netId.Id] = Time.time - since;
        }

        private static string Charges()
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var one in _charges) parts.Add($"{one.Key}={F(one.Value)}");
            return parts.Count == 0 ? None : string.Join(",", parts.ToArray());
        }

        // An orb that fell on one screen only before it fired is no matter of this.
        private void CompareCharges(string hosts)
        {
            int slow = 0;
            string wrong = "";
            foreach (string one in hosts.Split(','))
            {
                string[] orb = one.Split('=');
                if (orb.Length != 2 || !_charges.TryGetValue(int.Parse(orb[0]), out float here)) continue;
                float there = float.Parse(orb[1], System.Globalization.CultureInfo.InvariantCulture);
                if (there >= SlowCharge) slow++;
                if (Mathf.Abs(there - here) > SameCharge) wrong = $"orb {orb[0]} fires after {F(here)} s, on the host after {F(there)} s";
            }
            if (wrong.Length == 0 && slow == 0) wrong = "no orb of his ultimate fired on both screens";
            if (wrong.Length == 0) _host.Pass("orbs-charge", $"{slow} orbs of his ultimate: {Charges()}");
            else _host.Fail("orbs-charge", $"{wrong} (host {hosts}; guest {Charges()})");
        }

        // ---- the guest leaves the fight and comes back ----

        private const string Counting = "orbs"; // the bursts from the barrage on that the host began for it

        private void TellGuest()
        {
            string note = $"{BossId()};{string.Join(",", _states.ToArray())};{_stage};{_boss!.health.CurrentHealthValue};{(_orbs ? Bursts() : "")};{(_orbs ? Counting : "")};{Charges()}";
            _noted = note.Split(';');
            _hostFight.Write(note);
        }

        private string HostSays(int part)
        {
            string[] parts = _hostFight.Read().Split(';');
            return part < parts.Length ? parts[part] : "";
        }

        // Host, with the boss still fighting.
        private bool HoldFight()
        {
            WatchState();
            if (_boss == null) { _host.Fail("back-in-fight", "the boss disappeared"); _host.Finish(); return false; }
            KeepWizardsHealthy();
            TellGuest();
            return true;
        }

        private void TickAlone(float now)
        {
            if (!HoldFight()) return;
            if (NetManager.PeerSlotCount > 0) { TimedOut(now, RejoinTimeoutSec, "back-in-fight", "the guest did not leave"); return; }
            if (_lastForm > 0 && Form != _lastForm)
            {
                if (now >= _nextRetry && _boss!.health.showDamageNumbers) // no intro is running
                {
                    _nextRetry = now + FormSec;
                    _boss.health.CurrentShieldValue = 0; // in play it takes every blow until it is gone: he cannot die behind it
                    _boss.fsm.ChangeState(DeadState, false);
                    WatchState(); // the room starts the next intro at once
                }
                TimedOut(now, RejoinTimeoutSec, "back-in-fight", $"the last boss stays in form {Form}");
                return;
            }
            if (_lastForm == 1 && (_lastState == BossForms.Shielding || !LastBossPuppet.HasBarrier((FinalBoss)_boss!)))
            {
                TimedOut(now, RejoinTimeoutSec, "back-in-fight", "the last boss did not call his shield");
                return;
            }
            _boss!.health.CurrentHealthValue = AwayHp;
            _stage = Away;
            EnterPhase(Phase.Serve, now);
        }

        private void TickServe(float now)
        {
            if (!HoldFight()) return;
            if (_lastForm == 2 && !_armorStaysOff && NetManager.PeerSlotCount > 0)
            {
                _boss!.AllowHurtState(true);
                _armorStaysOff = true;
            }
            // So the guest always comes back in the middle of one.
            if (_lastForm == 0 && NetManager.PeerSlotCount > 0 && _lastState != Barrage) BeginBarrage();
            if (_guestIsBack.Read().Length == 0) { TimedOut(now, RejoinTimeoutSec, "back-in-fight", "the guest did not come back"); return; }
            _rejoined = true;
            _armorStaysOff = false;
            CoverageProbe.Hit("W1L.boss.rejoin");
            _host.Pass("back-in-fight", "the guest is back");
            EnterPhase(Phase.Fight, now);
        }

        private void TickLeave(float now)
        {
            if (SceneManager.GetActiveScene().name == "TitleScreen" && !LoadingScreen.loading && HostSays(2) == Away)
            {
                _room = null;
                _boss = null;
                _armorBroke = 0;
                EnterPhase(Phase.Redial, now);
                return;
            }
            TimedOut(now, RejoinTimeoutSec, "back-in-fight", "no title screen, or the host is not alone");
        }

        private void TickRedial(float now)
        {
            if (NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (NetManager.OwnSlot >= 1 && NetManager.IsConnected) { EnterPhase(Phase.Back, now); return; }
            TimedOut(now, RejoinTimeoutSec, "back-in-fight", "not let back in");
        }

        private void TickBack(float now)
        {
            string missing = StillMissing();
            WatchFirstArmor();
            if (_boss != null && _boss.fsm != null && _boss.fsm.currentStateName == Barrage) _backInCast = true;
            if (missing.Length > 0) { TimedOut(now, SceneTimeoutSec, "back-in-fight", missing); return; }
            _host.Pass("back-in-fight", $"id {BossId()}, HP {_boss!.health.CurrentHealthValue}, music '{_music}'");
            if (_lastForm == 3)
            {
                var last = (FinalBoss)_boss;
                if (LastBossPuppet.LacksOutline(last, last.fsm.currentStateName)) _host.Fail("back-outline", "his armor is on, and he has no outline in " + last.fsm.currentStateName);
                else _host.Pass("back-outline", EnemyArmor.IsOff(last) ? "none, his armor is off" : "there, as his armor is on");
            }
            _host.None("no-intro", _intro.Length > 0 ? 1 : 0, _introLooks, "looks at the boss after the return showed his entrance or a dialog " + _intro);
            CoverageProbe.Hit("W1L.boss.rejoin");
            AccessTools.Field(typeof(BossRoomEventHandler), "playBossDialog").SetValue(_room, false); // its last words
            if (_lastForm == 0 && _backInCast) _host.Pass("back-in-cast", Barrage);
            else if (_lastForm == 0) _host.Fail("back-in-cast", "its boss is in " + _boss!.fsm!.currentStateName);
            _rejoined = true;
            _guestIsBack.Write("back");
            EnterPhase(Phase.Fight, now);
        }

        // "" = the fight is here as on the host.
        private string StillMissing()
        {
            if (SceneManager.GetActiveScene().name != BossScene || !WizardsPresent()) return "not in the boss room";
            if (_room == null) _room = SceneThings.One<BossRoomEventHandler>();
            _trigger = _room.GetComponent<Collider2D>();
            _boss = RoomBoss();
            if (GameUI.dialogManager.IsActive) _intro = "a dialog";
            if (_boss == null) return "no boss";
            _introLooks++;
            var netId = _boss.GetComponent<EnemyNetId>();
            bool follows = netId != null && netId.AppliedSeq >= 0;
            // The last boss stands in his room in that state from the start.
            if (_boss.fsm.currentStateName == "Intro" && (_lastForm == 0 || follows)) _intro = "the boss made its entrance";
            if (!follows) return "the boss does not follow the host yet";
            if (_trigger.enabled) return "the entrance would start the fight again";
            if (RoomFlag("useTriggerWall") &&
                !((GameObject)AccessTools.Field(typeof(BossRoomEventHandler), "triggerWall").GetValue(_room)).activeInHierarchy)
                return "no wall";
            if (!RoomFlag("bossSpawned")) return "the room has not begun its fight";
            int bosses = SceneThings.All<Boss>().Length;
            if (bosses != 1) return $"{bosses} bosses";
            if (HostSays(0) != netId!.Id.ToString()) return $"boss id {netId.Id}, on the host {HostSays(0)}";
            string look = _lastForm > 0 ? LastBossMissing() : "";
            if (look.Length > 0) return look;
            string hp = _boss.health.CurrentHealthValue.ToString();
            if (HostSays(3) != hp) return $"boss HP {hp}, on the host {HostSays(3)}";
            return Music() == _music ? "" : $"music '{Music()}', before '{_music}'";
        }

        private int Form => FormOf((FinalBoss)_boss!);

        // 0 = not yet, because an intro is running.
        internal static int FormOf(FinalBoss last) =>
            !last.health.showDamageNumbers ? 0 : last.chaosMode ? 1 : last.superMode ? 3 : 2;

        private string LastBossMissing()
        {
            if (Form != _lastForm) return $"form {Form}";
            float away = Vector2.Distance(OwnPosition(), _boss!.transform.position);
            if (away > ArenaSize) return $"the own wizard is {away:F0} away from the boss";
            if (Arena() != _arena || _arena.Length == 0) return $"arena '{Arena()}', before '{_arena}'";
            if (GameObject.Find("FinalBossStageObjects") != null) return "the throne room is still there";
            if (_lastForm == 1)
            {
                var last = (FinalBoss)_boss;
                if (last.health.CurrentShieldValue <= 0) return "he has no shield";
                if (!LastBossPuppet.HasBarrier(last)) return "no barrier around him";
                if (!((Collider2D)AccessTools.Field(typeof(FinalBoss), "shieldHurtBoxCollider").GetValue(last)).enabled) return "blows go through his barrier";
            }
            bool third = _lastForm == 3;
            if (((FinalBoss)_boss).superAuraObj.activeInHierarchy != third) return "his aura is wrong";
            foreach (var wizard in GameController.activePlayers)
                if (wizard.health.evadeStat.GetModIndex("SuperSura") >= 0 != third) return $"evasion of P{wizard.playerID} is wrong";
            return "";
        }

        internal static string Arena()
        {
            var parts = new System.Collections.Generic.List<string>();
            var arena = GameObject.Find("FinalBossArena");
            if (arena != null)
                foreach (Transform part in arena.transform)
                    if (part.gameObject.activeInHierarchy) parts.Add(part.name);
            return string.Join(",", parts.ToArray());
        }

        internal static string Music()
        {
            var source = AccessTools.Field(typeof(SoundManager), "currentBGM").GetValue(null) as AudioSource;
            return source != null && source.clip != null ? source.clip.name : "";
        }

        private int BossId() => _boss!.GetComponent<EnemyNetId>().Id;

        private void CompareWithHost(string told)
        {
            string[] parts = told.Split(';');
            if (parts[0] == BossId().ToString()) _host.Pass("same-boss", "id " + parts[0]);
            else _host.Fail("same-boss", $"id {BossId()}, on the host {parts[0]}");

            if (_lastForm == 0)
            {
                string wrong = ShotPlaceSync.Places == null ? "never heard that the host counts them" : CompareShots(parts[4]);
                if (wrong.Length == 0) _host.Pass("orbs", $"{ShotPlaceSync.Places!.Count} bursts at the same places");
                else _host.Fail("orbs", wrong);
                ShotPlaceSync.StopsOrb = -1;
                if (ShotPlaceSync.Stopped > 0) _host.Pass("orb-stopped", $"{ShotPlaceSync.Stopped} times");
                else _host.Fail("orb-stopped", "never");
            }

            if (_lastForm == 3) CompareCharges(parts[6]);

            // The host notes each new state as it begins (WatchState), but not the one that it brings about itself at the end.
            var known = new System.Collections.Generic.List<string>(parts[1].Split(',')) { DeadState };
            var foreign = _states.FindAll(s => !known.Contains(s));
            if (foreign.Count == 0) _host.Pass("same-states", "all of them were seen on the host");
            else _host.Fail("same-states", $"{string.Join(",", foreign.ToArray())} never seen on the host ({parts[1]})");
        }

        private void FinishFight(float now)
        {
            JudgeBar();
            string seen = string.Join(",", _states.ToArray());
            if (_lastForm > 0 && !_sawArmor) _host.Fail("armor-off", "never saw him call his first shield");
            if (_states.Count >= StatesWanted) _host.Pass("states", seen);
            else _host.Fail("states", $"only {seen}");
            if (_lastForm == 0 && _ringLooks < 2) _host.Fail("no-ring", $"nothing was tested: looked {_ringLooks} times after a barrage");
            else if (_lastForm == 0) _host.None("no-ring", _ringSeen > 0 ? 1 : 0, _ringLooks, $"looks after a barrage found orbs circling around the boss, at most {_ringSeen}");
            foreach (var one in Unbound()) _leftWithoutId.Add(one.GetInstanceID());
            _host.None("no-unbound", _leftWithoutId.Count, _leftWithoutId.Count + _idsSeen.Count, "enemies are without an id");
            EnterPhase(Phase.Death, now);
        }

        // Host. As if picked up.
        private static void GiveBossRelics()
        {
            for (int slot = 0; slot < 2; slot++)
                foreach (string id in new[] { DamageUpWithBossPerfect.staticID, GoldOnBossKillWithWeakness.staticID })
                    FoundRelic.Give(slot, id);
        }

        // Host: the last blow, just before he falls.
        private void StrikeHisWeakness()
        {
            var by = GameController.playerScripts[0];
            if (!Health.eleWheelDict.TryGetValue(_boss!.health.entityElement, out var weak)) { _host.Fail("weakness", $"nothing was tested: a boss of {_boss.health.entityElement} is weak to nothing"); return; }
            _boss.health.lastAttack = new AttackInfo { entity = by, gameObject = by.gameObject, skillCategory = by.skillCategory, skillID = "BossSync", damage = 1, elementType = weak };
        }

        // "" = as it has to be.
        private string BossRelicsWrong()
        {
            string wrong = "";
            for (int slot = 0; slot < 2; slot++)
            {
                float worth = RunNumbersSync.PerfectOf(slot)?.modValue ?? -1f;
                if (Mathf.Abs(worth - 0.1f) > 0.01f) wrong += $"P{slot}'s is worth {F(worth)}, not 0.10; ";
            }
            return wrong;
        }

        private static string StillUnpaid() => string.Join(" and ", System.Array.ConvertAll(System.Array.FindAll(new[] { 0, 1 },
            slot => GameController.playerScripts[slot].inventory.ContainsItem(GoldOnBossKillWithWeakness.staticID)), slot => "P" + slot));

        private bool JudgeBossRelics(float now)
        {
            if (_leftAt < 0f) _leftAt = now;
            string wrong = BossRelicsWrong(), unpaid = _lastForm == 0 ? StillUnpaid() : "";
            if ((wrong != "" || unpaid != "") && now - _leftAt < PaidSec) return false;
            if (wrong == "") _host.Pass("perfect", "10 % more damage for both wizards"); else _host.Fail("perfect", wrong);
            if (_lastForm > 0) return true; // the last boss is weak to nothing
            if (unpaid == "") _host.Pass("weakness", "it has paid both wizards and is gone"); else _host.Fail("weakness", unpaid + " still has the relic");
            return true;
        }

        private const float ShieldLookSec = 0.25f;
        private int _shieldLeft, _shieldLooks;
        private float _nextShieldLook;

        private void WatchLeftShield(float now)
        {
            if (_lastForm != 1 || now < _nextShieldLook || !(_boss is FinalBoss last) || last == null || FormOf(last) != 2) return;
            _nextShieldLook = now + ShieldLookSec;
            _shieldLooks++;
            if (SceneThings.All<ChaosBarrier>().Length > 0) _shieldLeft++;
        }

        private void TickDeath(float now)
        {
            if (_host.IsHostRole)
            {
                if (_givenAt < 0f)
                {
                    _givenAt = now;
                    GiveBossRelics();
                    for (int slot = 0; slot < _wizardHp.Length; slot++)
                        if (GameController.playerScripts[slot] is Player wizard && wizard != null) _wizardHp[slot] = (int)wizard.health.healthStat.ModifiedValue;
                }
                KeepWizardsHealthy();
                if (now - _givenAt < GivenSec) { WatchState(); return; }
            }
            // Beaten in the first form he goes on to the second.
            bool again = _lastForm == 1 && _deaths == 1 && now >= _nextRetry && _boss != null && _boss.health.showDamageNumbers;
            if (_host.IsHostRole && (!_killed || again))
            {
                _killed = true;
                _nextRetry = now + FormSec;
                if (_lastForm == 0) StrikeHisWeakness();
                WatchState(); // an attack that has begun since the last look
                _boss!.fsm.ChangeState(DeadState, false);
            }
            WatchState();
            WatchLeftShield(now);
            if (_boss == null && RoomFlag("bossDefeated") && RoomFlag("bossDespawned"))
            {
                // It leaves in the frame after him.
                bool stays = SceneThings.All<EnemyHealthBar>().Length > 0;
                if (_barStaysAt < 0f) _barStaysAt = now;
                if (stays && now - _barStaysAt < BarLateSec) return;
                if (!JudgeBossRelics(now)) return;
                if (stays) _host.Fail("bar-gone", "a health bar is still there");
                else if (_barFault.Length > 0) _host.Fail("bar-gone", "in his next form: " + _barFault);
                else _host.Pass("bar-gone", "no health bar is left");
                if (_lastForm == 1) _host.None("shield-gone", _shieldLeft, _shieldLooks, "looks at his second form found a barrier of the first");
                int falls = _lastForm == 1 ? 2 : _host.IsHostRole && _lastForm > 0 ? _lastForm : 1;
                if (_deaths == falls) _host.Pass("boss-died", $"entered Dead {falls} time(s)");
                else _host.Fail("boss-died", $"entered Dead {_deaths} times, not {falls}");
                CoverageProbe.Hit("W1L.boss.died");
                CoverageProbe.Hit("W1L.boss.left");
                _host.Pass("boss-left", "the boss is gone and its room moved on");
                _host.Finish();
                return;
            }
            TimedOut(now, DeathTimeoutSec, "boss-left",
                $"boss gone={_boss == null}, defeated={RoomFlag("bossDefeated")}, despawned={RoomFlag("bossDespawned")}, deaths={_deaths}");
        }
    }
}
#endif

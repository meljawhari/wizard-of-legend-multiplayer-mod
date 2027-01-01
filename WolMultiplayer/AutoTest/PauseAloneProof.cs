#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // pause-alone: the only guest drops out four times and comes back each time: in the hub, in co-op and with the versus flag on, each time with the
    // host in its pause menu and then without. The guest has its own menu open as it drops.
    // pause-alone-floor: the same with the host in its menu on a floor whose guardian is beaten, and in a boss room that is won meanwhile.
    //   coop-stands-alone, versus-stands-alone       the host is in its menu, and nobody is connected any more: its world stands
    //   coop-return-stands, versus-return-stands     the guest is back, without a menu: the world stands on both screens, the host's and its own
    //   coop-, versus-, floor-return-at-once         from its first picture on: the game's clock has not moved since the loading screen was gone
    //   coop-runs-on-close, versus-runs-on-close     the host closes its menu: the world runs at once on both screens
    //   coop-runs-alone, versus-runs-alone           only the guest was in its menu: the host's world runs on without it
    //   coop-return-runs, versus-return-runs         and runs on both screens with the guest back
    //   coop-plays-1, -2, versus-plays-1, -2         after each return the guest's wizard walks on the host's screen
    // Without the fix, PauseRule.Stands with "return everyone && !versus && !_waitsForNews && !_alone": the first two of each kind fail.
    //   floor-stands-alone, floor-return-stands, floor-runs-on-close, floor-plays-1   the same on a floor, where wizards come in a light that needs a clock
    //   floor-return-traps       the traps are in the host's phase while the world still stands. Without SendToSlot in TrapClockSync.OnPeerJoined the guest hears of it as the pause ends
    //   floor-traps-strike       (host) one trap of ice, fire and gas each strikes as its world stands; the blow of the wind is over
    //   floor-return-HazardIce, -HazardAir, -HazardFire, -HazardEarth   and it does so too for who comes back: the trap itself, not its clock; the storm with as many blows left. Without the line
    //                            HasBegun = true in TrapsUnderWay.IsBuilt all but the wind fail; without the prefix on HazardIce the storm has run out behind the loading screen or is too long
    //   floor-return-warning     one more ice trap is in the middle of its warning as the host's world stands: for who comes back as much of the circle is drawn. Without DrawnUpTo in
    //                            TrapsUnderWay.Tick it is as far as it came behind the loading screen
    //   floor-return-chests      the host drops a chest before. Who comes back finds every chest on the floor, none still falling. Without the loop in ChestsAtRest.Lies it hangs in the air until
    //                            the pause ends, and glitters then on one screen only
    //   floor-exit-opens         the host calls the guardian and it falls before the guest drops out
    //   floor-return-exit        the way out and the guardian's chest are there while the world still stands. Without the prefix on ExitRoomEventHandler.Update (ExitsAtRest) they come with the pause's end
    //   floor-return-settled     nothing on the floor that is in the middle of an animation that comes once looks otherwise than on the host's screen. Without the patch on SpawnPortal.Spawn (ExitsAtRest)
    //                            the swirl of the portals hangs in the air until the pause ends
    //   floor-altar-gone, floor-return-altar   the guardian's altar broke as it was called, on the host's screen and for who comes back. Without the lines with altar in SurvivalRoomSync it stands
    //                            there still, and breaks once more with its noise as the pause ends
    //   floor-in-the-middle      (host) as its world stands, a closed mimic is in the middle of its shake and the host's wizard glows, because its health comes back by itself
    //   floor-return-mimic, floor-return-glow   who comes back sees both. Without the two lines TellOfRunning in RunRestore.OnTaken the mimic lies still and nobody glows
    //   floor-glow-ends          and the glow goes out here too as the wizard is full
    //   boss-exit-opens, boss-return-exit   the same in a boss room, which the host has won alone meanwhile. Without the postfix on ActivateExitPortal's steps it fails
    // Without the fix, PauseSync with "HostHolds && Time.unscaledTime - (the own wizard's first second)": return-at-once fails with 1 s, and the comparison
    // has the size of every body and the door of the relic chest on one screen only.
    // With others still there the old rule holds: pause-sync-3p, no-pause-after-drop and versus-never-pauses.
    [Scenario("pause-alone")]
    [Scenario("pause-alone-floor", 1)]
    internal sealed class PauseAloneProof : IAutoTestScenario
    {
        private const byte GraceSetting = 8;
        private const int Grace = 120;
        private const float LimitSec = 60f, DropSec = 20f, WatchSec = 3f, SettleSec = 2f, WalkSec = 1.5f, LeastWalk = 1f;
        private const float RepeatPressSec = 1f, DialSec = 5f;
        private const int MenuHeldFrames = 5;
        private const string Floor = "Ice", BossRoom = "IceBossLevel";
        private const float OpenSec = 60f, TrapSec = 10f, StrikesSec = 0.4f, CallSec = 25f, WaveSec = 20f, BlowEverySec = 0.5f, GuardReach = 16f;
        private static readonly HarmonyLib.AccessTools.FieldRef<LoadingScreen, Canvas> Curtain = HarmonyLib.AccessTools.FieldRefAccess<LoadingScreen, Canvas>("canvas");

        private readonly IScenarioHost _host;
        private readonly bool _isHost, _onFloor;
        private readonly F4HostBootstrapper _bootstrap;
        private readonly StageFile _orders = new StageFile("pause-alone-host"), _answers = new StageFile("pause-alone-guest"), _phases = new StageFile("pause-alone-traps"),
            _pictures = new StageFile("pause-alone-pictures"), _strikes = new StageFile("pause-alone-strikes"), _shakes = new StageFile("pause-alone-shakes");
        private bool _makesTraps; // guest: as it comes back to the floor
        private readonly StepScript _script;
        private bool _hosted = true, _done, _covered = true;
        private string _place = ScenarioGates.HubScene;
        private float _shownAt = -1f; // the game's time as the loading screen was gone
        private int _menuFrames, _tapFrames, _graceBefore;
        private Vector2? _goal; // where the own wizard walks to
        private float _walkUntil, _nextPress, _nextDial;
        private Vector2 _way;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public PauseAloneProof(IScenarioHost host, int onFloor)
        {
            _host = host;
            _onFloor = onFloor == 1;
            _isHost = host.IsHostRole;
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            if (_isHost)
            {
                _orders.Clear();
                _answers.Clear();
                _phases.Clear();
                _pictures.Clear();
                _strikes.Clear();
                _shakes.Clear();
                _graceBefore = Settings.GetInt(GraceSetting);
                Settings.Set(GraceSetting, Grace);
            }
            InputCapture.SetScriptedProvider(Script);
            _script = new StepScript(_isHost ? HostPlays() : GuestPlays());
        }

        private static Player? Wizard(int slot) => GameController.playerScripts != null ? GameController.playerScripts[slot] : null;
        private static string Scene => SceneManager.GetActiveScene().name;
        private bool BothHere => Scene == _place && !LoadingScreen.loading && Wizard(0) != null && Wizard(1) != null;
        private static bool OwnMenu => GameUI.pauseMenu != null && GameUI.pauseMenu.paused;
        private static bool Stands => PauseSync.WorldPaused && Time.timeScale == 0f;
        private static bool Runs => !PauseSync.WorldPaused && Time.timeScale == 1f && Mathf.Abs(Time.fixedDeltaTime - 0.01f) < 0.0001f;
        private static string Now => $"worldPaused={PauseSync.WorldPaused} timeScale={Time.timeScale} menus={PauseSync.IsMenuOpen(0)}/{PauseSync.IsMenuOpen(1)} others={NetManager.PeerSlotCount}";

        private InputState Script()
        {
            var state = new InputState();
            if (_menuFrames > 0)
            {
                if (_menuFrames == MenuHeldFrames) state.PressedButtons.Add("Menu");
                if (--_menuFrames == 0) state.ReleasedButtons.Add("Menu");
                else state.HeldButtons.Add("Menu");
            }
            if (Time.unscaledTime < _walkUntil) state.MoveVector = _way;
            if (_goal != null && Wizard(NetManager.OwnSlot) is Player own)
            {
                Vector2 left = _goal.Value - (Vector2)own.transform.position;
                if (left.magnitude > 0.3f) state.MoveVector = left.normalized;
            }
            if (_tapFrames > 0)
            {
                if (_tapFrames == MenuHeldFrames) state.PressedButtons.Add("Interact");
                if (--_tapFrames == 0) state.ReleasedButtons.Add("Interact");
                else state.HeldButtons.Add("Interact");
            }
            return state;
        }

        public void Tick(float now)
        {
            if (_done) return;
            if (NetManager.State == ConnectionState.Idle && _hosted && _isHost) F4Mesh.StartOurRole(true);
            _hosted = false;
            LookAtTheCurtain();
            if (_place != ScenarioGates.HubScene) // nothing there may end the test
                foreach (var wizard in GameController.activePlayers)
                    if (wizard != null && wizard.health != null) wizard.health.invulnerable = true;
            try
            {
                if (_script.Run(now)) Finish();
            }
            catch (StepScript.Failed vain)
            {
                _host.FailForAll("goes-on", $"{vain.Message}; {Now}{(_place == Floor ? "; " + GuardianNow() : "")}");
                Finish();
            }
        }

        private void LookAtTheCurtain()
        {
            var screen = LoadingScreen.Instance;
            bool covered = Scene != _place || screen == null || Curtain(screen).enabled;
            if (_covered && !covered) _shownAt = Time.time;
            _covered = covered;
        }

        private void Finish()
        {
            _done = true;
            if (_isHost) Settings.Set(GraceSetting, _graceBefore);
            _host.Finish();
        }

        private void Check(string name, bool good, string what)
        {
            if (good) _host.Pass(name, what);
            else _host.Fail(name, what);
        }

        // -- Both ----------------------------------------------------------------------------------------

        private static string Traps => string.Join(",", System.Array.ConvertAll(TrapClockSync.Phases(), phase => phase.ToString()));

        // One trap of each kind that strikes in its own way, all by the clock of three phases (1 s of warning, 2 s of striking, 2 s of rest), away from everybody.
        private static readonly string[] TrapKinds = { "HazardIce", "HazardAir", "HazardFire", "HazardEarth" };
        private readonly List<Hazard> _traps = new List<Hazard>();

        // One more of ice by the other clock (0.75 s of warning), there only while the host's world stands: it is in the middle of its warning then.
        private const int WarnClock = 1;
        private const float WarnsForSec = 0.4f, WarnSec = 0.75f, DrawnOff = 0.1f;
        private HazardIce? _warns;
        private bool _makesWarning; // guest: with the other traps, as it comes back

        private void MakeWarningTrap()
        {
            _warns = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Hazard/HazardIce.prefab"), new Vector3(0f, 630f, 0f), Quaternion.identity)).GetComponent<HazardIce>();
            _warns.activationType = Hazard.ActivationType.Timer; // before its Start
            _warns.timerType = Hazard.TimerType.GlobalAlt;
            HarmonyLib.AccessTools.Field(typeof(Hazard), "isGlobalAltPrimary").SetValue(_warns, true);
        }

        private void TakeWarningTrap()
        {
            if (_warns != null) UnityEngine.Object.Destroy(_warns.gameObject);
            _warns = null;
        }

        // Host, while its world stands.
        private void ClockWarns()
        {
            HarmonyLib.AccessTools.Field(typeof(Hazard), "globalAltPri").SetValue(null, Hazard.ActivationState.Windup);
            HarmonyLib.AccessTools.Field(typeof(Hazard), "globalAltSec").SetValue(null, Hazard.ActivationState.Deactivated);
            HarmonyLib.AccessTools.Field(typeof(Hazard), "globalAltCounter").SetValue(null, 1); // striking is next
            HarmonyLib.AccessTools.Field(typeof(Hazard), "globalAltStopwatchID").SetValue(null, ChaosStopwatch.Begin(WarnSec - WarnsForSec, false, 0f, 0, 0));
            TrapsUnderWay.Begins(_warns!);
            var traps = SceneThings.All<Hazard>();
            TrapsUnderWay.StandsAt(WarnClock, Hazard.ActivationState.Windup, WarnsForSec, traps);
            TrapsUnderWay.StandsAt(WarnClock + 1, Hazard.ActivationState.Deactivated, WarnsForSec, traps); // the other half of that clock
        }

        private void MakeTraps()
        {
            _traps.Clear();
            for (int i = 0; i < TrapKinds.Length; i++)
            {
                var trap = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Hazard/" + TrapKinds[i] + ".prefab"), new Vector3(20f * i, 600f, 0f), Quaternion.identity))
                    .GetComponent<Hazard>();
                trap.activationType = Hazard.ActivationType.Timer; // before its Start
                trap.timerType = Hazard.TimerType.Global;
                _traps.Add(trap);
            }
        }

        private static readonly System.Reflection.FieldInfo StormOf = HarmonyLib.AccessTools.Field(typeof(HazardIce), "currentBL"), HitsOf = HarmonyLib.AccessTools.Field(typeof(Blizzard), "hitCDStopwatchID"),
            TornadoOf = HarmonyLib.AccessTools.Field(typeof(HazardAir), "currentTO"), FireOf = HarmonyLib.AccessTools.Field(typeof(HazardFire), "activatedEmitter"),
            GasOf = HarmonyLib.AccessTools.Field(typeof(HazardEarth), "poisonCircle");

        // What each does, seen at the thing itself: the blows left of the storm, whether there is a tornado, fire, gas.
        private string[] Striking()
        {
            var seen = new string[TrapKinds.Length];
            for (int i = 0; i < seen.Length; i++)
            {
                var trap = i < _traps.Count ? _traps[i] : null;
                if (trap == null) seen[i] = "no trap";
                else if (trap is HazardIce)
                {
                    var storm = (Blizzard?)StormOf.GetValue(trap);
                    seen[i] = storm == null ? "-1" : ChaosStopwatch.GetRemainingIntervals((int)HitsOf.GetValue(storm)).ToString();
                }
                else if (trap is HazardAir) seen[i] = (Tornado?)TornadoOf.GetValue(trap) != null ? "tornado" : "none";
                else if (trap is HazardFire) seen[i] = ((ParticleSystem)FireOf.GetValue(trap)).isPlaying ? "burns" : "none";
                else seen[i] = (PoisonCircle?)GasOf.GetValue(trap) is { } gas && gas != null && gas.gameObject.activeInHierarchy ? "gas" : "none";
            }
            return seen;
        }

        // -- What lasts and is told as it begins: the shake of a closed mimic, the glow of a wizard whose health comes back by itself.
        private const float ShakeAt = 0.4f, ShakeOff = 0.05f, RegenDelaySec = 0.1f, LeftOfHealth = 0.3f;
        private const string MimicPicture = "Shake";
        private static readonly Vector3 MimicPlace = new Vector3(100f, 600f, 0f); // beside the traps, away from everybody

        private static void Regenerate(Player wizard, bool on)
        {
            HarmonyLib.AccessTools.Field(typeof(Player), "regenDelay").SetValue(wizard, RegenDelaySec);
            HarmonyLib.AccessTools.Field(typeof(Player), "regenCompleted").SetValue(wizard, false);
            wizard.health.healthStat.CurrentValue = wizard.health.healthStat.ModifiedValue * (on ? LeftOfHealth : 1f);
            if (on) HarmonyLib.AccessTools.Field(typeof(Player), "regenEnabled").SetValue(wizard, true);
        }

        // By number, how much of its shake is over; -1: it does not shake.
        private static Dictionary<int, float> Shaking()
        {
            var found = new Dictionary<int, float>();
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (!(pair.Value is MimicEnemy mimic) || mimic == null || mimic.anim == null) continue;
                var picture = mimic.anim.GetCurrentAnimatorStateInfo(0);
                found[pair.Key] = picture.IsName(MimicPicture) ? picture.normalizedTime : -1f;
            }
            return found;
        }

        private static byte OwnClock => TrapClockSync.Phases()[0];

        private IEnumerator Menu(bool open) => StepScript.Must(LimitSec, open ? "the own menu open" : "the own menu closed", () =>
        {
            if (OwnMenu == open && _menuFrames == 0) return true;
            if (_menuFrames == 0 && Time.unscaledTime >= _nextPress)
            {
                _nextPress = Time.unscaledTime + RepeatPressSec;
                _menuFrames = MenuHeldFrames;
            }
            return false;
        });

        private IEnumerator Watch(string name, bool stands)
        {
            float real = Time.unscaledTime, game = Time.time;
            bool always = true;
            while (Time.unscaledTime - real < WatchSec)
            {
                always &= stands ? Stands : Runs;
                yield return null;
            }
            real = Time.unscaledTime - real;
            game = Time.time - game;
            Check(name, always && (stands ? game < 0.05f : game > real * 0.7f), $"{game:F2} s of the game in {real:F1} s; {Now}");
        }

        private IEnumerator Order(string order)
        {
            _orders.Write(order);
            yield return StepScript.Must(LimitSec, "the guest's answer to " + order, () => _answers.Read() == order);
        }

        // -- Host ----------------------------------------------------------------------------------------

        private IEnumerator HostPlays()
        {
            yield return StepScript.Must(2f * LimitSec, "the guest", () => F4Mesh.Joined(true, 1));
            yield return StepScript.Must(2f * LimitSec, "both in the hub", () =>
                _bootstrap.Pump(Time.unscaledTime) == F4HostBootstrapper.Status.Failed ? throw new StepScript.Failed("the hub") : BothHere);
            yield return SettleSec;
            if (_onFloor) yield return OnFloors();
            else
                foreach (bool versus in new[] { false, true })
                {
                    string mode = versus ? "versus" : "coop";
                    GameController.TogglePvpMode(versus);
                    for (int time = 1; time <= 2; time++) yield return Round(mode, time);
                }
            GameController.TogglePvpMode(false);
            yield return Order("end");
        }

        private IEnumerator OnFloors()
        {
            yield return Order("floor");
            _place = Floor;
            GameController.LoadLevel(Floor);
            yield return StepScript.Must(2f * LimitSec, "both on the floor", () => BothHere);
            yield return Order("there");
            yield return Order("traps");
            MakeTraps();
            yield return BeatTheGuardian();
            yield return DropChest();
            Enemy.Spawn("MimicEnemyLarge", MimicPlace, Level.levelContainer, false, true, false, true, false);
            yield return Round("floor", 1);
            yield return BossRound();
        }

        private static bool HasExit => SceneThings.All<ExitPortal>().Any();

        // Every condition between the call and the first enemy, each with its state, so that a run without a guardian says itself where it stopped.
        private static string GuardianNow()
        {
            var circle = MiniBossActivationCircle.currentMiniBossActivationCircle;
            if (circle == null) return "no circle";
            string text = $"circle at {(Vector2)circle.transform.position} called={SurvivalRoomSync.Called(circle)}";
            var inIt = (Player)HarmonyLib.AccessTools.Field(typeof(MiniBossActivationCircle), "player").GetValue(circle);
            text += $" in it={(inIt == null ? "nobody" : inIt.playerID.ToString())}";
            for (int slot = 0; slot < 2; slot++)
            {
                Player? wizard = Wizard(slot);
                text += wizard == null ? $" s{slot}=none" : $" s{slot}=({wizard.fsm?.currentStateName}, {(Vector2)wizard.transform.position}, feet {Feet(wizard)})";
            }
            var handler = SceneThings.One<ExitRoomEventHandler>();
            var room = handler == null ? null : (SurvivalRoom)HarmonyLib.AccessTools.Field(typeof(ExitRoomEventHandler), "currentSRoom").GetValue(handler);
            if (room == null) return text + (handler == null ? " no handler" : " no room made");
            var box = room.GetComponent<BoxCollider2D>();
            text += $" room active={room.gameObject.activeInHierarchy} triggered={room.triggered} cleared={room.roomCleared} box={(box == null ? "none" : $"on={box.enabled} {(Vector2)box.bounds.min} to {(Vector2)box.bounds.max}")}";
            var makers = room.GetComponentsInChildren<EnemyFactory>(true);
            return text + $" factories={makers.Length} spawning={makers.Count(maker => maker.spawning)} exit={HasExit} floor played={Level.EnemyDefeatedPercentage:F2}";
        }

        // What the room asks for by name: the part of the wizard that touches the floor.
        private static string Feet(Player wizard)
        {
            var feet = wizard.GetComponentsInChildren<Collider2D>(true).FirstOrDefault(part => part.name == "AllyFloorContact" || part.name == "IgnoreFloorContact");
            return feet == null ? "none" : $"{feet.name} on={feet.enabled && feet.gameObject.activeInHierarchy} {(Vector2)feet.bounds.min} to {(Vector2)feet.bounds.max}";
        }

        private IEnumerator BeatTheGuardian()
        {
            var circle = MiniBossActivationCircle.currentMiniBossActivationCircle;
            if (circle == null) throw new StepScript.Failed("the guardian's circle: this floor has none");
            Vector2 middle = circle.transform.position;
            for (int slot = 0; slot < 2; slot++) HostPlaces.Put(Wizard(slot)!, middle + new Vector2(slot == 0 ? -2f : -4f, -3.5f)); // the ways to the shops open above the middle
            yield return SettleSec;
            // As a player does it, and StepRun.Guardian for the playthroughs: into the circle, and Interact. The wave comes as somebody touches the room that this makes; its lower edge
            // is 3 units below the circle. A wizard at 3.5 below who only walked to and fro never touched it (2026-12-30_12-47-44 and 13-27-02).
            var before = new HashSet<int>(EnemyStateSync.SnapshotIds().Select(pair => pair.Key));
            bool stood = AltarStands;
            float next = 0f, from = -1f;
            bool carried = false;
            yield return StepScript.Must(CallSec, "the call of the guardian", () =>
            {
                if (SurvivalRoomSync.Called(circle)) return true;
                var help = WalkPlan.Next(true, true, Vector2.Distance(Wizard(0)!.transform.position, middle), from < 0f ? -1f : Time.unscaledTime - from, carried, out bool walks);
                if (from < 0f) from = Time.unscaledTime;
                if (help == WalkPlan.Help.PutNear) HostPlaces.Put(Wizard(0)!, middle + Vector2.down * WalkPlan.WalkUnits);
                if (help == WalkPlan.Help.PutThere)
                {
                    carried = true;
                    HostPlaces.Put(Wizard(0)!, middle);
                }
                _goal = walks ? middle : (Vector2?)null;
                if (walks && Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    _tapFrames = MenuHeldFrames;
                }
                return false;
            });
            _goal = middle; // inside the room, whatever pushes it
            yield return StepScript.Must(WaveSec, "the guardian", () => EnemyStateSync.SnapshotIds().Any(pair => !before.Contains(pair.Key)));
            next = 0f;
            yield return StepScript.Must(OpenSec, "the exit after the guardian", () =>
            {
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + BlowEverySec;
                    foreach (var pair in EnemyStateSync.SnapshotIds())
                        if (pair.Value != null && pair.Value.gameObject.activeInHierarchy && pair.Value.health != null && pair.Value.health.CurrentHealthValue > 0
                            && Vector2.Distance(pair.Value.transform.position, middle) < GuardReach)
                            pair.Value.health.TakeDamage(new AttackInfo { skillID = "PauseAlone", damage = 9999, showDamageEffect = false });
                }
                return HasExit;
            });
            _goal = null;
            for (int slot = 0; slot < 2; slot++) HostPlaces.Put(Wizard(slot)!, middle + new Vector2(slot == 0 ? -2f : -4f, -3.5f)); // out of the exit, which stands where the circle was
            Check("floor-exit-opens", true, $"the exit at {middle}");
            Check("floor-altar-gone", stood && AltarBroke, $"on the host's screen; it stood before the call: {stood}");
            yield return SettleSec;
        }

        // The boss counts as beaten once the guest is gone: no duel, and the exit opens for the host alone. Then it goes into its menu.
        private IEnumerator BossRound()
        {
            yield return Order("bossroom");
            _place = BossRoom;
            GameController.LoadLevel(BossRoom);
            yield return StepScript.Must(2f * LimitSec, "both in the boss room", () => BothHere);
            yield return Order("there-boss");
            yield return SettleSec;
            _orders.Write("drop-boss1");
            yield return StepScript.Must(LimitSec, "the guest gone", () => NetManager.PeerSlotCount == 0);
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null) throw new StepScript.Failed("the boss room's own script");
            foreach (string flag in new[] { "bossSpawned", "bossDefeated", "bossDespawned" })
                HarmonyLib.AccessTools.Field(typeof(BossRoomEventHandler), flag).SetValue(room, true);
            yield return StepScript.Must(OpenSec, "the exit of the boss room", () => HasExit);
            Check("boss-exit-opens", true, "on the host, alone");
            yield return SettleSec;
            yield return Menu(true);
            yield return SettleSec;
            yield return Order("back-boss1");
            yield return Watch("boss-return-stands", true);
            yield return Order("look-boss1");
            yield return Menu(false);
        }

        // Things of the level in an animation that comes once, each with its look: what a player sees of it. With onlyOpen: those which are still in the middle of it, as somebody who joins has just
        // built them and the pause holds. By the look, not by the animation: a barrel's and an enemy's rest is an animation of that kind too (2026-12-30_13-45-51: 21 of them, none broken, and
        // no portal but the game's own pair). Not wizards, nor the screens' own signs, nor enemies: one that floats is at another height of its idle picture (2026-12-30_14-40-02), and the comparison
        // judges their pictures.
        private static List<string> Looks(bool onlyOpen)
        {
            var found = new List<string>();
            foreach (var picture in UnityEngine.Object.FindObjectsOfType<Animator>())
            {
                if (!picture.isActiveAndEnabled || picture.runtimeAnimatorController == null || onlyOpen && picture.speed == 0f) continue;
                if (picture.transform is RectTransform || picture.GetComponentInParent<Player>() != null || picture.GetComponentInParent<Enemy>() != null) continue;
                var state = picture.GetCurrentAnimatorStateInfo(0);
                if (onlyOpen && (state.loop || state.normalizedTime >= 1f || state.speed == 0f)) continue;
                Vector2 at = picture.transform.position;
                string look = "";
                foreach (var part in picture.GetComponentsInChildren<SpriteRenderer>())
                {
                    if (!part.enabled || part.sprite == null || Mathf.RoundToInt(part.color.a * 100f) == 0) continue;
                    Vector2 off = (Vector2)part.transform.position - at, size = part.transform.lossyScale;
                    look += $" {part.sprite.name} {off.x:F1},{off.y:F1} x{size.x:F1},{size.y:F1} a{part.color.a:F1}";
                }
                found.Add($"{picture.transform.root.name}/{picture.name}@{Mathf.RoundToInt(at.x)},{Mathf.RoundToInt(at.y)}:{(look == "" ? " nothing to see" : look)}");
            }
            return found;
        }

        private static bool AltarStands
        {
            get
            {
                var altar = MiniBossAltar.currentMiniBossAltar;
                return altar != null && altar.gameObject.activeInHierarchy;
            }
        }

        // It was there and is out of sight, and not: this floor never had one.
        private static bool AltarBroke => MiniBossAltar.currentMiniBossAltar != null && !AltarStands;

        // As one that an enemy leaves behind. A plain one: a mimic would fight.
        private static IEnumerator DropChest()
        {
            var chances = ChestSyncPatch.SetChances(0f, 0f, 0f);
            Vector2 at = (Vector2)Wizard(0)!.transform.position + 2f * Vector2.up;
            ChestSyncPatch.HostDropped(at);
            UnityEngine.Object.Instantiate(TreasureChest.Prefab, at, Quaternion.identity);
            yield return SettleSec;
            ChestSyncPatch.SetChances(chances[0], chances[1], chances[2]);
        }

        // The picture of each chest: how high it is over its place, and whether it is still in its first animation.
        private static string FallingChests(out int count)
        {
            string falling = "";
            count = 0;
            foreach (var chest in SceneThings.All<TreasureChest>())
            {
                if (chest.destroyed || chest.anim == null) continue;
                count++;
                var picture = chest.anim.GetCurrentAnimatorStateInfo(0);
                if (picture.IsName("Spawning" + chest.chestType) && picture.normalizedTime < 1f)
                    falling += $" {chest.transform.position} at {picture.normalizedTime:F2} of its fall, {chest.spriteRenderer.transform.position.y - chest.transform.position.y:F2} above;";
            }
            return falling;
        }

        private IEnumerator Round(string mode, int time)
        {
            bool paused = time == 1;
            yield return Menu(paused);
            yield return SettleSec;
            if (_place == Floor && paused)
            {
                // The world stands as the guest opens its menu too, a moment after this word: in the middle of the two seconds in which they strike.
                yield return StepScript.Must(TrapSec, "the traps at rest", () => OwnClock == 0);
                Regenerate(Wizard(0)!, true); // it begins while both are there, and still runs as the world stands
                yield return StepScript.Must(TrapSec, "the traps striking", () => OwnClock == 2);
                yield return StrikesSec;
            }
            _orders.Write("drop-" + mode + time);
            yield return StepScript.Must(LimitSec, "the guest gone", () => NetManager.PeerSlotCount == 0);
            yield return null; // the mod decides in the frame in which it hears of it
            yield return Watch(mode + (paused ? "-stands-alone" : "-runs-alone"), paused);
            if (_place == Floor && paused)
            {
                MakeWarningTrap();
                yield return null; // its Start
                ClockWarns();
            }
            _phases.Write(Traps);
            if (_place == Floor && paused)
            {
                var strike = Striking();
                _strikes.Write(string.Join(",", strike));
                Check("floor-traps-strike", OwnClock == 2 && int.TryParse(strike[0], out int blows) && blows > 0 && strike[2] == "burns" && strike[3] == "gas", $"on the host as its world stands: {string.Join(", ", strike)}; {Now}");
            }
            if (_place == Floor && paused)
            {
                // Its own shake would seldom be under way just now.
                foreach (var pair in EnemyStateSync.SnapshotIds())
                    if (pair.Value is MimicEnemy mimic && mimic != null && mimic.fsm?.currentState is MimicEnemy.MimicIdleState)
                    {
                        mimic.anim.Play(MimicPicture, -1, ShakeAt);
                        mimic.anim.Update(0f);
                    }
                var shaking = Shaking().Where(pair => pair.Value >= 0f).Select(pair => pair.Key.ToString()).ToArray();
                _shakes.Write(string.Join(",", shaking));
                Check("floor-in-the-middle", shaking.Length > 0 && HealthReturns.IsGlowing(Wizard(0)!), $"{shaking.Length} mimics shake, the wizard glows: {HealthReturns.IsGlowing(Wizard(0)!)}; {Now}");
            }
            _pictures.Write(string.Join("\n", Looks(false).ToArray()));
            yield return Order("back-" + mode + time);
            yield return Watch(mode + (paused ? "-return-stands" : "-return-runs"), paused);
            yield return Order("look-" + mode + time);
            if (paused)
            {
                TakeWarningTrap();
                _orders.Write("close-" + mode + time);
                yield return Menu(false);
                yield return 1f;
                yield return Watch(mode + "-runs-on-close", false);
                if (_place == Floor)
                {
                    Regenerate(Wizard(0)!, false);
                    yield return SettleSec;
                    HarmonyLib.AccessTools.Field(typeof(Player), "regenEnabled").SetValue(Wizard(0), false);
                    yield return Order("glow-" + mode);
                }
            }
            Vector2 from = Wizard(1)!.transform.position;
            _orders.Write("walk-" + mode + time);
            yield return WatchSec + SettleSec;
            float walked = Vector2.Distance(from, Wizard(1)!.transform.position);
            Check(mode + "-plays-" + time, walked > LeastWalk, $"the guest's wizard went {walked:F1} units on the host's screen; {Now}");
        }

        // -- Guest ---------------------------------------------------------------------------------------

        private IEnumerator GuestPlays()
        {
            yield return Come();
            string done = "";
            while (done != "end")
            {
                string order = _orders.Read();
                if (order == done || order == "") { yield return null; continue; }
                done = order;
                string[] parts = order.Split('-');
                string mode = parts.Length > 1 ? parts[1].TrimEnd('1', '2') : "";
                bool paused = order.EndsWith("1");
                if (parts[0] == "drop")
                {
                    yield return StepScript.Must(LimitSec, "the host's mode", () => GameController.pvp == (mode == "versus"));
                    yield return Menu(true);
                    yield return 1f;
                    _host.Note("dropped", F4HardDrop.Execute());
                    PumpStages.EndSessionToTitle("Test: dropped");
                }
                else if (parts[0] == "back")
                {
                    _shownAt = -1f;
                    _covered = true;
                    if (_place == Floor)
                    {
                        TrapClockSync.Forget();
                        _makesTraps = true;
                        _makesWarning = paused;
                    }
                    yield return Come();
                    yield return SettleSec;
                    if (_place != ScenarioGates.HubScene)
                        Check(mode + "-return-exit", Stands && HasExit && SceneThings.All<TreasureChest>().Any(), $"exit {HasExit}, chests {SceneThings.All<TreasureChest>().Count()}; {Now}");
                    if (_place == Floor) Check(mode + "-return-traps", Stands && Traps == _phases.Read(), $"the phases of the traps are {Traps}, the host's {_phases.Read()}; {Now}");
                    if (_place == Floor)
                    {
                        string[] here = Striking(), there = _strikes.Read().Split(',');
                        for (int i = 0; i < here.Length; i++)
                        {
                            bool alike = i < there.Length && here[i] == there[i];
                            // The storm's blows left: one more or less is where between two blows the host's world stopped.
                            if (i == 0 && there.Length > 0 && int.TryParse(here[0], out int left) && int.TryParse(there[0], out int hosts)) alike = left >= 0 && Mathf.Abs(left - hosts) <= 1;
                            Check(mode + "-return-" + TrapKinds[i], Stands && alike, $"here {here[i]}, on the host {(i < there.Length ? there[i] : "nothing said")}; {Now}");
                        }
                    }
                    if (_place == Floor && paused)
                    {
                        float drawn = _warns == null ? -2f : TrapsUnderWay.Drawn(_warns);
                        Check(mode + "-return-warning", Stands && Mathf.Abs(drawn - WarnsForSec / WarnSec) < DrawnOff,
                            $"{drawn:F2} of the warning circle is drawn here (-1: there is none, -2: no trap), the host's trap warns for {WarnsForSec} s of {WarnSec}; {Now}");
                    }
                    if (_place == Floor)
                    {
                        string[] hostsShake = _shakes.Read().Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        var shakes = Shaking();
                        Check(mode + "-return-mimic", Stands && hostsShake.Length > 0 && hostsShake.All(id => shakes.TryGetValue(int.Parse(id), out float at) && Mathf.Abs(at - ShakeAt) < ShakeOff),
                            $"the host's {string.Join(",", hostsShake)} shake; here {string.Join(", ", shakes.Select(pair => pair.Key + " at " + pair.Value.ToString("F2")).ToArray())} (-1: it lies still); {Now}");
                        Check(mode + "-return-glow", Stands && HealthReturns.IsGlowing(Wizard(0)!) && !HealthReturns.IsGlowing(Wizard(1)!),
                            $"the host's wizard glows: {HealthReturns.IsGlowing(Wizard(0)!)}, the own one: {HealthReturns.IsGlowing(Wizard(1)!)}; {Now}");
                        string falling = FallingChests(out int chests);
                        var hosts = new HashSet<string>(_pictures.Read().Split('\n'));
                        var open = Looks(true);
                        // What shows nothing is not there for a player, unless the host sees it: then its line differs from the host's, which has something.
                        var here = open.FindAll(one => !hosts.Contains(one) && (!one.EndsWith("nothing to see", StringComparison.Ordinal) || hosts.Any(its => its.StartsWith(one.Substring(0, one.IndexOf(':') + 1), StringComparison.Ordinal))));
                        var others = here.Select(one => one + " (host's" + string.Join(" or", hosts.Where(its => its.StartsWith(one.Substring(0, one.IndexOf(':') + 1), StringComparison.Ordinal))
                            .Select(its => its.Substring(its.IndexOf(':') + 1)).DefaultIfEmpty(" none").ToArray()) + ")");
                        Check(mode + "-return-settled", Stands && hosts.Count > 1 && here.Count == 0, $"{here.Count} look otherwise here, {open.Count} in the middle of their animation, {hosts.Count} on the host: {string.Join("; ", others.ToArray())} {Now}");
                        Check(mode + "-return-altar", Stands && AltarBroke, $"the guardian's altar {(AltarStands ? "stands here still" : AltarBroke ? "is gone" : "was never here, so nothing was tested")}; {Now}");
                        Check(mode + "-return-chests", Stands && chests > 0 && falling == "", $"{chests} chests, still falling:{(falling == "" ? " none" : falling)} {Now}");
                    }
                    if (paused)
                    {
                        float ran = Time.time - _shownAt;
                        Check(mode + "-return-at-once", _shownAt >= 0f && ran < 0.05f, $"{ran:F3} s of the game since the loading screen was gone; {Now}");
                    }
                    _answers.Write(order);
                    yield return Watch(mode + (paused ? "-return-stands" : "-return-runs"), paused);
                }
                else if (parts[0] == "look") _answers.Write(order); // its own look is over
                else if (parts[0] == "close")
                {
                    TakeWarningTrap();
                    yield return StepScript.Must(DropSec, "the host's menu closed", () => !PauseSync.IsMenuOpen(0));
                    yield return 1f;
                    yield return Watch(mode + "-runs-on-close", false);
                }
                else if (parts[0] == "walk")
                {
                    _way = paused ? Vector2.right : Vector2.left;
                    _walkUntil = Time.unscaledTime + WalkSec;
                }
                else if (parts[0] == "glow")
                {
                    Check(mode + "-glow-ends", !HealthReturns.IsGlowing(Wizard(0)!), "the host's wizard is full");
                    _answers.Write(order);
                }
                else if (order == "floor")
                {
                    _place = Floor;
                    _answers.Write(order);
                }
                else if (order == "traps")
                {
                    MakeTraps();
                    _answers.Write(order);
                }
                else if (order == "bossroom")
                {
                    _place = BossRoom;
                    _answers.Write(order);
                }
                else if (parts[0] == "there")
                {
                    yield return Come();
                    _answers.Write(order);
                }
                else _answers.Write(order);
            }
            yield return SettleSec;
        }

        private IEnumerator Come() => StepScript.Must(2f * LimitSec, "the own wizard in the host's hub", () =>
        {
            bool free = Scene == "TitleScreen" || Scene == "InitialLoad";
            // As those of the level: built behind the loading screen.
            if (_makesTraps && Scene == Floor && Level.GridRoomTupleList.Count > 0 && LoadingScreen.loading)
            {
                _makesTraps = false;
                MakeTraps();
                if (_makesWarning) MakeWarningTrap();
                _makesWarning = false;
            }
            if (NetManager.State == ConnectionState.Idle && free && !LoadingScreen.loading && Time.unscaledTime >= _nextDial)
            {
                _nextDial = Time.unscaledTime + DialSec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            return NetManager.IsConnected && NetManager.OwnSlot == 1 && BothHere;
        });
    }
}
#endif

#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // landing-press          on a floor
    // landing-press-versus   in the arena
    // A wizard that fell flies back to firm ground, and the game ignores its presses until it is there. The guest's own wizard is
    // back sooner than the host's (its test ends the flight early) and swings at once. The host must swing too, as soon as its
    // wizard is there. Without that the guests see a swing that never happened (playthrough-loop 2026-12-27_15-05-05, 101.9 s).
    // Nor may the host's flight take the guest's wizard along, which is there already (this test, 2026-12-27_16-09-49, 15.3 s).
    // Next, also in versus, along a free lane:
    //   flies-straight         the guest's wizard flies back a moment before the host's does, and nothing takes it back on its way or
    //                          once it is there. The host's must have set out by then, as in a fall: it falls for more than a second
    //   thrown-over-the-pit-*  a blow throws a wizard over a pit, faster than the game lets anybody fall. It falls on neither screen.
    //   pushed-over-the-pit    the guest's own wizard only stands there, and is over a pit on its own screen alone. It must not fall: the host's stands on firm ground
    //                          (playthrough 2026-12-29_05-40-33, 761.1 s)
    //   falls-where-it-stands  the same pit, and the host puts the wizard over it: it falls on both screens, once
    //   lands-where-the-host-does   the guest's screen takes its wizard to have stood elsewhere before the last fall; it comes back at the host's place
    //   lands-beside-a-friend  not in versus: the friend stands more than 10 units away, so the game puts the fallen wizard there. The guest's own one still
    //                          falls while the host's is back, and must fly to the same place (playthrough-loop 2026-12-27_14-10-38, 441.7 s)
    //   lands-beside-a-friend-who-falls   the same, but on the guest's screen the game finds no friend that stands, as if that one fell in that moment. So it takes the place beside the pit instead: 12 units from
    //                          the host's wizard, unless the host has said where to (moments-random-fight 2026-12-30_20-34-44, 185.6 s)
    //   casts-on-the-way-back  the guest presses while its own wizard still flies and the host's is back already. The host casts, so the own wizard casts
    //                          too as soon as it is there (moments-random 2026-12-28_13-49-05, 290.2 s: its player never saw the arcana)
    //   hit-as-it-lands-*      a blow meets a wizard that has just landed on the host's screen and still flies on the guest's: the portal
    //                          in which it comes back opens there too, once (relics-duel-16 of 2026-12-27, 19.9 s)
    //   struck-in-flight-*     a blow meets a wizard on the host in the last picture of its flight, before its portal opens. The guest's comes down before the news of that: no portal there either.
    //   killed-as-it-falls-*   a wizard is killed in the middle of its fall. The game lets it fall once more from the start, on both screens, and it comes out dead, with one portal; it does
    //                          not fly (memory-floors 2027-01-01_07-35-41, 104.4 s, and 06-59-36, 47.4 s)
    // Last a room pulls the guest's wizard in, just as the game has noticed a pit under it. It must fly, not fall
    // (playthrough-hard 2026-12-27_15-12-29, 97.3 s). There are no such rooms in versus.
    // And a room pulls it in at the moment in which the press of its cast gets to the host. The pull ends the cast on the guest's screen, so
    // the host's wizard must not cast once it has landed, and the guest gets the cooldown back (playthrough-air 2026-12-27_20-28-28, 97.4 s).
    //
    // Then a room pulls a wizard in and a blow strikes it in the same frame. The news of the blow overtakes that of the pull. Not in versus either.
    //   struck-as-it-is-pulled-*   the pull is first: the wizard lies there in sight on both screens, and does not fly (soak-coop-3p 2026-12-30_16-33-58, 797.8 s)
    //   pulled-as-it-is-struck-*   the blow is first: it flies on both
    // Without the fix: in Network/HitNews.cs, PulledAfter, return false. Expected then: struck-as-it-is-pulled-host and -guest fail with TeleToLoc on the guest's screen.
    //
    // Without the fix: in Network/PressQueue.cs, WasBeforePull, return false. Expected then: pulled-out-of-a-cast fails with one
    // cast on the host's screen. In PullsMet.Look, leave out the line. Expected then: casts-after-the-pull fails with none on the host's screen.
    // Without the fix: in SurvivalRoomSyncPatch.cs, OnPull, leave out the line with queuedState. Expected then: a-pull-is-no-fall fails.
    // Without the fix: in Network/PressQueue.cs, WaitsForLanding, begin with "flies = false;".
    // Expected then: every-swing-on-the-host fails with fewer on the host, and so does met-the-flight.
    // Without the fix: in Network/OwnLanding.cs, HostsPlaceIsOld, take out the line with flies. Expected then: flies-straight fails with several units.
    // Without the fix: in Network/OwnLanding.cs, IsOnItsWay, leave out "Fall". Expected then: lands-beside-a-friend fails, some 12 units apart.
    // Without the fix: in PitReturn.cs, FallsAsOnHost, begin with "return true;". Expected then: thrown-over-the-pit-guest fails with one fall on the guest's screen.
    // Without the fix: in PitReturn.cs, FallsAsOnHost, take out "|| _own.Is && Stands(wizard)". Expected then: pushed-over-the-pit fails with one fall on the guest's screen.
    // Without the fix: in PitReturn.cs, FallPrefix, leave out the line with Take. Expected then, not in versus: lands-where-the-host-does fails, some units apart.
    // Without the fix: in PitReturn.cs, WhereTo, leave out the block for a guest. Expected then: lands-beside-a-friend-who-falls fails, some 12 units apart.
    // Without the fix: in PitReturn.cs, LandBefore, begin with "return;". Expected then: hit-as-it-lands-host and -guest fail with no portal on the guest's screen.
    // Without the fix: in PitReturn.cs, Lands, "if (true)". Expected then: struck-in-flight-host and -guest fail with one portal on the guest's screen.
    // Without the fix: in PitReturn.cs, BeginAnew, begin with "return;". Expected then: killed-as-it-falls-host and -guest fail with one fall on the guest's screen.
    // Without the fix: in OwnActionPrediction.cs, MayFollow, begin with "false &&". Expected then: casts-on-the-way-back fails with one cast on the host's screen and none on the guest's.
    // Without the fix: in Network/OwnLanding.cs, HostsPlaceIsOld, begin with "Clear();". Expected then, in versus: stays-where-it-landed fails.
    // Without the fix: in WizardFacing.cs, CastNeverWas, do nothing. Expected then, in co-op: the comparison of the screens fails, the guest's wizard looks up for
    // 0.3 s after the pull and the host's to the right.
    [Scenario("landing-press")]
    [Scenario("landing-press-versus")]
    internal sealed class LandingPressProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel";
        private const int Swing = 0, Fireball = 3, Falls = 4; // the ball of the default loadout: no charges, so only the cooldown counts
        private const float TapSec = 0.04f, LimitSec = 15f, SettleSec = 1f;
        private const float ElsewhereBy = 2f, SamePlace = 0.3f;
        private const float WatchSec = 0.5f, MostOff = 2f; // a swing takes a wizard forward by half a unit

        private static readonly AccessTools.FieldRef<Player.PlayerTeleToLocState, bool> FlightOver =
            AccessTools.FieldRefAccess<Player.PlayerTeleToLocState, bool>("moveCompleted");
        private static readonly AccessTools.FieldRef<Player.PlayerTeleToLocState, ChaosQuickStopwatch> Flight =
            AccessTools.FieldRefAccess<Player.PlayerTeleToLocState, ChaosQuickStopwatch>("moveStopwatch");
        private static readonly System.Reflection.FieldInfo Queues = AccessTools.Field(typeof(NetManager), "_presses");
        private static LandingPressProof? _running;
        private const float FriendAt = 12f, LaterSec = 0.3f, FlightSec = 0.2f; // the game's limit is 10; longer than a difference of 6 units is let be
        private static readonly AccessTools.FieldRef<Player.PlayerFallState, int> FallDelay = AccessTools.FieldRefAccess<Player.PlayerFallState, int>("fallDelayStopwatchID");
        private float _delayUntil;
        private bool _fellLate, _hostBackFirst, _saidOver;
        private bool _pullAtPress; // host
        private int _pulls, _balls, _button = Swing;
        private static int _waits;
        private static ushort _lastWait; // the press that waited last
        private Player? _watched;
        private int _here, _guests;
        private bool _early, _swing, _down;
        private float _releaseAt, _watchUntil, _off;
        private Vector2 _landedAt;
        private int _landings;
        private const float Lane = 8f, LaneRadius = 0.6f, StepBack = 0.5f, FlightLeadSec = 0.1f; // a flight takes 0.2 s
        private const float PitFrom = 1f, PitTo = 3.5f, PitWide = 4f, OverPit = 24f; // the game lets a wizard fall below 20 units a second
        private Vector2 _goal, _start;
        private float _nearest, _flewFrom, _back, _far, _flyWatchUntil;
        private bool _flying, _inFall;
        private int _falls, _thrown = -1;
        private GameObject? _pit;
        private BossRoomEventHandler? _room;
        private static int _portals; // that opened on this screen since the last order
        private bool _pressFlying, _hostFlew; // guest: the next press is made on the way back
        private string _pressedIn = "";
        private int _flier = -1;     // guest: whose flight is held until a blow ends it

        public LandingPressProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), "OnEnter"), postfix: new HarmonyMethod(typeof(LandingPressProof), nameof(CountFall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), "OnEnter"), postfix: new HarmonyMethod(typeof(LandingPressProof), nameof(CountFlight)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SpawnPortal), "Spawn"), postfix: new HarmonyMethod(typeof(LandingPressProof), nameof(CountPortal)));
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyMethod(typeof(LandingPressProof), nameof(PullAtThePress)));
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), "FixedUpdate"),
                    postfix: new HarmonyMethod(typeof(LandingPressProof), nameof(StrikeAtItsEnd)));
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForLanding)),
                    postfix: new HarmonyMethod(typeof(LandingPressProof), nameof(CountWaits)));
            else
            {
                InputCapture.SetScriptedProvider(Poll);
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player.PlayerFallState), "Update"),
                    prefix: new HarmonyMethod(typeof(LandingPressProof), nameof(HideFriend)), finalizer: new HarmonyMethod(typeof(LandingPressProof), nameof(ShowFriend)));
                Pump.Add(610, "flight watch", WatchFlight); // after the host's places (605)
            }
        }

        // The arena gives an arcana every few seconds, through a portal of its own: it opened within the second after the blow
        // (landing-press-versus 2026-12-28_16-24-16, 48.5 s). Which portal is whose is known, so every other one still counts.
        private static void CountPortal()
        {
            if (!PvpSkillSpawnSuppressPatch.Running && !PvpSkillDropRelayPatch.Applying) _portals++;
        }

        private int _fallsBegun, _flightsBegun; // of the wizard for which the pit was laid

        private static void CountFall(Player ___parent)
        {
            if (_running is { } test && ___parent.playerID == test._thrown) test._fallsBegun++;
        }

        private static void CountFlight(Player ___parent)
        {
            if (_running is { } test && ___parent.playerID == test._thrown) test._flightsBegun++;
        }

        private static void CountWaits(PressQueue __instance, bool __result)
        {
            if (!__result || __instance.NextSeq == _lastWait) return;
            _lastWait = __instance.NextSeq;
            _waits++;
        }

        // Host: the room locks just before the press of the guest's cast is looked at.
        private static void PullAtThePress()
        {
            var test = _running;
            if (test == null || !test._pullAtPress || Wizard(Guest) == null) return;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (presses.Count == 0 || presses.NextCast != Fireball) return;
            test._pullAtPress = false;
            test._pulls++;
            SurvivalRoomSync.PullForTest(Wizard(Guest));
        }

        private IEnumerator PullOutOfACast()
        {
            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && Wizard(Guest).assignedSkills[Fireball].IsReady());
            _balls = 0;
            _pullAtPress = true;
            Order("cast");
            yield return Within(LimitSec, () => _pulls > 0);
            yield return Wait(SettleSec);
            _pullAtPress = false;
            Order("cast-over");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"{_pulls} pulls, casts on the host's screen {_balls}, on the guest's {GuestSays()}";
            if (_pulls == 1 && _balls == 0 && GuestSays() == "1, ready again") Test.Pass("pulled-out-of-a-cast", detail);
            else Test.Fail("pulled-out-of-a-cast", detail);

            // That pull is behind the wizard now, so the next cast counts.
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && Wizard(Guest).assignedSkills[Fireball].IsReady());
            _balls = 0;
            Order("cast");
            yield return Within(LimitSec, () => _balls > 0);
            yield return Wait(SettleSec);
            Order("cast-over");
            yield return Within(LimitSec, () => GuestSays() != "");
            detail = $"casts on the host's screen {_balls}, on the guest's {GuestSays()}";
            if (_balls == 1 && GuestSays().StartsWith("1,", StringComparison.Ordinal)) Test.Pass("casts-after-the-pull", detail);
            else Test.Fail("casts-after-the-pull", detail);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            for (int i = 0; i < Falls; i++)
            {
                yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
                Order("arm"); // a new number, so that each fall is a new order
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
                Order("fall");
                Wizard(Guest).fsm.ChangeState("Fall", true);
                yield return Within(LimitSec, () => int.TryParse(GuestSays(), out _guests) && _guests > i);
                yield return Wait(SettleSec);
            }
            int.TryParse(GuestSays(), out _guests);
            Order("came-back");
            yield return Within(LimitSec, () => GuestSays() != "");
            Vector2 host = CameBackAt;
            string places = $"host: {F(host.x)} {F(host.y)}; guest: {GuestSays()}";
            if (GuestSays() != "" && Vector2.Distance(host, At(new[] { "", "", GuestSays() }, 0)) < SamePlace) Test.Pass("lands-where-the-host-does", places);
            else Test.Fail("lands-where-the-host-does", places);
            if (!Versus) yield return LandBesideAFriend("lands-beside-a-friend", "");
            if (!Versus) yield return LandBesideAFriend("lands-beside-a-friend-who-falls", FriendFalls);
            yield return FlyStraight();
            for (int slot = 0; slot <= Guest; slot++) yield return Throw(slot);
            yield return PushOverThePit();
            yield return FallWhereItStands();
            for (int slot = 0; slot <= Guest; slot++) yield return HitAsItLands(slot);
            for (int slot = 0; slot <= Guest; slot++) yield return StruckInFlight(slot);
            yield return CastOnTheWayBack();
            for (int slot = 0; slot <= Guest; slot++) yield return KilledAsItFalls(slot);
            if (Versus) yield break;
            Order("pull");
            // The host's flies too, as when a room pulls it.
            Wizard(Guest).RequestTeleportMoveToLocation(Wizard(Guest).transform.position, false);
            yield return Within(LimitSec, () => GuestSays() != "");
            string state = GuestSays();
            if (state == "TeleToLoc") Test.Pass("a-pull-is-no-fall", state);
            else Test.Fail("a-pull-is-no-fall", $"two frames after the pull the wizard was in \"{state}\"");
            yield return Wait(SettleSec);
            for (int slot = 0; slot <= Guest; slot++)
            {
                yield return StruckAsPulled(slot, true);
                yield return StruckAsPulled(slot, false);
            }
            yield return PullOutOfACast();
        }

        // Host: a pull and a blow in one frame. What came last is what every screen shows.
        private IEnumerator StruckAsPulled(int slot, bool pullFirst)
        {
            string name = (pullFirst ? "struck-as-it-is-pulled-" : "pulled-as-it-is-struck-") + NameOf(slot);
            var wizard = Wizard(slot);
            yield return Until("free", LimitSec, () => IsFree(wizard));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            Order("watch", slot.ToString());
            yield return Until("guest-watches", LimitSec, () => GuestSays() == "watches");
            var by = Wizard(Guest - slot);
            wizard.health.invulnerable = false;
            if (pullFirst) SurvivalRoomSync.PullForTest(wizard);
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "LandingPress", damage = 1, canHitStun = true, attackerPosition = by.transform.position, knockbackVector = Vector2.up,
            }, by);
            string between = wizard.fsm.currentStateName;
            if (!pullFirst) SurvivalRoomSync.PullForTest(wizard);
            string host = wizard.fsm.currentStateName;
            yield return Wait(SettleSec);
            Order("watched");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"the host's: {between}, then {host}; the guest saw it: {GuestSays()}", right = pullFirst ? "Hurt" : "TeleToLoc";
            if (between == "Hurt" && host == right && GuestSays() == right) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private int _seenOf = -1; // guest: whose states are written down, at the end of each frame's news
        private readonly List<string> _seen = new List<string>();

        private void WatchStates()
        {
            if (_seenOf < 0 || Wizard(_seenOf) == null) return;
            string state = Wizard(_seenOf).fsm.currentStateName;
            if ((state == "Hurt" || state == "TeleToLoc") && !_seen.Contains(state)) _seen.Add(state);
        }

        private const string FriendFalls = "the friend falls";
        private bool _friendFalls; // guest: for the game as it looks where its own wizard comes back, and for nobody else
        private static Player[]? _everybody;

        private static void HideFriend(Player ___parent)
        {
            if (_running == null || !_running._friendFalls || ___parent.playerID != NetManager.OwnSlot) return;
            _everybody = GameController.activePlayers;
            GameController.activePlayers = new[] { ___parent };
        }

        private static void ShowFriend()
        {
            if (_everybody != null) GameController.activePlayers = _everybody;
            _everybody = null;
        }

        private IEnumerator LandBesideAFriend(string name, string friend)
        {
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            HostPlaces.Put(Wizard(0), middle + 0.5f * FriendAt * Vector2.right);
            HostPlaces.Put(Wizard(Guest), middle + 0.5f * FriendAt * Vector2.left);
            yield return Wait(SettleSec);
            Order("late", friend);
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            Wizard(Guest).fsm.ChangeState("Fall", true);
            yield return Wait(SettleSec);
            yield return Until("back", LimitSec, () => IsFree(Wizard(Guest)));
            yield return Wait(SettleSec);
            Vector2 host = CameBackAt;
            Order("late-over");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"host: {F(host.x)} {F(host.y)}, friend at {(Vector2)Wizard(0).transform.position}; guest: {GuestSays()}";
            if (GuestSays().EndsWith(" landed later", StringComparison.Ordinal) && Vector2.Distance(host, At(new[] { "", "", GuestSays() }, 0)) < SamePlace
                && Vector2.Distance(host, Wizard(0).transform.position) < 1f) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // The step beside a friend stands where the boss does: nobody walks through the door here, or both would be called to it, and fought.
        protected override void EachFrame()
        {
            if (_room == null && !Versus && Scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }

        // Guest: its wizard falls a little longer than the host's: until that one has flown back (0.2 s), but less than the time after which the mod
        // takes a fall for one on this screen only (CopiedCast.IsWrong, 0.25 s after the flight).
        private void FallLonger(Player wizard, float now)
        {
            if (!(wizard.fsm.currentState is Player.PlayerFallState fall))
            {
                if (_fellLate && !_saidOver && IsFree(wizard)) SayFall(wizard, false);
                return;
            }
            if (!_fellLate) SayFall(wizard, true);
            _fellLate = true;
            bool hostFalls = PlayerStateSync.HostFalls[Guest];
            if (!hostFalls && _delayUntil != 0f)
            {
                _hostBackFirst |= now >= _delayUntil - LaterSec + FlightSec;
                return;
            }
            _delayUntil = now + LaterSec;
            FallDelay(fall) = ChaosStopwatch.Begin(LaterSec, false, 0f, 0, 0);
        }

        private void SayFall(Player wizard, bool begins)
        {
            _saidOver = !begins;
            Diagnostics.SyncRecorder.FallLonger(wizard.playerID, LaterSec, begins);
        }

        private static Vector2 CameBackAt => (Vector2)SurvivalRoomSync.PulledTo.GetValue(Wizard(Guest));

        private static string F(float x) => x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        private static Vector2 At(string[] order, int first)
        {
            string[] parts = order[2].Split(' ');
            return new Vector2(float.Parse(parts[first], System.Globalization.CultureInfo.InvariantCulture),
                float.Parse(parts[first + 1], System.Globalization.CultureInfo.InvariantCulture));
        }

        // Free of walls and pits.
        private static bool FindLane(Vector2 from, out Vector2 along)
        {
            for (int angle = 0; angle < 360; angle += 15)
            {
                along = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                if (Physics2D.CircleCast(from, LaneRadius, along, Lane, ChaosCollisions.layerAllWallAndObst).collider == null
                    && Physics2D.CircleCast(from, LaneRadius, along, Lane, ChaosCollisions.layerPit).collider == null) return true;
            }
            along = Vector2.zero;
            return false;
        }

        // The guest's wizard sets out first, as after a fall that began earlier there.
        private IEnumerator FlyStraight()
        {
            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            Vector2 from = Wizard(Guest).transform.position;
            if (!FindLane(from, out Vector2 along)) { Test.Fail("flies-straight", $"no free lane at {from}"); yield break; }
            Vector2 to = from + Lane * along;
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            Order("fly", $"{F(to.x)} {F(to.y)}");
            yield return Wait(FlightLeadSec);
            Wizard(Guest).RequestTeleportMoveToLocation(to, false);
            yield return Within(LimitSec, () => GuestSays() != "");
            // A wizard that never set out did not go back either.
            string[] said = GuestSays().Split(' ');
            bool told = said.Length == 2, flew = told && float.Parse(said[1], System.Globalization.CultureInfo.InvariantCulture) > Lane / 2f;
            bool good = flew && float.Parse(said[0], System.Globalization.CultureInfo.InvariantCulture) < StepBack;
            string what = told ? $"{said[0]} units back on its way, {said[1]} of {Lane} units flown" : "the guest says nothing";
            if (good) Test.Pass("flies-straight", what);
            else Test.Fail("flies-straight", (flew ? "" : "nothing was tested: ") + what);
            yield return Wait(SettleSec);
        }

        private IEnumerator Throw(int slot)
        {
            string name = "thrown-over-the-pit-" + NameOf(slot);
            var wizard = Wizard(slot);
            yield return Until("free", LimitSec, () => IsFree(wizard));
            Vector2 from = wizard.transform.position;
            if (!FindLane(from, out Vector2 along)) { Test.Fail(name, $"no free lane at {from}"); yield break; }
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            Order("pit", $"{slot} {F(from.x)} {F(from.y)} {F(along.x)} {F(along.y)}");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "laid" && _pit != null);
            wizard.health.invulnerable = false;
            var by = Wizard(Guest - slot);
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "LandingPress", damage = 1, canHitStun = true, attackerPosition = from - along,
                knockbackVector = (OverPit + PitTo * wizard.GetComponent<Rigidbody2D>().drag) * along, // still fast enough at the far edge
            }, by);
            yield return Wait(SettleSec);
            Order("thrown");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"falls on the host's screen {_falls}, on the guest's {GuestSays()}; it came {_far:F1} units far, the pit ends at {PitTo}";
            if (_falls == 0 && _far > PitTo && GuestSays() == "0") Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private const float PushedSec = 0.25f, PushedTo = 1.8f; // the comparison lets the own wizard be 2 units off for 0.3 s
        private static readonly System.Reflection.FieldInfo Feet = AccessTools.Field(typeof(Fall), "fallCol");
        private float _pushUntil; // guest
        private int _pushed;      // frames in which it stood over the pit

        private IEnumerator LayPitBeside(string name, int slot = Guest)
        {
            _laid = false;
            var wizard = Wizard(slot);
            yield return Until("free", LimitSec, () => IsFree(wizard));
            _from = wizard.transform.position;
            if (!FindLane(_from, out _along)) { Test.Fail(name, $"no free lane at {_from}"); yield break; }
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            yield return Wait(SettleSec); // it stands, and both know
            Order("pit", $"{slot} {F(_from.x)} {F(_from.y)} {F(_along.x)} {F(_along.y)}");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "laid" && _pit != null);
            _laid = true;
        }

        private bool _laid;
        private Vector2 _from, _along;
        private Vector2 OverThePit => _from + 0.5f * (PitFrom + PitTo) * _along;

        private IEnumerator PushOverThePit()
        {
            const string name = "pushed-over-the-pit";
            yield return LayPitBeside(name);
            if (!_laid) yield break;
            Vector2 to = _from + PushedTo * _along;
            Order("push", $"{F(to.x)} {F(to.y)}");
            yield return Within(LimitSec, () => GuestSays() != "");
            string pushed = GuestSays();
            yield return Wait(SettleSec);
            Order("thrown");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"falls on the host's screen {_falls}, on the guest's {GuestSays()}; frames over the pit there: {pushed}";
            if (_falls == 0 && GuestSays() == "0" && int.TryParse(pushed, out int frames) && frames > 1) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private const float KilledAfterSec = 0.6f; // the body is below the floor by then, and nobody flies yet (1.35 s)
        private bool _killing; // both: the pit goes as the second fall has begun, or the body could come to lie over it

        private IEnumerator KilledAsItFalls(int slot)
        {
            string name = "killed-as-it-falls-" + NameOf(slot);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return LayPitBeside(name, slot);
            if (!_laid) yield break;
            var wizard = Wizard(slot);
            Order("kill");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            HostPlaces.Put(wizard, OverThePit, Under.Pit);
            yield return Within(LimitSec, () => _fallsBegun > 0);
            wizard.fall.preFallPos = _from;
            yield return Wait(KilledAfterSec);
            string was = wizard.fsm.currentStateName;
            bool fell = was == "Fall"; // it was struck in its fall, not after it
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = Wizard(Guest - slot), skillID = "LandingPress", damage = 9999, isStatusEffect = true, attackerPosition = wizard.transform.position }, Wizard(Guest - slot));
            yield return Within(LimitSec, () => wizard.IsDead && _fallsBegun > 1);
            yield return Wait(FlightLeadSec);
            string host = Counts(slot);
            yield return Wait(LaterSec);
            Order("killed", slot.ToString());
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"killed in {was}; on the host's screen: {host}; on the guest's: {GuestSays()}", right = "2 falls, 0 flights, 1 portals, Dead";
            if (!fell || host != right) Test.Fail(name, "nothing was tested: " + detail);
            else if (GuestSays() == right) Test.Pass(name, detail);
            else Test.Fail(name, detail);
            if (Versus) yield break; // the next round
            Order("thrown");
            yield return Within(LimitSec, () => GuestSays() != "");
            MomentHooks.Rise(wizard);
            yield return Until("up", LimitSec, () => IsFree(wizard));
            yield return Wait(SettleSec);
        }

        private string Counts(int slot) => $"{_fallsBegun} falls, {_flightsBegun} flights, {_portals} portals, {(Wizard(slot) == null ? "gone" : Wizard(slot).fsm.currentStateName)}";

        private IEnumerator FallWhereItStands()
        {
            const string name = "falls-where-it-stands";
            yield return LayPitBeside(name);
            if (!_laid) yield break;
            Vector2? beside = Ground.Near(OverThePit); // where every other step would have put it
            bool besideIt = beside != null && !PitReturn.IsPitAt(beside.Value) && PitReturn.IsPitAt(OverThePit);
            HostPlaces.Put(Wizard(Guest), OverThePit, Under.Pit);
            yield return Within(LimitSec, () => _falls > 0);
            yield return Wait(SettleSec);
            yield return Until("back", LimitSec, () => IsFree(Wizard(Guest)));
            yield return Wait(SettleSec);
            Order("thrown");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"falls on the host's screen {_falls}, on the guest's {GuestSays()}";
            if (!besideIt) detail += $"; nothing was tested: Ground names {beside} as floor beside the pit at {OverThePit}";
            if (besideIt && _falls == 1 && GuestSays() == "1") Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // Guest. The host's place is told on and on and would take it back within a frame or two, so it is pushed for a while.
        private void Push(string[] order, Player wizard, bool isNew, float now)
        {
            if (isNew)
            {
                _pushUntil = now + PushedSec;
                _pushed = 0;
            }
            if (now >= _pushUntil)
            {
                Answer(order, _pushed.ToString());
                return;
            }
            Diagnostics.SyncRecorder.StepApart("the guest's wizard is pushed over a pit here");
            if (wizard.fsm.currentStateName != "Idle") return;
            if (Physics2D.OverlapPoint(((Collider2D)Feet.GetValue(wizard.fall)).bounds.center, ChaosCollisions.layerPit) != null) _pushed++;
            wizard.rigidbody2D.position = At(order, 0);
            wizard.transform.position = new Vector3(At(order, 0).x, At(order, 0).y, wizard.transform.position.z);
        }

        private IEnumerator HitAsItLands(int slot)
        {
            string name = "hit-as-it-lands-" + NameOf(slot);
            var wizard = Wizard(slot);
            yield return Until("free", LimitSec, () => IsFree(wizard));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            _portals = 0;
            Order("hold", slot.ToString());
            yield return Until("guest-flies", LimitSec, () => GuestSays() == "flies");
            wizard.RequestTeleportMoveToLocation(wizard.transform.position, false);
            yield return Until("landed", LimitSec, () => _portals > 0 && wizard.fsm.currentStateName != "TeleToLoc");
            Strike(wizard);
            string host = wizard.fsm.currentStateName;
            yield return Wait(SettleSec);
            Order("held");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"the host's was in {host}, with {_portals} portals; on the guest's screen: {GuestSays()}";
            if (host == "Hurt" && _portals == 1 && GuestSays() == "1 portals, blow ended the flight") Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private static void Strike(Player wizard)
        {
            wizard.health.invulnerable = false;
            var by = Wizard(Guest - wizard.playerID);
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "LandingPress", damage = 1, canHitStun = true, attackerPosition = by.transform.position, knockbackVector = Vector2.up,
            }, by);
        }

        private int _strikes = -1; // host: whom a blow meets at the end of its flight
        private string _struckIn = "";

        // Between the last step of the flight and the picture in which the game opens the portal.
        private static void StrikeAtItsEnd(Player ___parent, bool ___moveCompleted)
        {
            if (_running is not { } test || !___moveCompleted || test._strikes != ___parent.playerID) return;
            test._strikes = -1;
            string before = ___parent.fsm.currentStateName;
            Strike(___parent);
            test._struckIn = before + ", then " + ___parent.fsm.currentStateName;
        }

        private IEnumerator StruckInFlight(int slot)
        {
            string name = "struck-in-flight-" + NameOf(slot);
            var wizard = Wizard(slot);
            yield return Until("free", LimitSec, () => IsFree(wizard));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            _portals = 0;
            _struckIn = "not struck";
            Order("fly-first", slot.ToString()); // the guest's is a message ahead, so it comes down before the news of the blow is there
            yield return Until("guest-flies", LimitSec, () => GuestSays() == "flies");
            _strikes = slot;
            wizard.RequestTeleportMoveToLocation(wizard.transform.position, false);
            yield return Wait(SettleSec);
            _strikes = -1;
            Order("flown-first", slot.ToString());
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"the host's was struck in {_struckIn}, with {_portals} portals; on the guest's screen: {GuestSays()}";
            if (_struckIn != "TeleToLoc, then Hurt" || _portals > 0) Test.Fail(name, "nothing was tested: " + detail);
            else if (GuestSays().StartsWith("0 portals, ", StringComparison.Ordinal) && !GuestSays().EndsWith("still flies", StringComparison.Ordinal)) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private string _firstEnd = ""; // guest: what ended that flight here
        private int _first = -1;

        private void WatchFirst()
        {
            if (_first < 0 || Wizard(_first) == null) return;
            string state = Wizard(_first).fsm.currentStateName;
            if (state == "TeleToLoc") return;
            _firstEnd = state == "Hurt" ? "the blow came first" : "it came down first";
            _first = -1;
        }

        private IEnumerator CastOnTheWayBack()
        {
            const string name = "casts-on-the-way-back";
            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && Wizard(Guest).assignedSkills[Fireball].IsReady());
            _balls = 0;
            Order("fly-and-press");
            Wizard(Guest).RequestTeleportMoveToLocation(Wizard(Guest).transform.position, false);
            yield return Within(LimitSec, () => _balls > 0);
            yield return Wait(SettleSec);
            Order("flown");
            yield return Within(LimitSec, () => GuestSays() != "");
            string detail = $"casts on the host's screen {_balls}, on the guest's {GuestSays()}";
            if (_balls == 1 && GuestSays() == "1, pressed in TeleToLoc") Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // Guest: its flight lasts until the host's wizard is back and the press is made, and then as long as any (0.2 s).
        private void FlyAndPress(Player wizard, bool isNew)
        {
            if (isNew)
            {
                _balls = 0;
                _button = Fireball;
                _pressedIn = "nothing";
                _hostFlew = false;
                _pressFlying = true;
                wizard.RequestTeleportMoveToLocation(wizard.transform.position, false);
            }
            if (!_pressFlying) return;
            Diagnostics.SyncRecorder.StepApart("the flight lasts longer");
            if (wizard.fsm.currentState is Player.PlayerTeleToLocState flight) Flight(flight).Refresh();
            bool hostFree = PlayerStateSync.HostFree[Guest];
            _hostFlew |= !hostFree;
            _swing = _hostFlew && hostFree;
        }

        private string _heldEnd = "";

        // Guest: the flight begins anew in each frame, so that only a blow can end it.
        private void HoldFlight()
        {
            if (_flier < 0 || Wizard(_flier) == null) return;
            Diagnostics.SyncRecorder.StepApart("a flight lasts until a blow ends it");
            var fsm = Wizard(_flier).fsm;
            if (fsm.currentState is Player.PlayerTeleToLocState flight) Flight(flight).Refresh();
            else
            {
                _heldEnd = fsm.currentStateName == "Hurt" ? "blow ended the flight" : fsm.currentStateName + " ended the flight";
                _flier = -1;
            }
        }

        // Guest.
        private void WatchFlight()
        {
            if (!_flying || Own == null) return;
            float left = Vector2.Distance(Own.transform.position, _goal);
            if (_nearest == float.MaxValue) _flewFrom = left;
            _nearest = Mathf.Min(_nearest, left);
            _back = Mathf.Max(_back, left - _nearest);
            float now = Time.unscaledTime;
            if (Own.fsm.currentStateName == "TeleToLoc") _flyWatchUntil = now + WatchSec; // the host's is still on its way then
            _flying = now < _flyWatchUntil;
        }

        // Both screens. The pit is as solid as the game's, and nobody else knows of it.
        private void LayPit(string[] order)
        {
            string[] parts = order[2].Split(' ');
            _thrown = int.Parse(parts[0]);
            _start = At(order, 1);
            Vector2 along = At(order, 3);
            _falls = 0;
            _far = 0f;
            _inFall = false;
            _fallsBegun = _flightsBegun = _portals = 0;
            _killing = false;
            _pit = new GameObject("LandingPressPit") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = _start + 0.5f * (PitFrom + PitTo) * along;
            _pit.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
            var box = _pit.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(PitTo - PitFrom, PitWide);
        }

        private void WatchThrow()
        {
            if (_thrown < 0 || Wizard(_thrown) == null) return;
            bool falls = Wizard(_thrown).fsm.currentStateName == "Fall";
            if (falls && !_inFall) _falls++;
            _inFall = falls;
            _far = Mathf.Max(_far, Vector2.Distance(_start, Wizard(_thrown).transform.position));
        }

        private IEnumerator Pull(string[] order, Player wizard)
        {
            Vector2 here = wizard.transform.position;
            Diagnostics.SyncRecorder.StepApart("a wizard falls and is pulled at once");
            wizard.fsm.QueueChangeState("Fall", false);
            SurvivalRoomSync.OnPull(0, new RoomPull { Slot = Guest, X = here.x, Y = here.y, FromX = here.x, FromY = here.y, Faces = (byte)Wizard(Guest).facingDirection,
                Blow = WizardHitSync.LastBlow(Guest) }.Write());
            yield return null;
            yield return null;
            Answer(order, wizard.fsm.currentStateName);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            WatchThrow();
            if (order[1] == "kill")
            {
                _killing = true;
                Answer(order, "ready");
            }
            if (_killing && _fallsBegun > 1 && _pit != null)
            {
                UnityEngine.Object.Destroy(_pit);
                _pit = null;
            }
            if (order[1] == "kill") return;
            if (order[1] == "killed")
            {
                Answer(order, Counts(int.Parse(order[2])));
                return;
            }
            if (order[1] == "pit")
            {
                if (isNew) LayPit(order);
                Answer(order, "laid");
                return;
            }
            if (order[1] == "thrown")
            {
                if (isNew)
                {
                    if (_pit != null) UnityEngine.Object.Destroy(_pit);
                    _pit = null;
                    _thrown = -1;
                }
                Answer(order, _falls.ToString());
                return;
            }
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill => { if (ReferenceEquals(skill, wizard.assignedSkills[Swing])) _here++; else if (ReferenceEquals(skill, wizard.assignedSkills[Fireball])) _balls++; };
            }
            if (Test.IsHostRole) return;
            HoldFlight();
            WatchFirst();
            WatchStates();
            if (order[1] == "watch")
            {
                if (isNew)
                {
                    _seen.Clear();
                    _seenOf = int.Parse(order[2]);
                }
                Answer(order, "watches");
                return;
            }
            if (order[1] == "watched")
            {
                _seenOf = -1;
                Answer(order, _seen.Count == 0 ? "nothing" : string.Join(", then ", _seen.ToArray()));
                return;
            }
            if (order[1] == "late")
            {
                if (isNew)
                {
                    _delayUntil = 0f;
                    _fellLate = _hostBackFirst = false;
                    _friendFalls = order[2] == FriendFalls;
                }
                FallLonger(wizard, now);
                Answer(order, "ready");
                return;
            }
            if (order[1] == "late-over")
            {
                _friendFalls = false;
                Answer(order, $"{F(CameBackAt.x)} {F(CameBackAt.y)} {(_fellLate && _hostBackFirst ? "landed later" : "did not land later")}");
                return;
            }
            if (order[1] == "hold")
            {
                if (isNew)
                {
                    int slot = int.Parse(order[2]);
                    _portals = 0;
                    _heldEnd = "it still flies";
                    Wizard(slot).RequestTeleportMoveToLocation(Wizard(slot).transform.position, false);
                    _flier = slot;
                }
                if (_flier >= 0) Answer(order, "flies");
                return;
            }
            if (order[1] == "fly-first")
            {
                if (isNew)
                {
                    _first = int.Parse(order[2]);
                    _portals = 0;
                    _firstEnd = "it still flies";
                    Diagnostics.SyncRecorder.StepApart("the guest's flight begins first");
                    Wizard(_first).RequestTeleportMoveToLocation(Wizard(_first).transform.position, false);
                }
                Answer(order, "flies");
                return;
            }
            if (order[1] == "flown-first")
            {
                Answer(order, $"{_portals} portals, {_firstEnd}");
                return;
            }
            if (order[1] == "push")
            {
                Push(order, wizard, isNew, now);
                return;
            }
            if (order[1] == "came-back")
            {
                Vector2 at = CameBackAt;
                Answer(order, $"{F(at.x)} {F(at.y)}");
                return;
            }
            if (order[1] == "held")
            {
                _flier = -1;
                Answer(order, $"{_portals} portals, {_heldEnd}");
                return;
            }
            if (order[1] == "arm")
            {
                if (IsFree(wizard) && wizard.assignedSkills[Fireball].IsReady()) Answer(order, "ready");
                return;
            }
            if (order[1] == "fly-and-press")
            {
                FlyAndPress(wizard, isNew);
                return;
            }
            if (order[1] == "flown")
            {
                _pressFlying = false;
                Answer(order, $"{_balls}, pressed in {_pressedIn}");
                return;
            }
            if (order[1] == "cast")
            {
                if (!isNew) return;
                _balls = 0;
                _button = Fireball;
                _swing = true;
                return;
            }
            if (order[1] == "cast-over")
            {
                Answer(order, $"{_balls}, {(wizard.assignedSkills[Fireball].IsReady() ? "ready again" : "not ready")}");
                return;
            }
            if (order[1] == "fly")
            {
                if (isNew)
                {
                    _goal = At(order, 0);
                    _nearest = float.MaxValue;
                    _back = 0f;
                    _flyWatchUntil = now + WatchSec;
                    wizard.RequestTeleportMoveToLocation(_goal, false);
                    _flying = true;
                }
                else if (!_flying) Answer(order, F(_back) + " " + F(_flewFrom - _nearest));
                return;
            }
            if (order[1] == "pull" && isNew) wizard.StartCoroutine(Pull(order, wizard));
            if (order[1] != "fall") return;
            if (isNew)
            {
                wizard.fsm.ChangeState("Fall", true);
                wizard.fall.preFallPos += ElsewhereBy * Vector3.up;
                _early = true;
            }
            else if (_early && wizard.fsm.currentStateName == "TeleToLoc")
            {
                _early = false;
                _swing = true;
                // It is there: the game ends the flight itself in the next frame.
                _landedAt = (Vector2)SurvivalRoomSync.PulledTo.GetValue(wizard);
                wizard.transform.position = new Vector3(_landedAt.x, _landedAt.y, wizard.transform.position.z);
                FlightOver((Player.PlayerTeleToLocState)wizard.fsm.currentState) = true;
                _landings++;
                _watchUntil = now + WatchSec;
            }
            if (now < _watchUntil) _off = Mathf.Max(_off, Vector2.Distance(wizard.transform.position, _landedAt));
            Answer(order, _here.ToString());
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.up };
            string button = InputCapture.GameplayActions[_button];
            float now = Time.unscaledTime;
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
            }
            else if (_swing && Own != null && (_pressFlying || IsFree(Own)))
            {
                _swing = _pressFlying = false;
                _pressedIn = Own.fsm.currentStateName;
                _down = true;
                _releaseAt = now + TapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost)
            {
                string far = $"{_landings} landings, at most {_off:F1} units from there in the next {WatchSec} s";
                if (_landings == Falls && _off < MostOff) Test.Pass("stays-where-it-landed", far);
                else Test.Fail("stays-where-it-landed", far);
                return;
            }
            string counts = $"{_guests} swings on the guest's screen, {_here} on the host's";
            if (_guests >= Falls && _here == _guests) Test.Pass("every-swing-on-the-host", counts);
            else Test.Fail("every-swing-on-the-host", counts);
            // If no press had to wait, nothing was tested.
            if (_waits >= Falls / 2) Test.Pass("met-the-flight", $"{_waits} presses came before the host's wizard was back");
            else Test.Fail("met-the-flight", $"{_waits} presses came before the host's wizard was back, expected {Falls / 2}");
        }
    }
}
#endif

#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // fallen-press          on a floor; run with chaos=wan-200, or nothing is on its way when the wizard falls
    // fallen-press-versus   the shots and the dust only: there are no ghosts in versus
    // cut-cast, cut-cast-versus   the same with a real blow that stuns the wizard, or freezes it, and does not kill it: only the two checks of the shots
    // fall-cast, fall-cast-versus   the same with a fall into a pit, and before it
    // pull-cast, pull-cast-versus   the same as a room that locks pulls the wizard in, in the middle of its volley
    //   no-fall-by-itself   the copy of the host's wizard comes upon a pit on the guest alone, and does not fall
    // The guest fires volleys, and the host's test lets its wizard fall in the middle of one.
    //   cast-before-the-fall   at the end of fall-cast: the guest's game stands still while the host's wizard swings and falls in the same moment. The copy begins the
    //                      swing first. Without the fix: in Network/CastFirst.cs let Holds begin with "return false;": fewer swings on the guest's screen
    //   falls-where-the-host-fell   after that: the copy of the host's wizard is three units further on as its fall begins, as after a slow picture in a dash. It falls where the host's
    //                      fell. Without the fix: in PitReturn.cs, FallsThere, begin with "return;": 3 units off
    //   own-falls-where-the-host-fell   the same with the guest's own wizard, whose fall the host asks for
    //   no-shot-too-many   what stays of the guest's shots on its own screen is what the host's wizard fired
    //   fired-too-many     there were such shots at all
    //   owed-shot-other-hand   a shot that a copy still owes when the volley is cut is made with the other hand than the one before it, like any other.
    //                      Without the lines with firstAnim and OnHoldAnimStr in VolleyShots.FireOwed: twice the same side. Not in fall-cast and pull-cast
    //   owed-shot-turned   (cut-cast) the host's wizard fires up, turns its aim, fires to the left, and is hit in that same picture. The copy on the guest is put off by TurnedLateSec, so
    //                      the word of the blow finds it with one shot: the missing one flies to the left too. Without the fix: in VolleyShots.FireOwed leave out the line with
    //                      GetInputVector. Expected then: it flies up
    //   pulled-as-on-host    (pull-cast) while a room pulls the wizard in, it looks the same way on both screens. Without the line with pull.Faces in
    //                      SurvivalRoomSync.OnPull: up on the guest, where it shoots to, and down on the host
    //   flies-from-where-the-host-stood, own-flies-from-where-the-host-stood   (cut-cast) a room pulls: the guest's copy, or its own wizard, is three units further on as the pull comes, as after news that
    //                      came first or a slow picture. Its flight begins where the host's began. Without the fix: in Network/BeginsAt.cs let GoesThere begin with "return false;": 3 units off
    //   comes-back-from-where-it-fell   (cut-cast) the same with the copy as it flies back out of the pit
    //   freezes-where-the-host-stood, own-freezes-where-the-host-stood   (cut-cast) the same with a blow that freezes, as the ice begins
    //   flies-on-in-the-ice-<arcana>, own-flies-on-in-the-ice-<arcana>   (cut-cast) the blow meets a wizard in the middle of a leap: the ice does not take the one on the guest out of its flight, and it
    //                      comes down where the host's does. Without the fix: in Network/BeginsAt.cs let GoesThere leave out "!hostFlies &&": the own wizard is thrown back
    //   own-leap-ends-in-the-ice   (cut-cast) the guest's wizard has leapt when the ice comes, and the host's, still without that press, stands in it: the leap ends at the host's place
    //   dust-of-the-fall   (fallen-press) both screens: the dust under the knees and under the body comes when they meet the floor, not as the fall begins.
    //                      Without the fix (FallDust.NotInFirst: return true): both at 0 ms
    // Then it swings all the time and falls once more.
    //   no-heart-by-mistake   the ghost on the host's screen does not answer the swings that come too late, and there were some
    //   heart-of-the-ghost    one press as a ghost: one heart on both screens
    //   heart-of-a-friends-ghost   the host's wizard falls and its ghost gets one press: one heart on both screens. Without the fix (Network/PressTurn.cs, Comes,
    //                      without the part with NextByFallen): none on the guest's, which was told that the press of a fallen wizard did nothing
    //   dance-of-a-late-ghost, dance-ends   the guest's ghost dances for as long as its button is held; the host's copy of it, begun anew long after the press, does too
    //   tapped-dance       the beginning and the end of a dance come in one frame: the ghost dances for a moment. Without the fix (ToldDances.LooksAtLeast = 0): never
    //   dance-of-a-friends-late-ghost, friends-dance-ends   the same with the host's ghost and its copy on the guest
    //   friends-dance-told-again   a guest that has forgotten the dance, as one who has just joined, sees it again within a second.
    //                      Without the fix (GhostEmotes.TellDance: return if dances == _toldDance): it stands until the next dance
    //   ghost-behind-the-menu   the host's ghost gets a press while its player has the pause menu open: no heart more. The next one without the menu: one more on both
    //                      screens. Without the fix (InputInjector.cs, GhostBehindMenu, return after the first line): one heart too many on the host's
    //   cast-of-the-last-moment   fallen-press and cut-cast: the host's wizard has met the press of a Fire Orb and dies, or is hit, before it casts. The guest has thrown the orb by the time the
    //                      news comes, and it goes out. Without the fix: in Network/NeverCast.cs let NeverBegan begin with "return false;". Expected then: 1 thrown, 0 taken back
    //   cast-in-a-hitch     the same, but the host's game hangs for a moment as the press comes, and reads all that came meanwhile at once: many inputs lie between the press and the end, and
    //                      still the host's wizard never cast (fallen-press-versus 2026-12-30_13-49-42). Without the fix (NeverCast.NeverBegan, only the line that asks WasNot): 1 thrown, 0 taken back
    // The copy of another player's wizard fires such a shot only by chance (UnfiredShotsTests).
    //
    // Without the fix: in LateShots.cs, TakeBack, begin with "return;"; in Network/PressQueue.cs, Next, begin with "fallen = false;".
    // For cut-cast: in LateShots.cs, EndCast, begin with "return;". For fall-cast: the same in EndByFall. For pull-cast: without
    // IsPulled in LateShots.PatchShots. For no-fall-by-itself: in
    // PitReturn.cs, FallsAsOnHost, begin with "return true;".
    // Expected then: no-shot-too-many fails, and fired-too-many passes; no-heart-by-mistake fails if the ghost was there before the last late swing.
    [Scenario("fallen-press")]
    [Scenario("fallen-press-versus")]
    [Scenario("cut-cast")]
    [Scenario("cut-cast-versus")]
    [Scenario("fall-cast")]
    [Scenario("fall-cast-versus")]
    [Scenario("pull-cast")]
    [Scenario("pull-cast-versus")]
    internal sealed class FallenPressProof : SweepSession, IAutoTestScenario
    {
        private const string Volley = "ShootFireArc", Scene = "IceBossLevel";
        private const int VolleySlot = 2;           // where the wizard of a test has it; never a second time in another slot, see "arm"
        private const int Falls = 3, FallAfter = 1; // shots on the host
        private const float LimitSec = 30f, SettleSec = 1.5f, TapSec = 0.03f, PauseSec = 0.04f, LandSec = 0.1f, GuestsSec = 0.5f; // GuestsSec: the guest's fall is that much later at most
        private const float FallSec = 0.15f; // it has begun by then, and is not ended yet (CopiedCast.LateSec)

        private static int _hearts;
        private static readonly List<bool> _sides = new List<bool>(); // of the fire arcs of the guest's wizard
        private readonly bool _stuns, _pit, _pull; // none kills
        private string _mode = "";
        private bool _firing;
        private int _down = -1, _ownBefore, _hostBefore;
        private float _next;
        private bool _emoted;
        private float _letFall;
        private static Ghost? _away; // the guest's, while the host does as if it had none
        private static int _ofTheAway, _overTheWizard;
        private static bool _ofFriend; // whose hearts count: the host's ghost, or the guest's
        private bool _hostEmotes;

        public FallenPressProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _stuns = test.ScenarioName.StartsWith("cut-cast", StringComparison.Ordinal);
            _pit = test.ScenarioName.StartsWith("fall-cast", StringComparison.Ordinal);
            _pull = test.ScenarioName.StartsWith("pull-cast", StringComparison.Ordinal);
            foreach (var emit in AccessTools.GetDeclaredMethods(typeof(EmoteEmitter)).Where(m => m.Name == "Emit"))
                F4Patches.Harmony.Patch(emit, prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(Emoted)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(GhostEmotes), "Show"),
                prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(HideTheAway)), finalizer: new HarmonyMethod(typeof(FallenPressProof), nameof(BringBackTheAway)));
            _pulledFaces = "";
            _hitsAtLast = _stuns;
            _lastMoment = false;
            _ofFriend = false;
            _away = null;
            if (_pull) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), nameof(Player.PlayerTeleToLocState.OnEnter)), postfix: new HarmonyMethod(typeof(FallenPressProof), nameof(FliesThere)));
            _dust.Clear();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), nameof(Player.DeadState.OnEnter)), prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(FallBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), nameof(Player.DeadState.Update)), postfix: new HarmonyMethod(typeof(FallenPressProof), nameof(DustRises)));
            _sides.Clear();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireArc), nameof(Player.ShootFireArc.FireFireArc)), prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(ArcFlies)));
            if (_stuns && !test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VolleyShots), "FireOwed"), postfix: new HarmonyMethod(typeof(FallenPressProof), nameof(FiredOwed)));
            if (test.IsHostRole && (_pit || _stuns || test.ScenarioName == "fallen-press")) InputCapture.SetScriptedProvider(PollHost);
            if (!test.IsHostRole) InputCapture.SetScriptedProvider(Poll);
        }

        private static string _pulledFaces = "";
        private static void FliesThere(Player ___parent)
        {
            if (___parent.playerID == Guest) _pulledFaces += ___parent.facingDirection + " ";
        }

        private static void ArcFlies(Player.ShootFireArc __instance, Vector2 __1, bool __2)
        {
            if (__instance.parent.playerID == Guest) _sides.Add(__2);
            else if (__instance.parent.playerID == 0) _ways.Add(__1);
        }

        private const float TurnedLateSec = 0.5f; // the copy's second shot; the blow comes long before it
        private const float SameWayDegrees = 15f, TurnedDegrees = 60f;
        private static readonly List<Vector2> _ways = new List<Vector2>(); // both screens: the fire arcs of the host's wizard in this try
        private bool _turnFires;  // host: it is to fire a volley, and turns after the first shot
        private bool _turnPressed;
        private bool _turnLate;   // guest: the copy's second shot is put off already
        private static int _madeUp; // guest: how often the copy of the host's wizard was behind at a blow, and fired what it owed

        private static void FiredOwed(int __0, bool __result)
        {
            if (__0 == 0 && __result) _madeUp++;
        }

        private IEnumerator OwedShotTurned(Attempt attempt)
        {
            const string Name = "owed-shot-turned";
            var wizard = Wizard(0);
            yield return Within(LastSec, () => IsFree(wizard) && HasVolley(wizard) && wizard.assignedSkills[VolleySlot].cooldownRef.chargeCount >= wizard.assignedSkills[VolleySlot].cooldownRef.MaxChargeCount);
            Order("turned-arm");
            yield return Within(LastSec, () => GuestSays() == "ready");
            _ways.Clear();
            _turnPressed = false;
            _turnFires = true;
            bool struck = false;
            yield return Within(LastSec, () =>
            {
                if (!(wizard.fsm.currentState is Player.ShootFireArc) || _ways.Count < 2) return false;
                Blow(false, 0);
                return struck = true;
            });
            _turnFires = false;
            int here = _ways.Count;
            yield return Wait(SettleSec);
            Order("turned-says");
            yield return Within(LastSec, () => GuestSays() != "");
            // made up for by FireOwed, arcs in all, the way of the second
            string[] said = GuestSays().Split(' ');
            if (!struck || here != 2 || said.Length != 4 || said[0] != "1" || said[1] != "2" || Vector2.Angle(_ways[0], _ways[1]) < TurnedDegrees)
            {
                attempt.Miss($"no owed shot after a turn (struck: {struck}, arcs of the host: {string.Join(" ", _ways.Select(way => way.ToString()).ToArray())}; made up for, arcs and the way on the guest: {GuestSays()})");
                yield break;
            }
            float apart = Vector2.Angle(_ways[1], new Vector2(Number(said[2]), Number(said[3])));
            Check(Name, apart <= SameWayDegrees, $"the host's second arc went {_ways[1]}, {Vector2.Angle(_ways[0], _ways[1]):F0} degrees beside its first; the one that the guest made up for is {apart:F0} degrees beside the host's, at most {SameWayDegrees}");
        }

        private static readonly List<string> _dust = new List<string>(); // of each fall of the guest's wizard: ms until its knees, and until its body, met the floor
        private static float _fellAt;
        private static bool _knees, _body;

        private static void FallBegins(Player.DeadState __instance)
        {
            if (__instance.parent.playerID != Guest) return;
            _fellAt = Time.time;
            _knees = _body = false;
        }

        private static void DustRises(Player.DeadState __instance, bool ___kneesHitFloor, bool ___bodyHitFloor)
        {
            if (__instance.parent.playerID != Guest || _body) return;
            string ms = ((int)((Time.time - _fellAt) * 1000f)).ToString();
            if (___kneesHitFloor && !_knees) { _knees = true; _dust.Add(ms); }
            if (___bodyHitFloor && _knees) { _body = true; _dust[_dust.Count - 1] += "-" + ms; }
        }

        // The game: at 0.33 and at 0.94 of a picture of 0.93 s.
        private const int KneesMs = 200, BodyMs = 600;

        private static bool AsItLands(string all)
        {
            string[] falls = all.Split('/');
            return falls.Length == Falls && falls.All(fall =>
            {
                string[] two = fall.Split('-');
                return two.Length == 2 && int.TryParse(two[0], out int knees) && int.TryParse(two[1], out int body) && knees >= KneesMs && body >= BodyMs;
            });
        }

        private static string DustSoFar => _dust.Count == 0 ? "none" : string.Join("/", _dust.Take(Falls).ToArray());

        private static void HideTheAway(out GameObject? __state)
        {
            __state = _away != null ? _away.gameObject : null;
            if (__state != null) GameController.ghosts.Remove(__state);
        }

        private static void BringBackTheAway(GameObject? __state)
        {
            if (__state != null) GameController.ghosts.Add(__state);
        }

        private static void Emoted(EmoteEmitter __instance)
        {
            if (_away != null)
            {
                if (ReferenceEquals(_away.emoteEmitter, __instance)) _ofTheAway++;
                else if (ReferenceEquals(GhostEmotes.EmitterOf(Wizard(Guest)), __instance)) _overTheWizard++;
                return;
            }
            var ghost = Spectate.GhostOf(_ofFriend ? 0 : Guest);
            if (ghost != null && ReferenceEquals(ghost.emoteEmitter, __instance)) _hearts++;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            int unfired = 0;
            string rounds = "";
            bool same = true;
            for (int i = 0; i < Falls; i++)
            {
                if (Versus) yield return Bell();
                if (_pit && i == 0)
                {
                    Order("alone");
                    yield return Within(LimitSec, () => GuestSays() != "");
                    Check("no-fall-by-itself", GuestSays() == "Idle", $"the copy on the guest: {GuestSays()}");
                }
                Order("arm");
                yield return Until("guest-has-the-volley", LimitSec, () => GuestSays() == "ready" && HasVolley(Wizard(Guest)));
                int before = LateShots.Made[Guest];
                Order("fire");
                yield return Until("the-host-fires", LimitSec, () => VolleyShots.FiredBy(Guest) >= FallAfter && LateShots.Made[Guest] > before);
                if (_stuns) yield return Hit(i == 1);
                else if (_pit) OwnActionPrediction.LetFall(Wizard(Guest)); // there is no pit: the guest's own wizard falls with the news
                else if (_pull)
                {
                    Wizard(Guest).facingDirection = FacingDirection.Down;
                    SurvivalRoomSync.PullForTest(Wizard(Guest));
                }
                else Kill();
                yield return Wait(SettleSec);
                int here = LateShots.Made[Guest] - before;
                Order("shots");
                yield return Within(LimitSec, () => GuestSays().Split(',').Length == 3);
                string[] said = GuestSays().Split(',');
                rounds += $"{here} on the host, guest {GuestSays()} (fired, taken back, still flying); ";
                int fired = 0, back = 0;
                same &= said.Length == 3 && int.TryParse(said[0], out fired) && int.TryParse(said[1], out back)
                    && fired - back == here && said[2] == "0";
                unfired += Math.Max(0, fired - here); // not those taken back: without the fix there are none
                if (!_stuns && !_pit && !_pull && !Versus)
                {
                    // A fall begins in slow motion, so its body meets the floor only after some 1.6 s.
                    yield return Within(LimitSec, () => _body);
                    yield return Wait(GuestsSec);
                    yield return Rise();
                }
            }
            Check("no-shot-too-many", same, rounds);
            Check("fired-too-many", unfired > 0, $"{unfired} shots that the host's wizard never fired");
            if (!_stuns && !_pit && !_pull)
            {
                if (Versus)
                {
                    // As above. Before each earlier fall ended there was the bell to wait for; after the last one nothing.
                    yield return Within(LimitSec, () => _body);
                    yield return Wait(GuestsSec);
                }
                Order("dust");
                yield return Within(LimitSec, () => GuestSays() != "");
                Check("dust-of-the-fall", AsItLands(DustSoFar) && AsItLands(GuestSays()), $"ms until the knees and the body met the floor: on the host {DustSoFar}, on the guest {GuestSays()}");
            }
            if (_pull)
            {
                Order("faces");
                yield return Within(LimitSec, () => GuestSays() != "");
                string host = _pulledFaces.Trim();
                Check("pulled-as-on-host", host.Split(' ').Length == Falls && GuestSays() == host, $"it looked on the host: {host}, on the guest: {GuestSays()}");
            }
            if (!_pit && !_pull)
            {
                if (Versus) yield return Bell();
                Order("arm");
                yield return Until("guest-has-the-volley", LimitSec, () => GuestSays() == "ready");
                Order("owed");
                yield return Within(LimitSec, () => GuestSays() != "");
                Check("owed-shot-other-hand", GuestSays() == "other", $"the hand of the owed shot on the guest: {GuestSays()}");
                yield return Wait(SettleSec);
            }
            if (_pit) yield return FallAsItCasts();
            if (_pit) yield return FallFurtherOn();
            if (Versus && !_pit && !_pull || _stuns)
            {
                yield return CastOfTheLastMoment(false);
                yield return CastOfTheLastMoment(true);
            }
            if (_stuns)
            {
                yield return UntilMet("owed-shot-turned", OwedShotTurned);
                yield return BeginsThere("ice", 0, "freezes-where-the-host-stood", () => Blow(true, 0));
                yield return BeginsThere("ice", Guest, "own-freezes-where-the-host-stood", () => Blow(true));
                yield return BeginsThere("flight", 0, "flies-from-where-the-host-stood", () => SurvivalRoomSync.PullForTest(Wizard(0)));
                yield return BeginsThere("flight", Guest, "own-flies-from-where-the-host-stood", () => SurvivalRoomSync.PullForTest(Wizard(Guest)));
                yield return BeginsThere("return", 0, "comes-back-from-where-it-fell", () => OwnActionPrediction.LetFall(Wizard(0)));
                foreach (string leap in Leaps)
                    foreach (int slot in new[] { 0, Guest })
                    {
                        int who = slot;
                        string with = leap, name = (slot == 0 ? "" : "own-") + "flies-on-in-the-ice-" + leap;
                        yield return UntilMet(name, attempt => FliesOn(attempt, name, who, with), LeapTries);
                    }
                yield return UntilMet("own-leap-ends-in-the-ice", attempt => LeapEnds(attempt, "own-leap-ends-in-the-ice"), LeapTries);
            }
            if (Versus || _stuns || _pit || _pull) yield break;

            int late = PressQueue.TooLate;
            _hearts = 0;
            Order("swing");
            yield return Until("guest-swings", LimitSec, () => GuestSays() == "swinging");
            yield return Wait(1f);
            Kill();
            yield return Until("guest-fell", LimitSec, () => GuestSays() == "fallen");
            yield return Until("ghost-here", LimitSec, () => Spectate.GhostOf(Guest) != null);
            yield return Wait(SettleSec);
            Check("no-heart-by-mistake", _hearts == 0 && PressQueue.TooLate > late, $"{_hearts} hearts, {PressQueue.TooLate - late} swings came too late");
            Order("emote");
            yield return Within(LimitSec, () => _hearts == 1 && GuestSays() == "1");
            yield return Wait(SettleSec);
            Check("heart-of-the-ghost", _hearts == 1 && GuestSays() == "1", $"{_hearts} on the host, guest: {GuestSays()}");

            // A wizard lies down and gets up at another moment on each screen: here the host has no ghost of it when its player shows a heart.
            // Only while the news of the emote is shown. Out of the host's list for the whole step, the guest lost its own ghost and got another one 5 s later, which the
            // comparison saw on the guest alone (fallen-press 2026-12-29_14-35-31, 31.5 s).
            _away = Spectate.GhostOf(Guest);
            _ofTheAway = _overTheWizard = 0;
            Order("emote");
            yield return Within(LimitSec, () => _overTheWizard == 1 && GuestSays() == "2");
            yield return Wait(SettleSec);
            _away = null;
            Check("heart-without-its-ghost", _overTheWizard == 1 && _ofTheAway == 0 && GuestSays() == "2",
                $"{_overTheWizard} over the wizard, {_ofTheAway} of the ghost by its buttons, guest: {GuestSays()}");

            // The same for its dance, which goes on for as long as the button is held: a ghost that lies down here after the press dances all the same.
            // Its own player must see a ghost all the while, and the host's list says who has one. So the host's ghost stays and begins anew, long after the press, as one that has just lain down.
            // Without the fix: in GhostEmotes.cs let DanceByWord begin with "dances = false; return false;": "dance-of-a-late-ghost" fails.
            Order("ghost");
            yield return Until("guest-has-its-ghost-again", LimitSec, () => GuestSays() == "here");
            var ghost = Spectate.GhostOf(Guest)!;
            Order("dance");
            yield return Until("guest-dances", LimitSec, () => GuestSays() == "dances");
            yield return Wait(SettleSec); // the press is over here too
            ghost.fsm.ChangeState("Idle");
            bool stood = !Dances(ghost);
            yield return Within(SettleSec, () => Dances(ghost));
            Check("dance-of-a-late-ghost", stood && Dances(ghost), $"its ghost here: {(stood ? "stood" : "did not stand")}, then {ghost.fsm.currentStateName}");
            Order("still");
            yield return Until("guest-stands-still", LimitSec, () => GuestSays() == "still");
            yield return Within(SettleSec, () => !Dances(ghost));
            Check("dance-ends", !Dances(ghost), $"its ghost here: {ghost.fsm.currentStateName}");

            // A tapped dance: its beginning and its end come in one frame, which chance alone makes. So the host hears both words here, and only its copy dances.
            yield return Wait(SettleSec);
            Diagnostics.SyncRecorder.StepApart(TappedDance, more: "cos/Hum,cos/MusicNoteEmitter");
            stood = !Dances(ghost);
            GhostEmotes.HearTappedDance(Guest);
            bool danced = false;
            yield return Within(SettleSec, () => danced |= Dances(ghost));
            yield return Within(SettleSec, () => !Dances(ghost));
            Check("tapped-dance", stood && danced && !Dances(ghost), $"its ghost here: {(stood ? "stood" : "did not stand")}, {(danced ? "danced" : "never danced")}, then {ghost.fsm.currentStateName}");
            yield return Wait(SettleSec);
            Diagnostics.SyncRecorder.StepOver(TappedDance);
            yield return Rise();

            yield return Wait(SettleSec);
            Order("friend");
            yield return Until("guest-waits", LimitSec, () => GuestSays() == "none");
            _hearts = 0;
            _ofFriend = true;
            LetDie(0);
            yield return Until("own-ghost-here", LimitSec, () => Spectate.GhostOf(0) != null);
            yield return Until("guest-sees-the-ghost", LimitSec, () => GuestSays() == "0");
            yield return Wait(SettleSec);
            _hostEmotes = true;
            yield return Within(LimitSec, () => _hearts == 1 && GuestSays() == "1");
            yield return Wait(SettleSec);
            Check("heart-of-a-friends-ghost", _hearts == 1 && GuestSays() == "1", $"{_hearts} on the host, guest: {GuestSays()}");

            GameUI.TogglePause();
            yield return Until("own-menu-open", LimitSec, () => GameUI.pauseMenu.paused);
            _hostEmotes = true;
            yield return Within(LimitSec, () => !_hostEmotes);
            yield return Wait(SettleSec);
            int behind = _hearts;
            yield return Until("own-menu-closed", LimitSec, () =>
            {
                if (GameUI.pauseMenu.gameObject.activeSelf) GameUI.TogglePause(); // does nothing before the menu has the focus
                return !GameUI.pauseMenu.gameObject.activeSelf;
            });
            yield return Wait(SettleSec);
            _hostEmotes = true; // that such a press works without the menu
            yield return Within(LimitSec, () => _hearts == behind + 1 && GuestSays() == "2");
            yield return Wait(SettleSec);
            Check("ghost-behind-the-menu", behind == 1 && _hearts == 2 && GuestSays() == "2", $"{behind} behind the menu, then {_hearts} on the host, guest: {GuestSays()}");

            // The host's ghost dances, and the guest lets its copy begin anew long after the press.
            Order("friend-dances");
            _hostDances = true;
            yield return Within(LimitSec, () => GuestSays() == "dances");
            Check("dance-of-a-friends-late-ghost", GuestSays() == "dances" && Dances(Spectate.GhostOf(0)), $"here {Spectate.GhostOf(0)?.fsm.currentStateName}, its copy on the guest, begun anew: {GuestSays()}");
            // As for somebody who joins in the middle of the dance: nothing that was told of it before is left.
            Order("friend-forgotten");
            yield return Within(LimitSec, () => GuestSays() == "stood, dances");
            Check("friends-dance-told-again", GuestSays() == "stood, dances" && Dances(Spectate.GhostOf(0)), $"here {Spectate.GhostOf(0)?.fsm.currentStateName}, its copy on the guest, which had forgotten the dance: {GuestSays()}");
            Order("friend-stands");
            _hostDances = false;
            yield return Within(LimitSec, () => GuestSays() == "stands");
            Check("friends-dance-ends", GuestSays() == "stands" && !Dances(Spectate.GhostOf(0)), $"here {Spectate.GhostOf(0)?.fsm.currentStateName}, its copy on the guest: {GuestSays()}");
            yield return Rise(0);
            yield return Within(LimitSec, () => !Wizard(0).IsDead && IsFree(Wizard(0)));
            yield return CastOfTheLastMoment(false);
            yield return Rise();
            yield return Within(LimitSec, () => !Wizard(Guest).IsDead && IsFree(Wizard(Guest)));
            yield return CastOfTheLastMoment(true);
            yield return Rise();
        }

        private const string Orb = "UseFireOrbBasic";
        private const int MeetsFor = 3; // frames. The orb leaves the hand five after the press: near enough for the game's own look at the inputs to be unsure (UnfiredShots.NearInputs)
        private static bool _lastMoment;
        private const int HitchMs = 150, ManyInputs = 7, HitchFrames = 20; // more than NeverCast takes for one cast's time
        private static int _metFor, _inputsBetween;
        private static ushort _pressBefore;
        private static bool _hitch, _lastIsPatched;

        private const float LastSec = 10f;

        private IEnumerator CastOfTheLastMoment(bool hitch)
        {
            string Name = hitch ? "cast-in-a-hitch" : "cast-of-the-last-moment";
            if (Versus && !_stuns) yield return Bell();
            Order("orb");
            yield return Within(LastSec, () => GuestSays() == "ready" && Wizard(Guest).assignedSkills[0]?.skillID == Orb && IsFree(Wizard(Guest)));
            if (GuestSays() != "ready")
            {
                Test.Fail(Name, "the guest did not get the orb, so nothing was tested");
                yield break;
            }
            if (!_lastIsPatched)
            {
                _lastIsPatched = true;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Update)), prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(MeetsThePress)) { priority = Priority.First });
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.TransitionToSkill)), prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(CastsNothing)) { priority = Priority.First });
            }
            Diagnostics.SyncRecorder.EndFile(); // the host's wizard is kept from casting, so this cast is on one screen only on purpose
            _metFor = _inputsBetween = 0;
            _hitch = hitch;
            _pressBefore = NetManager.LastPress(Guest, 0);
            _lastMoment = true;
            Order("last");
            yield return Within(LastSec, () => !_lastMoment);
            bool came = !_lastMoment;
            _lastMoment = false;
            ushort press = NetManager.LastPress(Guest, 0);
            yield return Wait(2f * SettleSec);
            bool cast = AttackDice.LastCast(Guest, 0).Press == press;
            Order("left");
            yield return Within(LastSec, () => GuestSays().Split(',').Length == 2);
            string[] said = GuestSays().Split(',');
            int thrown = 0, back = 0;
            bool read = said.Length == 2 && int.TryParse(said[0], out thrown) && int.TryParse(said[1], out back);
            string both = $"the host's wizard {(cast ? "cast it" : "never cast it")}, the guest threw {thrown} and took back {back}";
            if (hitch) both += $", {_inputsBetween} inputs lay between the press and the end";
            if (!came || cast || !read || thrown == 0 || hitch && _inputsBetween < ManyInputs) Test.Fail(Name, $"{(came ? "" : "no press came; ")}nothing was tested: {both}");
            else Check(Name, thrown > 0 && back == thrown, both);
        }

        // Host, before the mod's own look at the input of this frame.
        private static void MeetsThePress(Player __instance)
        {
            if (!_lastMoment || __instance != Wizard(Guest) || NetManager.LastPress(Guest, 0) == _pressBefore) return;
            _metFor++;
            if (_hitch && _metFor == 1) LaneLink.Nap(HitchMs);
            // What waited is read up to the next press or release in each frame (PressQueue), so it takes a few (cut-cast-versus 2026-12-30_15-20-18: 2 inputs in the first).
            _inputsBetween = (short)(PlayerStateSync.InputMetBy(Guest) - NetManager.LastPress(Guest, 0));
            if (_hitch ? _inputsBetween < ManyInputs && _metFor <= HitchFrames : _metFor <= MeetsFor) return;
            _lastMoment = false;
            if (_hitsAtLast) Blow(false);
            else LetDie(Guest);
        }

        private static bool _hitsAtLast;

        private static bool CastsNothing(Player __instance, ref bool __result)
        {
            if (!_lastMoment || __instance != Wizard(Guest)) return true;
            Diagnostics.SyncRecorder.StepApart("the host's wizard meets a press and does not cast before it dies or is hit");
            __result = false;
            return false;
        }

        // The press and the news of the fall reach the guest in one frame, the first after its standstill.
        private IEnumerator FallAsItCasts()
        {
            Diagnostics.SyncRecorder.EndFile(); // the guest's screen stands still on purpose
            int fell = 0, begun = 0, met = 0;
            for (int i = 0; i < Falls; i++)
            {
                if (Versus) yield return Bell();
                yield return Within(FallStepSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                yield return Wait(SettleSec);
                int before = _hostFell;
                Order("arm");
                Order("sleep");
                yield return Within(FallStepSec, () => GuestSays() != "");
                _hostSwings = true;
                yield return Within(FallStepSec, () => _hostFell > before);
                _hostSwings = false;
                fell += _hostFell - before;
                yield return Wait(NapSec + SettleSec);
                Order("woke");
                yield return Within(FallStepSec, () => GuestSays() != "");
                string[] said = GuestSays().Split(',');
                if (said.Length != 2) continue;
                begun += int.Parse(said[0]);
                met += int.Parse(said[1]);
            }
            Check("cast-before-the-fall", fell == Falls && begun == fell && met > 0, $"the host's wizard fell {fell} times as it swung, {begun} of the swings began on the guest's screen, {met} news of a fall waited");
        }

        private const float FallStepSec = 5f;
        private const float NapSec = 1f; // longer than the line, shorter than what makes a press old
        private int _hostFell, _swungBefore, _waitedBefore, _copySwings;
        private bool _hostSwings, _napDue;
        private Player? _copy;

        private const float RanOn = 3f, SameSpot = 0.5f;
        private static int _runsOn = -1; // the slot of the wizard that does
        private static float _fellOff = -1f;

        // Guest: the wizard has run on in a slow picture as its fall begins.
        private static void RunsOn(Player ___parent)
        {
            if (___parent.playerID == _runsOn) HostPlaces.PutQuietly(___parent, PlayerStateSync.LastStreamPos[_runsOn] + RanOn * Vector2.right);
        }

        private static void FellThere(Player ___parent)
        {
            if (___parent.playerID != _runsOn) return;
            _fellOff = Vector2.Distance(___parent.transform.position, PlayerStateSync.LastStreamPos[_runsOn]);
            _runsOn = -1;
        }

        private IEnumerator FallFurtherOn()
        {
            foreach (int slot in new[] { 0, Guest })
            {
                if (Versus) yield return Bell();
                yield return Until("both-stand", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                yield return Wait(SettleSec);
                Order(slot == 0 ? "runs-on" : "runs-on-own");
                yield return Until("the-guest-waits", LimitSec, () => GuestSays() == "waits");
                OwnActionPrediction.LetFall(Wizard(slot));
                yield return Wait(SettleSec);
                Order("fell-off");
                yield return Within(LimitSec, () => GuestSays() != "");
                bool fell = float.TryParse(GuestSays(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float off) && off >= 0f;
                Check(slot == 0 ? "falls-where-the-host-fell" : "own-falls-where-the-host-fell", fell && off <= SameSpot,
                    fell ? $"the wizard of slot {slot} ran {RanOn} units on and began its fall {off:F2} from where the host's fell, at most {SameSpot}" : "nothing was tested: it never fell");
            }
        }

        // Host, at the end of the frame in which its wizard began the swing.
        public new void Tick(float now)
        {
            if (_napDue)
            {
                _napDue = false;
                LaneLink.Nap((int)(NapSec * 1000f));
            }
            base.Tick(now);
            if (!_hostSwings || Wizard(0) == null || !ReferenceEquals(Wizard(0).fsm.currentState, Wizard(0).assignedSkills[0])) return;
            _hostSwings = false;
            _hostFell++;
            OwnActionPrediction.LetFall(Wizard(0));
        }

        private InputState PollHost()
        {
            var state = new InputState();
            if (GameController.playerScripts == null || Wizard(0) == null) return state;
            float now = Time.unscaledTime;
            if (_turnFires) state.AimVector = _ways.Count == 0 ? Vector2.up : Vector2.left;
            if (_down >= 0)
            {
                bool held = now < _next;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(InputCapture.GameplayActions[_down]);
                if (!held) _down = -1;
                return state;
            }
            if (_turnFires)
            {
                if (_turnPressed || !IsFree(Wizard(0))) return state;
                _turnPressed = true;
                Press(state, VolleySlot, now);
                return state;
            }
            state.AimVector = Vector2.up;
            if (Leaping(state, now)) return state;
            if (_hostDances || _dancing)
            {
                HoldDance(state, _hostDances);
                return state;
            }
            if (_hostSwings && now >= _next && IsFree(Wizard(0))) Press(state, 0, now);
            if (_hostEmotes)
            {
                _hostEmotes = false;
                Press(state, 0, now);
            }
            return state;
        }

        private IEnumerator Hit(bool freezes)
        {
            Blow(freezes);
            // The game stuns at once, but freezes at the beginning of the wizard's next frame.
            string wanted = freezes ? "Frozen" : "Hurt";
            yield return Within(LandSec, () => Wizard(Guest).fsm.currentStateName == wanted);
            string state = Wizard(Guest).fsm.currentStateName;
            Check(freezes ? "freeze-lands" : "stun-lands", state == wanted, state);
        }

        private static void Blow(bool freezes, int slot = Guest)
        {
            var attacker = Wizard(slot == 0 ? Guest : 0);
            Wizard(slot).health.TakeDamage(new AttackInfo
            {
                entity = attacker, skillCategory = attacker.skillCategory, skillID = "Test", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                attackerPosition = attacker.transform.position, knockbackVector = Vector2.down, showDamageNumber = true,
                elementType = freezes ? ElementType.Water : ElementType.Neutral, freezeChance = freezes ? 1e6f : 0f, freezeDuration = 1f
            }, attacker, true);
        }

        private static void Kill() => LetDie(Guest);

        private static void LetDie(int slot)
        {
            var wizard = Wizard(slot);
            wizard.health.CurrentHealthValue = 0;
            wizard.fsm.ChangeState("Dead");
        }

        private const float FurtherOn = 3f, SamePlace = 0.5f;
        private static string _begins = "";  // what the guest waits for: a flight, ice, the way back out of a pit
        private static int _beginsFor = -1;  // of the wizard in this slot
        private static Vector2 _stoodAt;     // before it was moved
        private static float _beganOff = -1f;
        private static bool _wasMoved;
        private static Vector2 _restedAt;    // as the step began: it stands there on both screens, and a fall without a pit does not take it away
        private const float BeginSec = 3f;   // a fall takes over a second before the way back begins
        private static float _askedAt;

        // Guest: the wizard has gone on. It stands on both screens, so its place before that is the host's.
        private static void GoesOn(Player wizard, string what)
        {
            if (_begins != what || wizard == null || wizard.playerID != _beginsFor || _wasMoved) return;
            _wasMoved = true;
            // The news of the host's flight can have drawn a copy that still falls along already (cut-cast-versus 2026-12-31_21-45-04: 0.44).
            _stoodAt = what == "return" ? _restedAt : (Vector2)wizard.transform.position;
            HostPlaces.PutQuietly(wizard, _stoodAt + FurtherOn * Vector2.right);
        }

        private static void PullComes(byte[] __1)
        {
            if (_beginsFor >= 0 && __1[0] == _beginsFor) GoesOn(GameController.playerScripts[_beginsFor], "flight");
        }

        private static void WayBackBegins(Player __instance)
        {
            if (__instance.fsm.currentStateName == "Fall") GoesOn(__instance, "return");
        }

        // ---- ice in a leap ----

        // The first stands in the air for half a second and then flies 6 units in 0.1 s. Not as a signature: that begins with a time in which no blow touches the wizard (Player.HandleOverdrive).
        private const string Slam = "UseWindSlam";
        private static readonly string[] Leaps = { Slam, "UseFlameLeap" };
        private const int LeapTries = 3;
        private const float LeapRoom = 7f, Beside = 5f, Taken = 0.3f, SamePlaceAfter = 0.5f;
        private const float Onward = 1.5f;        // so far it is at least from where the leap goes, or came from, as the blow meets it
        private static Vector2 _iceFrom, _iceTo;  // this screen: where the wizard was before the ice began, and in that same moment after it
        private static bool _iceFlew;             // it was in the middle of a leap then
        private static int _iceFor = -1;          // the wizard whose ice is awaited; -1 once it began
        private string _leap = "";                // the arcana of the one who leaps, while it is to
        private int _leaper = -1;
        private bool _rested;                     // it has its cooldowns back on this screen: each has its own clocks
        private Vector2 _leapWay;

        private static void LeapFreezes(Entity ___parent)
        {
            if (!(___parent is Player wizard) || wizard.playerID != _iceFor) return;
            _iceFrom = wizard.transform.position;
            _iceFlew = BeginPlaces.Flies(wizard);
        }

        private static void LeapIsFrozen(Entity ___parent)
        {
            if (!(___parent is Player wizard) || wizard.playerID != _iceFor) return;
            _iceTo = wizard.transform.position;
            _iceFor = -1;
        }

        private static bool IsFreeWay(Vector2 from, Vector2 way) =>
            Physics2D.CircleCast(from, 1f, way, LeapRoom, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        // The nearest place from which a leap has room, with one for the other wizard beside it.
        private static bool FindLeapRoom(Vector2 near, out Vector2 from, out Vector2 way, out Vector2 other)
        {
            var ways = new[] { Vector2.up, Vector2.right, Vector2.left, Vector2.down };
            for (float away = 0f; away <= 12f; away += 1f)
                for (int angle = 0; angle < 360; angle += away == 0f ? 360 : 30)
                {
                    from = near + away * (Vector2)(Quaternion.Euler(0f, 0f, angle) * Vector3.right);
                    if (!Globals.CheckCircle(from, 1f, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit)) continue;
                    foreach (Vector2 one in ways)
                    {
                        if (!IsFreeWay(from, one)) continue;
                        way = one;
                        foreach (Vector2 side in ways)
                        {
                            other = from + Beside * side;
                            if (side != one && Globals.CheckCircle(other, 0.6f, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit)) return true;
                        }
                    }
                }
            from = way = other = Vector2.zero;
            return false;
        }

        private static string Text(float number) => number.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        private static bool HasLeap(Player wizard, string leap) => wizard.assignedSkills[VolleySlot] is Player.SkillState has && has.skillID == leap;

        private void TakeLeap(string leap, string x, string y)
        {
            if (!_watches) WatchBeginnings();
            _watches = true;
            _iceFor = -1;
            _leap = "";
            _leapWay = new Vector2(Number(x), Number(y));
            _rested = false;
            if (_leaper != InputCapture.LocalSlot || HasLeap(Own, leap)) return;
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, VolleySlot, new RunArcana { Id = leap }); // the host lets no guest have a stronger one that it never got
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        // Each screen: its ice is awaited from now on, and the own wizard, if it is the one, presses.
        private void GoLeap(string leap)
        {
            _iceFor = _leaper;
            _iceFlew = false;
            _iceFrom = _iceTo = Vector2.zero;
            _leap = leap;
        }

        // Every frame until it is so: never in the middle of a cast.
        private bool IsReadyToLeap(string leap)
        {
            Player wizard = Wizard(_leaper);
            if (!IsFree(wizard) || !HasLeap(wizard, leap)) return false;
            if (!_rested) wizard.cooldownManager.ResetCooldowns();
            return _rested = true;
        }

        // The one who leaps has free way before it, the other stands aside. A try that finds no place or no arcana is missed and stops nothing else.
        private IEnumerator ReadyToLeap(Attempt attempt, int slot, string leap)
        {
            if (Versus) yield return Bell();
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 near = Wizard(slot).transform.position;
            if (!FindLeapRoom(near, out Vector2 from, out Vector2 way, out Vector2 other)) { attempt.Miss($"no free way of {LeapRoom} units within 12 of {near}"); yield break; }
            HostPlaces.Put(Wizard(slot == 0 ? Guest : 0), other);
            HostPlaces.Put(Wizard(slot), from);
            _leaper = slot;
            TakeLeap(leap, Text(way.x), Text(way.y));
            Order("leap-arm", slot.ToString(), leap, Text(way.x), Text(way.y));
            bool ready = false;
            yield return Within(LimitSec, () => ready = IsReadyToLeap(leap) && GuestSays() == "ready");
            if (!ready) { attempt.Miss($"no {leap} for slot {slot}: the host has it: {HasLeap(Wizard(slot), leap)}, it is {Wizard(slot).fsm.currentStateName}, the guest says \"{GuestSays()}\""); yield break; }
            yield return Wait(SettleSec);
        }

        // Its own flight says when: it is under way and still has far to go. Wind Slam hangs over its own place before that, with nowhere to go yet.
        private static bool IsOnItsWay(Player wizard, Vector2 from, string leap) => wizard.fsm.currentStateName == leap && BeginPlaces.Flies(wizard)
            && Vector2.Distance(wizard.throwScript.targetPosition, wizard.transform.position) > Onward && (leap == Slam || Vector2.Distance(from, wizard.transform.position) > Onward);

        private IEnumerator FliesOn(Attempt attempt, string name, int slot, string leap)
        {
            yield return ReadyToLeap(attempt, slot, leap);
            if (attempt.Missed != null) yield break;
            Vector2 from = Wizard(slot).transform.position;
            GoLeap(leap);
            Order("leap-go", slot.ToString(), leap);
            bool struck = false, untouchable = false;
            yield return Within(LimitSec, () =>
            {
                if (!IsOnItsWay(Wizard(slot), from, leap)) return false;
                untouchable = Wizard(slot).health.invulnerable;
                Blow(true, slot);
                return struck = true;
            });
            yield return Wait(SettleSec);
            Vector2 end = Wizard(slot).transform.position;
            bool flew = struck && _iceFor < 0 && _iceFlew && Vector2.Distance(_iceTo, end) > SamePlaceAfter;
            Order("leap-over");
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            if (!flew || said.Length != 6)
            {
                attempt.Miss($"the host's wizard was not carried on in the ice (struck: {struck}, untouchable: {untouchable}, frozen: {_iceFor < 0}, in the air: {_iceFlew}, from {from}, ice at {_iceTo}, end {end}; guest: {GuestSays()})");
                yield break;
            }
            float taken = Number(said[1]), ended = Vector2.Distance(end, new Vector2(Number(said[2]), Number(said[3]))), apart = Vector2.Distance(_iceTo, new Vector2(Number(said[4]), Number(said[5])));
            Check(name, flew && taken <= Taken && ended <= SamePlaceAfter, $"the ice moved the wizard on the guest by {taken:F2}, at most {Taken}; it was {(said[0] == "flew" ? "in its leap" : "down already")}, {apart:F2} from where the "
                + $"host's froze; the host's flew on for {Vector2.Distance(_iceTo, end):F2}, and the two ended {ended:F2} apart, at most {SamePlaceAfter}");
        }

        private IEnumerator LeapEnds(Attempt attempt, string name)
        {
            string leap = Leaps[1];
            yield return ReadyToLeap(attempt, Guest, leap);
            if (attempt.Missed != null) yield break;
            GoLeap(leap);
            Order("leap-go", Guest.ToString(), leap);
            bool flies = false;
            yield return Within(LimitSec, () => flies = GuestSays() == "flies"); // told at once, and the press is still on its way
            if (flies) Blow(true);
            yield return Wait(SettleSec);
            bool stood = _iceFor < 0 && !_iceFlew;
            Order("leap-over");
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            if (!stood || said.Length != 6 || said[0] != "flew") { attempt.Miss($"the host's wizard froze: {_iceFor < 0}, in a leap: {_iceFlew}; the guest's leapt: {flies}, guest: {GuestSays()}"); yield break; }
            float off = Vector2.Distance(_iceTo, new Vector2(Number(said[4]), Number(said[5]))), ended = Vector2.Distance(Wizard(Guest).transform.position, new Vector2(Number(said[2]), Number(said[3])));
            Check(name, said[0] == "flew" && off <= SamePlaceAfter && ended <= SamePlaceAfter, $"the leap was {Number(said[1]):F2} units away as the ice came, and it lay {off:F2} from the host's then, {ended:F2} in the end, at most {SamePlaceAfter}");
        }

        private static void IceBegins(Entity ___parent)
        {
            LeapFreezes(___parent);
            if (___parent is Player wizard) GoesOn(wizard, "ice");
        }

        private static void HasBegun(Entity ___parent)
        {
            LeapIsFrozen(___parent);
            Began(___parent as Player);
        }

        private static void FlightHasBegun(Player ___parent) => Began(___parent);

        private static void Began(Player? wizard)
        {
            if (!_wasMoved || _beganOff >= 0f || wizard == null || wizard.playerID != _beginsFor) return;
            _beganOff = Vector2.Distance(wizard.transform.position, _stoodAt);
        }

        private static void WatchBeginnings()
        {
            HarmonyMethod First(string name) => new HarmonyMethod(typeof(FallenPressProof), name) { priority = Priority.First };
            HarmonyMethod Last(string name) => new HarmonyMethod(typeof(FallenPressProof), name) { priority = Priority.Last };
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SurvivalRoomSync), "OnPull"), prefix: First(nameof(PullComes)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.RequestTeleportMoveToLocation)), prefix: First(nameof(WayBackBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity.FrozenState), nameof(Entity.FrozenState.OnEnter)), prefix: First(nameof(IceBegins)), postfix: Last(nameof(HasBegun)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), nameof(Player.PlayerTeleToLocState.OnEnter)), postfix: Last(nameof(FlightHasBegun)));
        }

        private bool _watches;

        private IEnumerator BeginsThere(string what, int slot, string check, Action begin)
        {
            if (Versus) yield return Bell();
            yield return Until("both-stand", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Wait(SettleSec);
            Order((slot == 0 ? "begins-" : "own-begins-") + what);
            yield return Until("the-guest-waits", LimitSec, () => GuestSays() == "waits");
            begin();
            yield return Wait(SettleSec);
            Order("began-off");
            yield return Within(LimitSec, () => GuestSays() != "");
            bool began = float.TryParse(GuestSays(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float off) && off >= 0f;
            Check(check, began && off <= SamePlace, began ? $"slot {slot} was put {FurtherOn} units on, and its {what} began {off:F2} from where it did on the host, at most {SamePlace}"
                : "nothing was tested: it never began");
        }

        private IEnumerator Rise(int slot = Guest)
        {
            Order("rest");
            MomentHooks.Rise(Wizard(slot));
            yield return Until("guest-stands", LimitSec, () => GuestSays() == "stands" && !Wizard(slot).IsDead);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private static bool HasVolley(Player wizard) => wizard.assignedSkills[VolleySlot] != null && wizard.assignedSkills[VolleySlot].skillID == Volley;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || Wizard(Guest) == null) return;
            _mode = order[1];
            if (isNew) _emoted = false;
            switch (order[1])
            {
                case "arm":
                    // With the same arcana in two slots, which the game never does, the press is noted for one and the cast for
                    // the other. Then the host cannot name the cast that a blow cut short.
                    if (!HasVolley(Own) || Own.assignedSkills.Count(s => s != null && s.skillID == Volley) != 1) return;
                    var charges = Own.assignedSkills[VolleySlot].cooldownRef;
                    if (!IsFree(Own) || charges.chargeCount < charges.MaxChargeCount) return;
                    _firing = false;
                    _ownBefore = LateShots.Made[Guest];
                    _hostBefore = LateShots.TakenBack[Guest];
                    Answer(order, "ready");
                    break;
                case "alone":
                    if (isNew) _letFall = 0f;
                    if (_letFall == 0f && IsFree(Wizard(0)))
                    {
                        _letFall = now;
                        Diagnostics.SyncRecorder.StepApart("the host's wizard falls");
                        OwnActionPrediction.LetFall(Wizard(0));
                    }
                    else if (_letFall > 0f && now - _letFall > FallSec) Answer(order, Wizard(0).fsm.currentStateName);
                    break;
                case "sleep":
                    if (!isNew) return;
                    if (_copy != Wizard(0))
                    {
                        var copy = _copy = Wizard(0);
                        copy.skillEnterEventHandlers += skill => { if (ReferenceEquals(skill, copy.assignedSkills[0])) _copySwings++; };
                    }
                    Diagnostics.SyncRecorder.EndFile();
                    _swungBefore = _copySwings;
                    _waitedBefore = PlayerStateSync.CastsFirst;
                    Answer(order, "asleep");
                    _napDue = true; // the host reads the answer meanwhile
                    break;
                case "runs-on":
                case "runs-on-own":
                    if (!isNew) return;
                    var enters = AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), nameof(Player.PlayerFallState.OnEnter));
                    if (order[1] == "runs-on") F4Patches.Harmony.Patch(enters, prefix: new HarmonyMethod(typeof(FallenPressProof), nameof(RunsOn)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(FallenPressProof), nameof(FellThere)));
                    _fellOff = -1f;
                    _runsOn = order[1] == "runs-on" ? 0 : Guest;
                    Answer(order, "waits");
                    break;
                case "fell-off": Answer(order, _fellOff.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)); break;
                case "woke": Answer(order, $"{_copySwings - _swungBefore},{PlayerStateSync.CastsFirst - _waitedBefore}"); break;
                case "shots": Answer(order, $"{LateShots.Made[Guest] - _ownBefore},{LateShots.TakenBack[Guest] - _hostBefore},{LateShots.StillFlying}"); break;
                case "begins-flight":
                case "begins-ice":
                case "begins-return":
                case "own-begins-flight":
                case "own-begins-ice":
                    if (!isNew) return;
                    if (!_watches) WatchBeginnings();
                    _watches = true;
                    _wasMoved = false;
                    _beganOff = -1f;
                    _beginsFor = order[1].StartsWith("own-", StringComparison.Ordinal) ? Guest : 0;
                    _begins = order[1].Substring(order[1].LastIndexOf('-') + 1);
                    _restedAt = Wizard(_beginsFor).transform.position;
                    Diagnostics.SyncRecorder.StepApart("a wizard is put further on");
                    Answer(order, "waits");
                    break;
                case "began-off":
                    if (isNew) _askedAt = now;
                    if (_beginsFor < 0 || _beganOff < 0f && now - _askedAt < BeginSec) return;
                    _begins = "";
                    _beginsFor = -1;
                    Answer(order, _beganOff.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case "leap-arm":
                    if (isNew)
                    {
                        _leaper = int.Parse(order[2]);
                        TakeLeap(order[3], order[4], order[5]);
                    }
                    if (IsReadyToLeap(order[3])) Answer(order, "ready");
                    break;
                case "leap-go":
                    if (isNew) GoLeap(order[3]);
                    if (BeginPlaces.Flies(Wizard(_leaper))) Answer(order, "flies");
                    break;
                case "leap-over":
                    if (!isNew) return;
                    _leap = "";
                    if (_iceFor >= 0) { Answer(order, "no ice"); break; }
                    Vector2 lies = Wizard(_leaper).transform.position;
                    Answer(order, string.Join(" ", new[] { _iceFlew ? "flew" : "down", Text(Vector2.Distance(_iceFrom, _iceTo)), Text(lies.x), Text(lies.y), Text(_iceTo.x), Text(_iceTo.y) }));
                    break;
                case "orb":
                    if (isNew)
                    {
                        var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        Wardrobe.Put(arcana, 0, new RunArcana { Id = Orb });
                        PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
                        PlayerConfigSync.Hurry();
                    }
                    if (Own.assignedSkills[0]?.skillID == Orb && IsFree(Own)) Answer(order, "ready");
                    break;
                case "last":
                    if (!isNew) return;
                    _firing = false;
                    _ownBefore = LateShots.ThingsMade[Guest];
                    _hostBefore = LateShots.TakenBack[Guest] + LateShots.ThingsTakenBack[Guest];
                    break;
                case "left": Answer(order, $"{LateShots.ThingsMade[Guest] - _ownBefore},{LateShots.TakenBack[Guest] + LateShots.ThingsTakenBack[Guest] - _hostBefore}"); break;
                case "faces": Answer(order, _pulledFaces == "" ? "none" : _pulledFaces.Trim()); break;
                case "dust": Answer(order, DustSoFar); break;
                case "owed":
                    if (isNew) _sides.Clear();
                    if (_sides.Count != 1) return;
                    VolleyShots.FireOwed(Guest, VolleySlot, () => _sides.Count < 2);
                    Answer(order, _sides.Count != 2 ? "none" : _sides[0] == _sides[1] ? "same" : "other");
                    break;
                case "turned-arm":
                    if (isNew)
                    {
                        _ways.Clear();
                        _turnLate = false;
                        _madeUp = 0;
                        Answer(order, "ready");
                    }
                    if (_turnLate || _ways.Count != 1 || !(Wizard(0).fsm.currentState is Player.ShootFireArc late)) return;
                    _turnLate = true;
                    Diagnostics.SyncRecorder.StepApart("the copy of the host's wizard fires its second arc late");
                    ChaosStopwatch.ReduceTimeRemaining(late.shotStopwatchID, -TurnedLateSec);
                    break;
                case "turned-says":
                    Answer(order, _ways.Count < 2 ? $"{_madeUp} {_ways.Count}" : $"{_madeUp} {_ways.Count} {Text(_ways[1].x)} {Text(_ways[1].y)}");
                    break;
                case "swing":
                    if (isNew) _hearts = 0;
                    Answer(order, Own.IsDead ? "fallen" : "swinging");
                    break;
                case "emote": Answer(order, _hearts.ToString()); break;
                case "ghost":
                    if (Spectate.GhostOf(Guest) is Ghost own && own != null && own.fsm?.currentStateName == "Idle") Answer(order, "here");
                    break;
                case "dance":
                    if (isNew) _dances = true;
                    Answer(order, Dances(Spectate.GhostOf(Guest)) ? "dances" : "waits");
                    break;
                case "still":
                    _dances = false;
                    if (!Dances(Spectate.GhostOf(Guest))) Answer(order, "still");
                    break;
                case "friend":
                    if (isNew) _hearts = 0;
                    _ofFriend = true;
                    Answer(order, Spectate.GhostOf(0) == null ? "none" : _hearts.ToString());
                    break;
                case "friend-dances":
                    if (isNew)
                    {
                        _begunAnew = false;
                        _copyDancesFrom = 0f;
                    }
                    var copyOfHosts = Spectate.GhostOf(0);
                    bool copyDances = Dances(copyOfHosts);
                    if (_begunAnew) Answer(order, copyDances ? "dances" : "stands");
                    else if (!copyDances) _copyDancesFrom = 0f;
                    else if (_copyDancesFrom == 0f) _copyDancesFrom = now;
                    else if (now - _copyDancesFrom > SettleSec)
                    {
                        Diagnostics.SyncRecorder.StepApart(DanceStops, more: "cos/Hum"); // each beginning of the copy's dance shows it anew
                        copyOfHosts!.fsm.ChangeState("Idle");
                        _begunAnew = !Dances(copyOfHosts); // its next update asks for the button again
                    }
                    break;
                case "friend-forgotten":
                    if (isNew)
                    {
                        Diagnostics.SyncRecorder.StepApart(DanceForgotten, more: "cos/Hum");
                        GhostEmotes.ForgetSlot(0);
                        _stood = false;
                    }
                    _stood |= !Dances(Spectate.GhostOf(0));
                    if (_stood) Answer(order, Dances(Spectate.GhostOf(0)) ? "stood, dances" : "stood");
                    break;
                case "friend-stands":
                    Diagnostics.SyncRecorder.StepOver(DanceStops);
                    Diagnostics.SyncRecorder.StepOver(DanceForgotten);
                    Answer(order, Dances(Spectate.GhostOf(0)) ? "dances" : "stands"); break;
                case "rest": if (!Own.IsDead && !Wizard(0).IsDead) Answer(order, "stands"); break;
            }
        }

        private const int DanceButton = 2; // Skill2
        private const string DanceStops = "the host's ghost stops its dance", DanceForgotten = "the host's ghost forgets its dance", TappedDance = "the host alone hears of a tapped dance";
        private bool _dances, _hostDances, _dancing; // guest, host: is to hold it; holds it
        private bool _stood;           // guest: the copy of the host's ghost did, after it had forgotten the dance
        private bool _begunAnew;       // guest: the copy of the host's ghost
        private float _copyDancesFrom; // 0: it does not

        private static bool Dances(Ghost? ghost) => ghost != null && ghost.fsm != null && ghost.fsm.currentStateName == "Dance";

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_down >= 0)
            {
                bool held = now < _next;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(InputCapture.GameplayActions[_down]);
                if (held) return state;
                _down = -1;
                _next = now + PauseSec;
                return state;
            }
            if (GameController.playerScripts == null || Own == null || now < _next) return state; // none before the first room
            state.AimVector = Vector2.up;
            if (Leaping(state, now)) return state;
            if (_dances || _dancing)
            {
                HoldDance(state, _dances);
                return state;
            }
            if ((_mode == "fire" || _mode == "owed") && !_firing && IsFree(Own))
            {
                _firing = true;
                Press(state, VolleySlot, now);
            }
            else if (_mode == "last" && !_firing && IsFree(Own))
            {
                _firing = true;
                Press(state, 0, now);
            }
            else if (_mode == "swing" && !Own.IsDead) Press(state, 0, now);
            else if (_mode == "emote" && !_emoted && Spectate.GhostOf(Guest) != null)
            {
                _emoted = true;
                Press(state, 0, now);
            }
            return state;
        }

        // Both screens: the own wizard's one press.
        private bool Leaping(InputState state, float now)
        {
            if (_leaper < 0) return false;
            state.AimVector = _leapWay;
            if (_leaper != InputCapture.LocalSlot || _leap == "" || !IsFree(Wizard(_leaper))) return true;
            _leap = "";
            Press(state, VolleySlot, now);
            return true;
        }

        private void HoldDance(InputState state, bool on)
        {
            string button = InputCapture.GameplayActions[DanceButton];
            if (on && !_dancing) state.PressedButtons.Add(button);
            (on ? state.HeldButtons : state.ReleasedButtons).Add(button);
            _dancing = on;
        }

        private void Press(InputState state, int skill, float now)
        {
            string button = InputCapture.GameplayActions[skill];
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = skill;
            _next = now + TapSec;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif

#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Steps of stun-edge and stun-edge-versus: the first guest throws the darts of its basic arcana (soak-versus-4p 2026-12-29_22-02-09, 1244.4 s).
    //   basic-uncast     The host keeps the press back until both darts of the cast fly on its player's screen, and hits the wizard, which stands free there. As the stun begins the game
    //                    breaks the newest dart itself (AirDartBasic.OnExit), the mod the other. With one dart out there was nothing for the mod to do, and a broken dart is there for
    //                    0.25 s more (AirDart.ResetProjectile): both were taken for faults (stun-edge 2026-12-30_10-39-31, -versus 10-42-46). So each dart is watched, see DartSeen,
    //                    and a lap in which one struck something before the blow, or only one was out, is played again.
    //   basic-uncast-touch, basic-cast-touch     The same with Shock Touch, whose ball of lightning hums on for a second where it struck (soak-versus-4p 2026-12-29_22-02-09, 1676.3 s).
    //   basic-cast       Its counterpart: the host's wizard threw them too and has just ended its cast as it is hit. Not one goes out.
    // Without the fix: in WizardHitSync.cs, GuestReceive, leave out the line with TakeUncastBasics. Expected then: basic-uncast and basic-uncast-touch fail: a dart, and the ball, are there for longer than the stun allows.
    //   basic-twice-touch   Its player holds the button. The second strike hums on the host's screen as two blows meet the wizard, a frame apart: the first names that strike, the second finds
    //                    the wizard stunned. The guest's stays too. Without the fix: in Network/NeverCast.cs, WasNamed, "false &&" first: one ball is taken back (versus-match-lightning
    //                    2026-12-31_12-49-54, 109.6 s).
    internal sealed partial class StunEdgeProof
    {
        private const string Darts = "AirDartBasic", Touch = "ShockTouchBasic", BasicGive = "basic-give", BasicThrow = "basic-throw", BasicOver = "basic-over";

        private const string Twice = "basic-twice-touch";
        private const float TwiceSec = 0.13f; // two strikes of Shock Touch are 0.1 s apart, and there shall be no third
        // By the inputs the strike seems never to have begun if it began at most six of them before: not in every lap, so it is played more often.
        private const int TwiceLaps = 5, TwiceMost = 8;
        private const int DartsOfACast = 2, MostLaps = 3; // the first blow of the combo throws two
        private int _dartsMade, _dartsBack, _dartsThrown;
        private float _dazedAt;
        private string _basicBefore = "";

        private static bool IsTouch(string step) => step.EndsWith("-touch", System.StringComparison.Ordinal);
        private float _ballSec; // how long the ball of Shock Touch was still there after the stun had begun
        private const float LongerSec = 0.1f; // a frame or two are no matter

        // Guests: one dart of the first guest's wizard, from its throw until it breaks.
        private sealed class DartSeen
        {
            internal AirDart? It;
            internal ushort Press;
            internal int Cast;
            internal float At, Ended; // 0: it still flies
            internal string By = "";
        }

        private const string ByTheMod = "the mod: the host never cast it", ByTheGame = "the game: the newest one as the stun began", ByItself = "itself: it struck something";
        private static readonly List<DartSeen> _darts = new List<DartSeen>();
        private static bool _watchesDarts, _dartsLeave;

        private static void DartThrown(Player.AirDartBasic __instance, AirDart ___currentAD)
        {
            if (!ReferenceEquals(__instance.parent, Wizard(Guest)) || ___currentAD == null) return;
            var cast = AttackDice.LastCast(Guest, Swing);
            _darts.Add(new DartSeen { It = ___currentAD, Press = cast.Press, Cast = cast.Number, At = Time.unscaledTime });
        }

        private static void DartsLeave() => _dartsLeave = true;
        private static void DartsLeft() => _dartsLeave = false;

        private static void DartBreaks(AirDart __instance, bool ___destroyQueued)
        {
            if (___destroyQueued) return;
            var dart = _darts.Find(one => ReferenceEquals(one.It, __instance));
            if (dart == null || dart.Ended > 0f) return;
            dart.Ended = Time.unscaledTime;
            dart.By = ShotTakeBack.IsEnding(__instance) ? ByTheMod : _dartsLeave ? ByTheGame : ByItself;
        }

        private void WatchDarts()
        {
            _darts.Clear();
            if (_watchesDarts || Test.IsHostRole) return;
            _watchesDarts = true; // not sooner: the game's types are ready now
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.AirDartBasic), nameof(Player.AirDartBasic.CreateAirDart)), postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(DartThrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.AirDartBasic), nameof(Player.AirDartBasic.OnExit)),
                prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(DartsLeave)), postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(DartsLeft)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirDart), nameof(AirDart.ResetProjectile)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(DartBreaks)));
        }

        // thrown before the stun; broken by the mod; by the game; struck something before anybody could break it; flew on after the stun began. Each dart has a line in the log.
        private string DartsTold(string step)
        {
            int thrown = 0, byMod = 0, byGame = 0, before = 0, late = 0;
            foreach (var dart in _darts)
            {
                bool counts = _dazedAt > 0f && dart.At <= _dazedAt;
                float after = (dart.Ended > 0f ? dart.Ended : Time.unscaledTime) - _dazedAt;
                Plugin.Log.LogInfo($"[AUTOTEST] {step}: a dart of press {dart.Press}, cast {dart.Cast}, thrown {(_dazedAt - dart.At) * 1000f:F0} ms before the stun; "
                    + (dart.Ended > 0f ? $"broken {after * 1000f:F0} ms after it began, by {dart.By}" : dart.It == null ? "destroyed without breaking" : "it still flies"));
                if (!counts) continue; // what comes after the stun is another cast
                thrown++;
                if (dart.Ended > 0f && dart.By == ByTheMod) byMod++;
                if (dart.Ended > 0f && dart.By == ByTheGame) byGame++;
                if (dart.Ended > 0f && dart.By == ByItself && after <= LongerSec) before++;
                else if (after > LongerSec) late++;
            }
            return $"{thrown};{byMod};{byGame};{before};{late}";
        }

        private static int[] Numbers(string said) => said.Split(';').Select(n => int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out int one) ? one : -1).ToArray();

        private IEnumerator PlayBasic()
        {
            IntoTheOpen(); // two darts need room to fly
            yield return Wait(SettleSec);
            var wizard = Wizard(Guest);
            foreach (string name in new[] { "basic-uncast", "basic-cast", "basic-uncast-touch", "basic-cast-touch" })
            {
                bool isCast = name.StartsWith("basic-cast", System.StringComparison.Ordinal);
                for (int lap = 1; lap <= MostLaps; lap++)
                {
                    yield return Within(LimitSec, () => IsFree(wizard));
                    Order("arm"); // a new number
                    Order(BasicGive, IsTouch(name) ? Touch : Darts);
                    yield return Within(LimitSec, () => AllSay("ready"));
                    bool ready = AllSay("ready");
                    Strike(); // both screens count from a blow on
                    yield return Wait(2f * SettleSec);
                    yield return Within(LimitSec, () => IsFree(wizard));
                    int before = LateShots.ThingsMade[Guest];
                    _pressCameAt = 0f;
                    if (!isCast) _keeps = Blitz; // hits it as the press goes on
                    Order(BasicThrow, name);
                    if (isCast)
                    {
                        yield return Within(LimitSec, () => ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Swing]));
                        yield return Within(LimitSec, () => IsFree(wizard));
                        Strike();
                    }
                    else yield return Within(LimitSec, () => _keeps == "");
                    bool came = _keeps == "";
                    _keeps = "";
                    int there = LateShots.ThingsMade[Guest] - before;
                    yield return Wait(SettleSec);
                    Order(BasicOver, name);
                    yield return Within(LimitSec, () => AllAnswer);
                    int[] own = Numbers(GuestSays());
                    bool played = ready && came && (there > 0) == isCast;
                    string how = $"{(ready ? "" : "not ready; ")}{(came ? "" : "no press came; ")}lap {lap}, thrown on the host at the blow: {there}; ";
                    if (IsTouch(name))
                    {
                        Check(name, played && own.Length == 3 && own[0] > 0 && own[1] == (isCast ? 0 : own[0]) && own[2] == (isCast ? 1 : 0),
                            how + $"on its player's screen balls by then;taken back;still there: {GuestSays()}");
                        break;
                    }
                    // A dart that flew on is a fault in any lap. One that struck something before the blow, or a second that was not out yet, leaves nothing to take back.
                    bool told = played && own.Length == 5, flewOn = told && !isCast && own[4] > 0;
                    bool proves = told && own[0] > 0 && (isCast || own[0] >= DartsOfACast && own[3] == 0);
                    if (!proves && !flewOn && lap < MostLaps) continue;
                    Check(name, proves && !flewOn && (isCast ? own[1] == 0 : own[1] > 0 && own[1] + own[2] == own[0]),
                        how + $"on its player's screen thrown by then;broken by the mod;by the game;struck something before;flew on: {GuestSays()}");
                    break;
                }
            }
            Order("arm");
            Order(BasicGive, "");
            yield return Within(LimitSec, () => AllSay("ready"));
        }

        private IEnumerator PlayTwice()
        {
            IntoTheOpen();
            yield return Wait(SettleSec);
            var wizard = Wizard(Guest);
            int proven = 0;
            string wrong = "", all = "";
            for (int lap = 1; lap <= TwiceMost && proven < TwiceLaps; lap++)
            {
                yield return Within(LimitSec, () => IsFree(wizard));
                Order("arm"); // a new number
                Order(BasicGive, Touch);
                yield return Within(LimitSec, () => AllSay("ready"));
                bool ready = AllSay("ready");
                Strike(); // both screens count from a blow on
                yield return Wait(2f * SettleSec);
                yield return Within(LimitSec, () => IsFree(wizard));
                int before = LateShots.ThingsMade[Guest];
                Order(BasicThrow, Twice);
                bool Second() => LateShots.ThingsMade[Guest] - before == 2 && ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Swing]);
                yield return Within(LimitSec, Second);
                bool came = Second();
                Strike();
                if (wizard.fsm.currentStateName != "Hurt") yield return null;
                bool stunned = wizard.fsm.currentStateName == "Hurt";
                Strike();
                yield return Wait(SettleSec);
                Order(BasicOver, Twice);
                yield return Within(LimitSec, () => AllAnswer);
                int[] own = Numbers(GuestSays());
                // A third strike there is one that the host's never began: that one goes, and rightly.
                bool proves = ready && came && stunned && own.Length == 3 && own[0] == 2;
                all += $"{(proves ? "" : "not counted, ")}ready={ready}, two strikes on the host={came}, stunned at the second blow={stunned}, {GuestSays()}; ";
                if (!proves) continue;
                proven++;
                if (own[1] != 0) wrong += $"lap {lap}: {own[1]} taken back; ";
            }
            Check(Twice, wrong == "" && proven == TwiceLaps, $"{(proven == 0 ? "nothing was tested: " : wrong)}{proven} of {TwiceLaps} laps count; each: on its player's screen balls by then;taken back;still there: {all}");
            Order("arm");
            Order(BasicGive, "");
            yield return Within(LimitSec, () => AllSay("ready"));
        }

        // True: the order was one of this step.
        private bool ObeyBasic(string[] order, bool isNew, float now)
        {
            if (order[1] != BasicGive && order[1] != BasicThrow && order[1] != BasicOver) return false;
            var wizard = Wizard(Guest);
            bool mine = InputCapture.LocalSlot == Guest, stunned = wizard.fsm.currentStateName == "Hurt";
            if (isNew) _hostAnswer = "";
            switch (order[1])
            {
                case BasicGive:
                    if (isNew && order[2] != "") _basicBefore = _basicBefore != "" ? _basicBefore : PlayerConfigSync.ArcanaOf(wizard.assignedSkills[Swing]).Id;
                    var wanted = new RunArcana { Id = order[2] != "" ? order[2] : _basicBefore };
                    if (isNew && mine && !PlayerConfigSync.Is(wizard.assignedSkills[Swing], wanted))
                    {
                        var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        arcana[Swing] = wanted;
                        PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
                        PlayerConfigSync.Hurry();
                    }
                    if (IsFree(wizard) && PlayerConfigSync.Is(wizard.assignedSkills[Swing], wanted)) Answer(order, "ready");
                    break;
                case BasicThrow:
                    if (isNew)
                    {
                        _dartsMade = LateShots.ThingsMade[Guest];
                        _dartsBack = LateShots.ThingsTakenBack[Guest];
                        _dazedAt = 0f;
                        WatchDarts();
                        _ballSec = 0f;
                        _dartsThrown = -1;
                        _button = Swing;
                        _tapSec = order[2] == Twice ? TwiceSec : TapSec;
                        _swing = mine;
                    }
                    if (!stunned && _dartsThrown < 0 && LateShots.ThingsMade[Guest] - _dartsMade >= (IsTouch(order[2]) ? 1 : DartsOfACast)) Answer(order, "has it");
                    if (IsTouch(order[2]) && _dartsThrown >= 0 && SceneThings.All<ShockTouchObject>().Any()) _ballSec += Time.unscaledDeltaTime;
                    if (stunned && _dazedAt == 0f) _dazedAt = now;
                    if (stunned && _dartsThrown < 0) _dartsThrown = LateShots.ThingsMade[Guest] - _dartsMade; // what comes after the stun is another cast
                    break;
                case BasicOver:
                    if (!isNew) break;
                    _swing = false;
                    AnswerNow(order, IsTouch(order[2]) ? $"{_dartsThrown};{LateShots.ThingsTakenBack[Guest] - _dartsBack};{(_ballSec > LongerSec ? 1 : 0)}" : DartsTold(order[2]));
                    break;
            }
            return true;
        }
    }
}
#endif

#if DEBUG
using System.Collections;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A step of stun-edge and stun-edge-versus: the first guest dashes, and then lunges, and the host leaves the press out as an old one, as after a standstill of its game.
    // No blow comes. It answers only once the cast is over on the guest's screen, so that there the wizard has come all the way.
    //   home-dash, home-lunge   from the moment in which the guest knows how far off it is, its wizard is back at the host's place within HomeSec. Before, it slid on for a quarter of
    //                           a second first (moments-3 2026-12-29_03-52-38, 151.9 s).
    // Without the fix: in OwnActionPrediction.cs, AnswerPresses, leave out the line with MovedAlone. Expected then: both fail, at about 0.4 s.
    // Without the fix: in PositionHistory.cs, WentAlone, return at once. Expected then: one or both fail, with 2 to 3 units instead of 4 to 6 and 0.5 to 0.8 s, for the host held the inputs back.
    internal sealed partial class StunEdgeProof
    {
        private const string Home = "home", Lunge = "UseChaosLunge";
        private const float HomeSec = 0.3f; // LedBack glides for 0.1 s, a dash's way at its fastest for 0.15
        private const float OffFrom = 1.5f, AtHome = 0.3f; // units; the first is the limit from which the wizard is put right at all

        private bool _homeCast, _homeOver;
        private float _offAt, _homeAfter, _farthest;
        private static int _homeSlot;

        private IEnumerator PlayHome()
        {
            foreach (string what in new[] { "dash", "lunge" })
            {
                yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
                IntoTheOpen();
                yield return Wait(SettleSec);
                Order("arm"); // a new number
                Order("home-give", what);
                yield return Within(LimitSec, () => AllSay("ready"));
                bool ready = AllSay("ready");
                _pressCameAt = 0f;
                _keeps = Home;
                Order(Home, what);
                yield return Within(LimitSec, () => _keeps == "");
                bool came = _keeps == "";
                _keeps = "";
                yield return Wait(2f * SettleSec);
                Order("home-over", what);
                yield return Within(LimitSec, () => AllAnswer);
                string[] own = GuestSays().Split(';');
                bool good = ready && came && _hostAnswer.StartsWith("no;") && own.Length == 3 && own[0] == "yes" && Seconds(own[1]) >= OffFrom
                    && Seconds(own[2]) >= 0f && Seconds(own[2]) <= HomeSec;
                Check("home-" + what, good, $"{(ready ? "" : "not ready; ")}{(came ? "" : "no press came; ")}cast;units off;home after (s): host {_hostAnswer}, guest {GuestSays()}");
            }
        }

        private static float Seconds(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : -1f;

        // True: the order was one of this step.
        private bool ObeyHome(string[] order, bool isNew, float now)
        {
            if (order[1] != "home-give" && order[1] != Home && order[1] != "home-over") return false;
            var wizard = Wizard(Guest);
            bool mine = InputCapture.LocalSlot == Guest, dash = order[2] == "dash";
            _homeSlot = dash ? Dash : CutSlot;
            var lunge = new RunArcana { Id = Lunge };
            var arcana = wizard.assignedSkills[_homeSlot];
            bool casts = arcana != null && ReferenceEquals(wizard.fsm.currentState, arcana);
            if (isNew) _hostAnswer = "";
            switch (order[1])
            {
                case "home-give":
                    if (isNew && mine && !dash && !PlayerConfigSync.Is(arcana, lunge)) Equip(lunge);
                    if (!IsFree(wizard) || arcana == null || !dash && !PlayerConfigSync.Is(arcana, lunge)) break;
                    wizard.cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case Home:
                    if (isNew)
                    {
                        _homeCast = _homeOver = false;
                        _offAt = _farthest = 0f;
                        _homeAfter = -1f;
                        _button = _homeSlot;
                        _tapSec = TapSec;
                        _swing = mine;
                    }
                    _homeCast |= casts;
                    _homeOver |= _homeCast && !casts;
                    if (!mine) break;
                    if (_homeOver) Answer(order, "has it");
                    float off = OwnActionPrediction.OffBy;
                    _farthest = Mathf.Max(_farthest, off);
                    if (_offAt == 0f && off > OffFrom) _offAt = now;
                    if (_offAt > 0f && _homeAfter < 0f && off <= AtHome) _homeAfter = now - _offAt;
                    break;
                case "home-over":
                    if (!isNew) break;
                    _swing = false;
                    AnswerNow(order, $"{(_homeCast ? "yes" : "no")};{_farthest.ToString("F1", CultureInfo.InvariantCulture)};{_homeAfter.ToString("F2", CultureInfo.InvariantCulture)}");
                    break;
            }
            return true;
        }
    }
}
#endif

#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One of the last steps of stun-edge and stun-edge-versus: the first guest dashes with Chaos Dash, the host hits its wizard in the first picture of that dash, and the guest
    // ends the stun at once with its signature. On its player's screen the dash went further, and the signature slows the time down on every screen.
    //   dash-signature        0.55 s of the real time after the signature began there, the own wizard is no more than half as far from the host's as when it began, in each
    //                         of three. With the fault it was so in some and not in others: only a stun of one picture keeps it away (Flight.Goes)
    //   dash-signature-apart  it was at least LeastApart units off when it began, each time, and the host's wizard cast it too. Else nothing was tested.
    // It comes before heal-in-stun, whose relic heals in place of a signature: behind it no signature came at all (2026-12-29_23-59-59).
    // The recording has ended before (StunEdgeProof.cs, Unrecorded). Seen in moments-random 2026-12-29_08-45-55, 195.9 s: 1.8 units off for 0.8 s.
    // Without the fix: in Network/Flight.cs, SignatureBegins, set nothing. Expected then: dash-signature fails, as far off as when it began. The same if Goes leaves the state out
    // (counter-proof STUNCAST5OFF), but only in laps in which the signature came less than 0.03 s after the dash.
    internal sealed partial class StunEdgeProof
    {
        private const string DashGive = "dash-give", DashCut = "dash-cut", DashCutOver = "dash-cut-over", Chaos = "ChaosDash";
        private const int DashLaps = 3;
        private const float ApartLookSec = 0.55f, LeastApart = 0.8f;
        private const int MostCloseBy = 3, DashPictureMs = 30;

        private bool _dashStruck, _dashSigns, _dashStunned;
        private float _signsAt, _apartAtFirst, _apartThen, _dashSeenAt, _afterDash;

        private IEnumerator PlayDashSignature()
        {
            var wizard = Wizard(Guest);
            Vector2 from = Open;
            var first = new List<float>();
            var then = new List<float>();
            var after = new List<string>();
            string wrong = "";
            int closeBy = 0; // tries in which the two were not apart, and which so tell nothing
            for (int i = 0; i < DashLaps + closeBy; i++)
            {
                yield return Within(LimitSec, () => IsFree(wizard));
                PlaceEverywhere(wizard, from);
                yield return Wait(SettleSec);
                Order("arm"); // a new number
                Order(DashGive);
                yield return Within(LimitSec, () =>
                {
                    wizard.OverdriveProgress = 100f;
                    return AllSay("ready");
                });
                if (!AllSay("ready")) wrong += "not ready; ";
                int before = _stopCasts;
                Order(DashCut);
                yield return Within(LimitSec, () => _dashStruck);
                if (!_dashStruck) wrong += "no dash on the host; ";
                yield return Wait(3f * SettleSec);
                if (_stopCasts != before + 1) wrong += $"{_stopCasts - before} signatures on the host ({WhyNoSignature(wizard)}); ";
                Order(DashCutOver);
                yield return Within(LimitSec, () => GuestSays() != "");
                string[] says = GuestSays().Split(' ');
                if (wrong == "" && closeBy < MostCloseBy && says.Length == 3 && Seconds(says[0]) is >= 0f and < LeastApart)
                {
                    closeBy++;
                    continue;
                }
                first.Add(Seconds(says[0]));
                then.Add(says.Length == 3 ? Seconds(says[1]) : -1f);
                after.Add(says.Length == 3 ? says[2] : "not seen");
            }
            string Told(float one) => one < 0f ? "not seen" : one.ToString("F2", CultureInfo.InvariantCulture);
            string all = string.Join(", ", first.Select((one, i) => $"{Told(one)} then {Told(then[i])}").ToArray())
                + $"; the signature came so many s after the dash: {string.Join(", ", after.ToArray())}";
            Check("dash-signature-apart", wrong == "" && first.All(one => one >= LeastApart) && then.All(one => one >= 0f),
                $"{wrong}units from the host's as its signature began, each time at least {Told(LeastApart)}, and {Told(ApartLookSec)} s later: {all}");
            Check("dash-signature", Enumerable.Range(0, DashLaps).Count(i => then[i] >= 0f && then[i] <= first[i] / 2f) >= DashLaps,
                $"units from the host's as its signature began and {Told(ApartLookSec)} s later, at most half of it: {all}");
        }

        // True: the order was one of this step.
        private bool ObeyDashSignature(string[] order, bool isNew, float now)
        {
            if (order[1] != DashGive && order[1] != DashCut && order[1] != DashCutOver) return false;
            var wizard = Wizard(Guest);
            bool mine = InputCapture.LocalSlot == Guest;
            if (isNew) _hostAnswer = "";
            var signature = wizard.assignedSkills[CutSlot];
            switch (order[1])
            {
                case DashGive:
                    var dash = new RunArcana { Id = Chaos };
                    if (isNew && mine) GiveBoth(dash);
                    if (!IsFree(wizard) || !PlayerConfigSync.Is(wizard.assignedSkills[Dash], dash) || !PlayerConfigSync.Is(signature, StopArcana(Tornado))
                        || !wizard.overdriveReady) break;
                    wizard.cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    if (Test.IsHostRole) _hostAnswer = "ready";
                    break;
                case DashCut:
                    if (isNew)
                    {
                        _dashStruck = _dashSigns = _dashStunned = false;
                        _signsAt = 0f;
                        _apartAtFirst = _apartThen = _afterDash = -1f;
                        _dashSeenAt = 0f;
                        _button = Dash;
                        _tapSec = TapSec;
                        _swingStunned = false;
                        _swing = mine;
                    }
                    if (Test.IsHostRole)
                    {
                        if (_dashStruck || !ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Dash])) break;
                        _dashStruck = true;
                        Strike();
                        break;
                    }
                    if (!mine) break;
                    // In quick pictures the two were closer: 0.67 units in one of three (2026-12-31_10-01-38, 120 a second). So the dash plays in longer pictures: the blow comes later, and they are further apart. With 16 ms two of six tries had 0.82 and 0.84 (2026-12-31_20-14).
                    // Only the dash: with the stun in them too the signature came 0.06 to 0.08 s after it, and the two had come together again, 0.61 units (2026-12-31_19-30-03).
                    _dashStunned |= wizard.fsm.currentStateName == "Hurt";
                    if (_signsAt == 0f && !_dashStunned && !isNew) LaneLink.Nap(DashPictureMs);
                    if (!_dashSigns && !_swing && !_down) // the dash is pressed and let go
                    {
                        _dashSigns = true;
                        _button = CutSlot;
                        _swing = _swingStunned = true; // as soon as it is stunned
                    }
                    float apart = Vector2.Distance(wizard.transform.position, PlayerStateSync.LastStreamPos[Guest]);
                    if (ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Dash])) _dashSeenAt = now;
                    if (_dashSigns && _signsAt == 0f && ReferenceEquals(wizard.fsm.currentState, signature))
                    {
                        _signsAt = now;
                        _apartAtFirst = apart;
                        _afterDash = now - _dashSeenAt;
                    }
                    if (_signsAt > 0f && _apartThen < 0f && now - _signsAt >= ApartLookSec) _apartThen = apart;
                    break;
                case DashCutOver:
                    if (!isNew) break;
                    _swing = _swingStunned = false;
                    Answer(order, string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F3}", _apartAtFirst, _apartThen, _afterDash));
                    break;
            }
            return true;
        }

        private static void GiveBoth(RunArcana dash)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) arcana[i].Signature = false; // there is one signature only
            Wardrobe.Put(arcana, Dash, dash);
            Wardrobe.Put(arcana, CutSlot, StopArcana(Tornado));
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }
    }
}
#endif

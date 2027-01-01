#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A step of stun-edge and stun-edge-versus: a blow throws the first guest's wizard up, with a stun of only 0.05 s, and its player holds the stick to the side from the end of
    // the stun on. 0.15 s after the end each guest looks how far that wizard is above or below the host's; how far it walked to the side does not count.
    //   short-stun        the middle one of three such blows, on each guest's screen, is at most ShortOff units.
    //   short-stun-slow   the same while the guests' pictures take 0.06 s and more until the stun is over there. At least once the host's news must have ended it before the wizard's
    //                     own frame did, or the case did not come about. At 120 pictures a second it did in none of three (2026-12-31_10-01-38), why is not known: see PlayShort.
    //   short-stun-signature   the blow has a stun of the usual length, and the guest ends it at once with its signature, which the host's wizard begins a moment later, pushed on
    //                     until then. The stun can begin and end in one picture here, before a step looks: so the shown stuns and the casts are counted, and the time runs from the cast.
    //                     A lap without a stun, without a cast on both screens or without a push fails and says which.
    //   short-was-a-push  the host's wizard went at least LeastPush units up each time, and each guest saw each stun. Else nothing was tested.
    // Without the fix: in OwnActionPrediction.cs, Correct, leave out the line with LetGoIfFree. Expected then: short-stun-slow fails for the first guest, at about two units.
    // Without the fix: in OwnActionPrediction.cs, LetGo, leave out the line with GoesOn and give no speed back in a cast. Expected then: short-stun-signature fails, at one to two units.
    // Without the fix: in Network/CopyPath.cs, TakeBack, leave out afterBlow. Expected then: short-stun fails for the other guest, at about 0.6.
    internal sealed partial class StunEdgeProof
    {
        private const string Short = "short", ShortSlow = "short-slow", ShortOver = "short-over", ShortBurst = "short-burst", NoStun = "no stun", NoCast = "no cast", TooSoon = "asked too soon";
        private const int ShortLaps = 3, ShortNapMs = 60, NapMoreMs = 16, SlowMore = 3;
        private const float ShortStun = 0.2f /* of the game's 0.25 s */, ShortPush = 30f, ShortLookSec = 0.15f, ShortOff = 0.45f, LeastPush = 0.8f;

        private bool _shortHurt;
        private float _shortFree, _shortFound;
        private int _shortStuns, _shortCasts, _shortByNews; // the counts as the lap began

        private IEnumerator PlayShort()
        {
            var wizard = Wizard(Guest);
            Vector2 from = Open;
            float least = float.MaxValue;
            bool allSeen = true;
            foreach (string how in new[] { Short, ShortSlow })
            {
                var own = new List<string>();
                var friend = new List<string>();
                int byNews = 0;
                // The case comes about by chance. If it did not in the usual laps, more follow, each with longer pictures; all of them count.
                for (int i = 0; i < ShortLaps || how == ShortSlow && byNews == 0 && i < ShortLaps + SlowMore; i++)
                {
                    yield return Within(LimitSec, () => IsFree(wizard));
                    PlaceEverywhere(wizard, from);
                    yield return Wait(SettleSec);
                    Order(how, i.ToString(), Math.Max(0, i + 1 - ShortLaps).ToString());
                    yield return Within(LimitSec, () => AllSay("ready"));
                    float before = wizard.transform.position.y;
                    Throw(wizard);
                    yield return Wait(SettleSec);
                    least = Mathf.Min(least, wizard.transform.position.y - before);
                    Order(ShortOver, i.ToString());
                    yield return Within(LimitSec, () => AllAnswer);
                    string[] says = GuestSays().Split(';');
                    own.Add(says[0]);
                    if (says.Length > 1 && says[1] == "news") byNews++;
                    friend.Add(GuestSays(Friend).Split(';')[0]);
                }
                allSeen &= own.TrueForAll(IsUnits) && friend.TrueForAll(IsUnits);
                Check(how == Short ? "short-stun" : "short-stun-slow", InTheMiddle(own) && InTheMiddle(friend) && (how == Short || byNews > 0),
                    $"units above or below the host's {ShortLookSec.ToString("F2", CultureInfo.InvariantCulture)} s after the stun: {Listed(own)} on its player's screen, "
                    + $"{Listed(friend)} on the other guest's, the middle one at most {ShortOff.ToString("F2", CultureInfo.InvariantCulture)}; the host's news ended {byNews} of {own.Count} stuns");
            }
            Check("short-was-a-push", least >= LeastPush && allSeen,
                $"the host's wizard went {least.ToString("F2", CultureInfo.InvariantCulture)} units up at least; each guest saw every stun: {(allSeen ? "yes" : "no")}");
        }

        private IEnumerator PlayShortBurst()
        {
            var wizard = Wizard(Guest);
            Vector2 from = Open;
            var own = new List<string>();
            string wrong = "";
            for (int i = 0; i < ShortLaps; i++)
            {
                yield return Within(LimitSec, () => IsFree(wizard));
                PlaceEverywhere(wizard, from);
                yield return Wait(SettleSec);
                Order("arm"); // a new number
                Order("stop-give", Tornado);
                yield return Within(LimitSec, () =>
                {
                    wizard.OverdriveProgress = 100f;
                    return AllSay("ready");
                });
                if (!AllSay("ready")) wrong += "not ready; ";
                Order(ShortBurst, i.ToString());
                yield return Within(LimitSec, () => AllSay("ready"));
                int before = _stopCasts;
                float y = wizard.transform.position.y;
                Throw(wizard, 1f);
                yield return Wait(3f * SettleSec);
                if (_stopCasts != before + 1) wrong += $"{_stopCasts - before} signatures on the host ({WhyNoSignature(wizard)}); ";
                if (wizard.transform.position.y - y < LeastPush) wrong += "it was not pushed; ";
                Order(ShortOver, i.ToString());
                yield return Within(LimitSec, () => AllAnswer);
                own.Add(GuestSays().Split(';')[0]);
            }
            Check("short-stun-signature", wrong == "" && InTheMiddle(own),
                $"{wrong}units above or below the host's {ShortLookSec.ToString("F2", CultureInfo.InvariantCulture)} s after its signature ended the stun: {Listed(own)}, the middle one at most "
                + ShortOff.ToString("F2", CultureInfo.InvariantCulture));
        }

        private static bool IsUnits(string said) => float.TryParse(said, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        // A lap that says anything but a number has tested nothing, and fails.
        private static bool InTheMiddle(List<string> all)
        {
            if (!all.TrueForAll(IsUnits)) return false;
            var sorted = all.ConvertAll(Seconds);
            sorted.Sort();
            return sorted[sorted.Count / 2] <= ShortOff;
        }

        private static string Listed(List<string> all) => string.Join(", ", all.ConvertAll(one => one == "" ? "no answer" : one).ToArray());

        private static void Throw(Player wizard, float stun = ShortStun)
        {
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StunEdge", damage = 1, canHitStun = true, hitStunDurationModifier = stun, knockbackVector = new Vector2(0f, ShortPush),
                attackerPosition = by.transform.position,
            }, by);
        }

        // True: the order was one of this step.
        private bool ObeyShort(string[] order, bool isNew, float now)
        {
            if (order[1] != Short && order[1] != ShortSlow && order[1] != ShortBurst && order[1] != ShortOver) return false;
            if (Test.IsHostRole)
            {
                AnswerNow(order, "ready");
                return true;
            }
            var wizard = Wizard(Guest);
            bool stunned = wizard.fsm.currentStateName == "Hurt", mine = InputCapture.LocalSlot == Guest;
            if (order[1] == ShortOver)
            {
                if (isNew) Answer(order, _shortFound >= 0f ? _shortFound.ToString("F2", CultureInfo.InvariantCulture) + (OwnActionPrediction.StunsEndedByNews > _shortByNews ? ";news" : ";own")
                    : !_shortHurt ? NoStun : _shortFree == 0f ? NoCast : TooSoon);
                _walks = _swing = _swingStunned = false;
                return true;
            }
            if (isNew)
            {
                _shortHurt = false;
                _shortFree = 0f;
                _shortFound = -1f;
                _wentLeft = order[2] == "1";
                _shortStuns = WizardHitSync.Stuns;
                _shortCasts = _stopCasts;
                _shortByNews = OwnActionPrediction.StunsEndedByNews;
                if (order[1] == ShortBurst)
                {
                    _button = CutSlot;
                    _tapSec = TapSec;
                    _swing = _swingStunned = mine;
                }
            }
            if (IsFree(wizard)) Answer(order, "ready");
            // Counted where the blow is shown: a stun that the signature ends begins and ends between two looks of a step.
            _shortHurt |= stunned || WizardHitSync.Stuns > _shortStuns;
            bool over = order[1] == ShortBurst ? _stopCasts > _shortCasts || !mine : !stunned;
            if (_shortHurt && over && _shortFree == 0f) _shortFree = now;
            if (mine && order[1] != ShortBurst) _walks = _shortHurt && _shortFound < 0f;
            if (_shortFree > 0f && _shortFound < 0f && now - _shortFree >= ShortLookSec)
                _shortFound = Mathf.Abs(wizard.transform.position.y - PlayerStateSync.LastStreamPos[Guest].y);
            if (order[1] == ShortSlow && _shortFree == 0f)
                LaneLink.Nap(ShortNapMs + NapMoreMs * int.Parse(order[3]));
            return true;
        }
    }
}
#endif

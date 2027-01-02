#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The end of stun-edge and stun-edge-versus: the signature is the one arcana that the game begins out of a stun, so no blow refuses it.
    //   signature-in-stun     the first guest is hit and presses its signature while it sees the stun
    //   signature-under-way   it presses, and the host hits its wizard just before it looks at that press, as when the two pass each other on the line
    //   signature-in-turn     the host has given its wizard the press, and hits it just before its turn, in which the signature begins out of the stun
    //   signature-old-blow    right after that: an ordinary cast that the host refuses without any blow. No screen may show a stun
    //   signature-in-ice      as let-go, but the blow freezes and comes while the tap's button is still down on the host: it goes up in the ice, which holds the signature back
    //                         (HeldCasts.StunGoesOn). Without the fix: let StunGoesOn begin with "return;". Expected then: signature-in-ice fails with "told no" on its player's screen.
    //   signature-refused     as under-way, but the host's meter is empty: here the blow does stop it. The other guest shows the blow first, then the signature out of that stun, then
    //                         takes it back: its wizard must be stunned as long as the host's. Its cast can begin and end within one frame, which a look once a frame does not see
    //                         (2026-12-31_20-44-18: "0 casts", green without the repair), so StateBegins listens. That game brings the order about: it keeps the press
    //                         back until the wizard is stunned (KeepPressBack), and passes over the host's word about presses until the signature has begun (KeepWordBack), as if those messages were lost.
    //   signature-let-go      the guest casts that arcana with an empty meter, then its meter fills and it taps the same arcana as its signature. The game lets a signature out of every state at
    //                         once (Player.HandleOverdrive), a Fireball too, but not out of the same arcana. The host's wizard plays that first cast slower, as after a standstill, and is still in it when
    //                         the tap's button has waited long enough (PressQueue.LoneTapMs) and goes up. Then the blow comes, so nothing can come of the press any more, though the meter is
    //                         full. The guest must hear that its cast was refused (moments-random-versus 2026-12-29_21-53-22, 81.0 s: two Ball Lightnings, the second as the signature)
    // The blows of under-way and in-turn also push the wizard: the host's slides on in its cast, and its player must see that too.
    // Without the fix: in WizardHitSync.cs, GuestReceive, leave out the line with PushInCast. Expected then: signature-under-way and signature-in-turn fail with a speed of 0 on the guest.
    // In the first three all three screens must show one cast that no stun ends, with nothing of it taken back. In the last three (refused, let-go, in-ice) the host shows none, and on
    // both guests' screens a cast that began ends in the stun.
    //   heal-in-stun          with the relic that heals instead of a signature: the first guest is hit and presses in the stun it sees. The heal shows once
    //                         on every screen, sound and light, and the stun goes on.
    // Without the fix: in MeterHeal.cs, Heals, leave out the line with SendEvent. Expected then: heal-in-stun fails with 0 sounds and 0 lights on the other guest's screen.
    // The screens differ on purpose in the last three; the recording has ended before (StunEdgeProof.cs, Unrecorded).
    //
    // Without the fix: in Network/PlayerStateSync.cs, MeetInput, leave out "&& !SignatureEndsStun(__instance)". Expected then: signature-in-stun and
    // signature-under-way fail: on its player's screen the cast is taken back (the other guest's copy can still catch up with the host's).
    // Without the fix: in WizardHitSync.cs, GuestReceive, leave out the part with Outlasts. Expected then: signature-under-way fails with "stopped" on both guests.
    // Without the fix: in WizardHitSync.cs, Describe, leave out the line with SignatureFollows. Expected then: signature-in-turn fails with 2 casts or "stopped" on the guests,
    // whenever another input came to the host between the press and the turn (mostly).
    // Without the fix: in Network/StunnedInput.cs, SomethingComesOf, leave out "&& buttonDown". Expected then: signature-let-go fails with "told no" on its player's screen.
    // Without the fix: in OwnActionPrediction.cs, leave out the line with StunAfterAll. Expected then: signature-refused fails with "went on" on its player's screen.
    // Without the fix: in Network/OutlastedBlows.cs, Refused, ask only for Blow == null, and in PlayerStateSync.cs leave out the line with
    // WizardHitSync.HostCasts. Expected then: signature-old-blow fails with "stopped" on its player's screen.
    internal sealed partial class StunEdgeProof
    {
        private const string InStun = "in-stun", UnderWay = "under-way", InTurn = "in-turn", OldBlow = "old-blow", Empty = "refused", LetGo = "let-go", InIce = "in-ice";

        private static bool _strikesInTurn, _watchesTurn; // host, signature-in-turn
        private static ushort _pressBefore;                // host, signature-let-go: the press before the one that is waited for
        private static bool _strikesWhenUp, _struckBusy;   // the same: the blow comes as soon as the button is up; the wizard was still in its first cast then
        private static bool _freezes;                      // host, signature-in-ice: that blow freezes, and comes while the button is still down
        private static bool _firstIsSlow;                  // the same: once its first cast has struck, its picture nearly stands, until the blow
        private const float FirstSpeed = 0.01f;
        private static float _upAt;                        // how far its picture was as the button was up
        private readonly List<string> _frames = new List<string>(); // the same: what changed from the first cast to the blow
        private string _frameWas = "";
        private bool _firstSeen;                           // every screen: that first cast has begun here
        private static string _upIn = "";                  // what the wizard was in then
        private const float KeepsSec = 2f;
        private bool _keepsOrder;                         // the other guest, signature-refused
        private float _keepsUntil, _togetherAt;            // the second: when press and blow went on together, 0 = not yet
        private const float ReleaseSec = 0.2f;
        private bool _hearsStates, _burstOutOfStun;       // StateBegins is put on in this game; that signature began here out of a stun
        private float _burstStunSec;                       // how long it was stunned since the order
        private bool _toldRefused;                         // guests: the host said that nothing came of the press

        private bool _burstCasts, _burstStopped, _heardInIt; // every screen: the cast has begun; a stun came after that; the refusal came while it lasted
        private float _burstSec, _burstSpeed; // the last: the greatest speed of the wizard's body in the cast
        private const float BurstPush = 10f;
        private int _burstBack;

        private static int _healSounds;
        private static bool _countsHeals;
        private readonly HashSet<int> _healLights = new HashSet<int>();
        private bool _healStunned, _healBroke; // the wizard was stunned here; it left the stun for a cast

        private static void CountHealSound(string __0)
        {
            if (__0 == "Powerup") _healSounds++;
        }

        private IEnumerator PlayMeterHeal()
        {
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
            FoundRelic.Give(Guest, OverdriveToHealth.staticID);
            Order("arm"); // a new number
            Order("stop-give", Tornado);
            yield return Within(LimitSec, () =>
            {
                Wizard(Guest).OverdriveProgress = 100f;
                return AllSay("ready");
            });
            bool ready = AllSay("ready");
            Order("heal");
            yield return Within(LimitSec, () => AllSay("watching"));
            Strike();
            yield return Wait(3f * SettleSec);
            Order("heal-over");
            yield return Within(LimitSec, () => AllAnswer);
            string[] says = { _hostAnswer, GuestSays(), GuestSays(Friend) };
            bool good = ready;
            foreach (string one in says) good &= one == "1;1;yes;no";
            Check("heal-in-stun", good, $"{(ready ? "" : "not ready; ")}sounds;lights;stunned;cast: host {says[0]}, guest {says[1]}, other guest {says[2]}");
        }

        private bool ObeyMeterHeal(string[] order, bool isNew)
        {
            if (order[1] != "heal" && order[1] != "heal-over") return false;
            var wizard = Wizard(Guest);
            if (isNew) _hostAnswer = "";
            if (order[1] == "heal-over")
            {
                _swing = _swingStunned = false;
                if (isNew) AnswerNow(order, $"{_healSounds};{_healLights.Count};{(_healStunned ? "yes" : "no")};{(_healBroke ? "yes" : "no")}");
                return true;
            }
            if (isNew)
            {
                if (!_countsHeals)
                {
                    _countsHeals = true;
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(CountHealSound)));
                }
                _healSounds = 0;
                _healLights.Clear();
                _healStunned = _healBroke = false;
                _button = CutSlot;
                _tapSec = TapSec;
                _swingStunned = true;
                _swing = InputCapture.LocalSlot == Guest;
            }
            string glow = HealthPowerup.EffectPrefab.name;
            foreach (Transform part in wizard.transform)
                if (part.name.StartsWith(glow, System.StringComparison.Ordinal)) _healLights.Add(part.GetInstanceID());
            _healStunned |= wizard.fsm.currentStateName == "Hurt";
            _healBroke |= wizard.assignedSkills[CutSlot] != null && ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[CutSlot]);
            Answer(order, "watching");
            return true;
        }

        private static int TakenBackOfGuest() => LateShots.TakenBack[Guest] + LateShots.ThingsTakenBack[Guest] + RefusedThings.TakenBack[Guest];

        // Host, before the mod's own look at the input of this turn.
        private static void StrikeInTurn(Player __instance)
        {
            if (__instance != Wizard(Guest)) return;
            if (_firstIsSlow) _running?.NoteFrame(__instance);
            if (_strikesWhenUp && NetManager.LastPress(Guest, CutSlot) != _pressBefore && NetManager.IsButtonDown(Guest, CutSlot) == _freezes)
            {
                _strikesWhenUp = false;
                _struckBusy = ReferenceEquals(__instance.fsm.currentState, __instance.assignedSkills[CutSlot]);
                _upIn = __instance.fsm.currentStateName;
                _upAt = PictureOf(__instance);
                EndSlowCast(__instance);
                Strike(Guest, default(Vector2), _freezes);
            }
            if (!_strikesInTurn) return;
            _strikesInTurn = false;
            Strike(Guest, BurstPush * Vector2.left);
        }

        // Every screen, as the wizard goes from one state to another.
        private static void StateBegins(FSM __instance, string __0)
        {
            if (_running == null || !(Wizard(Guest) is Player wizard) || wizard.fsm != __instance) return;
            if (__instance.currentStateName == "Hurt" && wizard.assignedSkills[CutSlot] is Player.SkillState skill && skill.name == __0) _running._burstOutOfStun = true;
        }

        // The other guest, signature-refused: the press and the blow come in one frame, the press first, as in the three runs that showed the fault: the wizard takes its button and is stunned
        // before its turn, and the game begins the signature out of the stun. Until the blow is here the press waits, and this game does not look at the input at all, as in KeepBack.
        private static bool KeepsOrder => _running is { _keepsOrder: true } test && !test._burstOutOfStun && Time.unscaledTime <= test._keepsUntil;

        private static bool KeepPressBack()
        {
            if (!KeepsOrder || WizardHitSync.KeptBack > 0) return true;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (WizardHitSync.HoldUntil == 0)
            {
                // The signature leaves a stun only while its button is down. The tap lasts 0.04 s and the blow comes about as long after the press: if the release is here by then, it is given to
                // the wizard one frame after the press. So it waits until the signature has begun.
                if (presses.Count == 0 || presses.NextPresses || Time.unscaledTime - _running!._togetherAt > ReleaseSec) return true;
            }
            else if (presses.Count == 0 || !presses.NextPresses) return true;
            foreach (var input in NetManager.RemoteInputs)
            {
                input.PressedButtons.Clear();
                input.ReleasedButtons.Clear();
            }
            FlushedMs.SetValue(null, (int)NowMs.GetValue(null, null));
            return false;
        }

        // After it. The blow is shown later in this same frame (Pump, "wizard hits").
        private static void LetBlowGo()
        {
            if (_running is not { _keepsOrder: true } || WizardHitSync.HoldUntil == 0) return;
            bool together = WizardHitSync.KeptBack > 0 && NetManager.RemoteInputs[Guest].PressedButtons.Contains(InputCapture.GameplayActions[CutSlot]);
            if (KeepsOrder && !together) return;
            WizardHitSync.HoldUntil = 0;
            _running._togetherAt = Time.unscaledTime;
            _running._frames.Add($"{Time.frameCount}: {(together ? "press and blow go on together" : "the time is up")}, {WizardHitSync.KeptBack} blows, "
                + $"the release is {(((PressQueue[])Queues.GetValue(null))[Guest].Count > 0 ? "here already" : "not here yet")}");
        }

        // The other guest, signature-refused: what its game saw, frame by frame. The run 2026-12-31_23-04-23 met no moment, and no line of it said why.
        private void NoteOrder(Player wizard)
        {
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            string now = $"{wizard.fsm.currentStateName}, button {(NetManager.IsButtonDown(Guest, CutSlot) ? "down" : "up")}, {presses.Count} inputs wait, {WizardHitSync.KeptBack} blows kept, "
                + $"meter {(wizard.overdriveReady ? "full" : "not full")}";
            if (now == _frameWas) return;
            _frameWas = now;
            _frames.Add($"{Time.frameCount}: {now}");
        }

        // What the host says of the press and of the meter comes again with every message about the wizard, so this is as if some were lost. With either of them the signature does not begin in the stun:
        // the four rehearsals of 2026-12-31 22:02 tested nothing.
        private static bool KeepWordBack(Network.StunnedInput __instance) => !KeepsOrder || !ReferenceEquals(__instance, PlayerStateSync.StunsOf(Guest));

        private static bool KeepMeterBack(int slot) => !KeepsOrder || slot != Guest;

        private static void EndSlowCast(Player wizard)
        {
            if (!_firstIsSlow) return;
            _firstIsSlow = false;
            wizard.anim.speed = 1f;
        }

        // The signature left a Fireball in the frame after its press, twice, and only this said so (stun-edge 2026-12-30_08-17-16). So each change is written down with its frame.
        private void NoteFrame(Player wizard)
        {
            bool inFirst = ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[CutSlot]), struck = inFirst && wizard.assignedSkills[CutSlot].skillExecuted;
            wizard.anim.speed = struck ? FirstSpeed : 1f;
            string now = $"{wizard.fsm.currentStateName}, clip {wizard.anim.GetCurrentAnimatorStateInfo(0).shortNameHash:X8}, "
                + $"button {(NetManager.IsButtonDown(Guest, CutSlot) ? "down" : "up")}, its press {NetManager.LastPress(Guest, CutSlot)}, meter {(wizard.overdriveReady ? "full" : "not full")}{(struck ? ", struck" : "")}";
            if (now == _frameWas) return;
            _frameWas = now;
            _frames.Add($"{Time.frameCount}: {now}, {PictureOf(wizard).ToString("F2", CultureInfo.InvariantCulture)} of its picture");
        }

        // signature-let-go: the same arcana before, with an empty meter. True: the guests are free again and see a full meter, and the host's wizard is still in that cast.
        private IEnumerator PlayFirstCast()
        {
            _frames.Clear();
            _frameWas = "";
            _firstIsSlow = true;
            Order("burst-first", Tornado);
            yield return Within(LimitSec, () => AllSay("first is over"));
            _firstCame = AllSay("first is over");
            Order("burst-full", Tornado);
            yield return Within(LimitSec, () =>
            {
                Wizard(Guest).OverdriveProgress = 100f;
                return AllSay("full");
            });
            _firstCame &= AllSay("full") && ReferenceEquals(Wizard(Guest).fsm.currentState, Wizard(Guest).assignedSkills[CutSlot]);
        }
        private bool _firstCame; // host: what PlayFirstCast found

        private IEnumerator PlayBurst()
        {
            foreach (string way in new[] { InStun, UnderWay, InTurn, OldBlow, Empty, LetGo, InIce })
                yield return way == Empty ? EachTime(() => UntilMet("signature-" + Empty, PlayRefused)) : PlayBurst(way, Attempt.Single);
        }

        // A try in which the other guest's game did not bring the order about is played again, and says so (signature-refused-again).
        private IEnumerator PlayRefused(Attempt attempt) => PlayBurst(Empty, attempt);

        private IEnumerator PlayBurst(string way, Attempt attempt)
        {
            if (!_watchesTurn)
            {
                _watchesTurn = true;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Update)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(StrikeInTurn)) { priority = Priority.First });
            }
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
            Order("arm"); // a new number
            bool twice = way == LetGo || way == InIce; // the same arcana a second time, as the signature
            bool empty = way == OldBlow || twice; // the meter, at first
            if (empty) Order("burst-give", Tornado);
            else Order("stop-give", Tornado);
            yield return Within(LimitSec, () =>
            {
                Wizard(Guest).OverdriveProgress = empty ? 0f : 100f;
                return AllSay("ready");
            });
            bool ready = AllSay("ready");
            _pressCameAt = 0f;
            if (twice)
            {
                _freezes = way == InIce;
                yield return PlayFirstCast();
                ready &= _firstCame;
                _pressBefore = NetManager.LastPress(Guest, CutSlot);
                _struckBusy = false;
                _strikesWhenUp = true;
            }
            else if (way != InStun) _keeps = way;
            Order("burst", way);
            yield return Within(LimitSec, () => AllSay("watching") || _keeps == "" && way != InStun);
            if (twice) yield return Within(LimitSec, () => !_strikesWhenUp);
            if (way == InStun) Strike();
            yield return Within(LimitSec, () => _keeps == "");
            bool came = _keeps == "" && !(twice && _strikesWhenUp);
            _keeps = "";
            EndSlowCast(Wizard(Guest));
            yield return Wait(3f * SettleSec);
            _strikesInTurn = _strikesWhenUp = false;
            Order("burst-over", way);
            yield return Within(LimitSec, () => AllAnswer);
            string[] says = { _hostAnswer, GuestSays(), GuestSays(Friend) };
            bool good = ready && came && (!twice || _struckBusy);
            for (int i = 0; i < says.Length; i++)
            {
                string[] one = says[i].Split(';'); // casts; stopped or went on; taken back; seconds; refused while it was in it
                good &= one.Length == 9 && (way != UnderWay && way != InTurn || i == 2 || float.Parse(one[6], CultureInfo.InvariantCulture) >= 0.3f * BurstPush) && (!twice || i != 1 || one[5] == "yes") && (way == OldBlow ? (i == 0 ? one[0] == "0" : i == 2 || one[0] == "1" && one[4] == "yes") && one[1] == "went on" : way != Empty && !twice ? one[0] == "1" && one[1] == "went on" && one[2] == "0"
                    : i == 0 ? one[0] == "0" : i == 1 ? one[0] == "1" && one[1] == "stopped" : one[0] == "0" || one[1] == "stopped");
            }
            string orderSeen = "";
            if (way == Empty)
            {
                string[] host = says[0].Split(';'), friend = says[2].Split(';');
                bool whole = host.Length == 9 && friend.Length == 9 && float.Parse(host[7], CultureInfo.InvariantCulture) > 0f
                    && float.Parse(friend[7], CultureInfo.InvariantCulture) >= 0.5f * float.Parse(host[7], CultureInfo.InvariantCulture);
                bool inOrder = friend.Length == 9 && friend[8] == "yes";
                if (!ready || !came || !inOrder)
                {
                    attempt.Miss($"{(ready ? "" : "not ready; ")}{(came ? "" : "no press came; ")}{(inOrder ? "" : "the signature never began out of the stun on the other guest's screen; ")}"
                        + $"host {says[0]}, guest {says[1]}, other guest {says[2]}");
                    yield break;
                }
                good &= whole;
                orderSeen = whole ? "" : "the other guest's wizard was not stunned as long as the host's; ";
            }
            Check("signature-" + way, good, orderSeen +  $"{(ready ? "" : "not ready; ")}{(came ? "" : "no press came; ")}{(twice && !_struckBusy ? $"the host's wizard was not in its first cast any more, but in {_upIn} ({_upAt:F2} of its picture); " : "")}casts;stopped by a stun;taken back;length (s);refused in it;told;speed;stunned (s);out of a stun: "
                + $"host {says[0]}, guest {says[1]}, other guest {says[2]}");
            if (twice) Test.Note("signature-" + way, string.Join(" | ", _frames.ToArray()));
        }

        // True: the order was one of this step.
        private bool ObeyBurst(string[] order, bool isNew, float now)
        {
            if (ObeyMeterHeal(order, isNew)) return true;
            if (order[1] != "burst" && order[1] != "burst-over" && order[1] != "burst-give" && order[1] != "burst-first" && order[1] != "burst-full") return false;
            var wizard = Wizard(Guest);
            if (order[1] == "burst-give") // the same arcana, but its meter is empty
            {
                if (!IsFree(wizard) || !PlayerConfigSync.Is(wizard.assignedSkills[CutSlot], StopArcana(order[2])) || wizard.overdriveReady) return true;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return true;
            }
            bool mine = InputCapture.LocalSlot == Guest;
            if (isNew) _hostAnswer = "";
            if (order[1] == "burst-first")
            {
                if (isNew)
                {
                    _firstSeen = _swingStunned = false;
                    _button = CutSlot;
                    _tapSec = TapSec;
                    _swing = mine;
                }
                bool inIt = ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[CutSlot]);
                _firstSeen |= inIt;
                if (_firstSeen && !_down && (Test.IsHostRole ? inIt && wizard.assignedSkills[CutSlot].skillExecuted : IsFree(wizard))) Answer(order, "first is over");
                return true;
            }
            if (order[1] == "burst-full")
            {
                if (wizard.overdriveReady) Answer(order, "full");
                return true;
            }
            if (order[1] == "burst-over")
            {
                if (_keepsOrder)
                {
                    WizardHitSync.HoldUntil = 0;
                    Test.Note("signature-refused-frames", string.Join(" | ", _frames.ToArray()));
                }
                _keepsOrder = false;
                _swing = _swingStunned = false;
                if (isNew)
                    AnswerNow(order, $"{_stopCasts};{(_burstStopped ? "stopped" : "went on")};{TakenBackOfGuest() - _burstBack};"
                        + _burstSec.ToString("F2", CultureInfo.InvariantCulture) + (_heardInIt ? ";yes" : ";no") + (_toldRefused ? ";yes;" : ";no;") + _burstSpeed.ToString("F1", CultureInfo.InvariantCulture)
                        + ";" + _burstStunSec.ToString("F2", CultureInfo.InvariantCulture) + (_burstOutOfStun ? ";yes" : ";no"));
                return true;
            }
            if (isNew)
            {
                if (!_hearsStates) // on the guests too, PlayBurst runs on the host alone
                {
                    _hearsStates = true;
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(FSM), nameof(FSM.ChangeState)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(StateBegins)) { priority = Priority.First });
                    if (InputCapture.LocalSlot == Friend)
                    {
                        F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepPressBack)),
                            postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(LetBlowGo)));
                        F4Patches.Harmony.Patch(AccessTools.Method(typeof(Network.StunnedInput), "Hear"), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepWordBack)));
                        F4Patches.Harmony.Patch(AccessTools.Method(typeof(OwnActionPrediction), nameof(OwnActionPrediction.ApplyCharge)), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepMeterBack)));
                    }
                }
                _stopCasts = 0;
                _burstCasts = _burstStopped = _heardInIt = _toldRefused = _burstOutOfStun = false;
                _burstSec = _burstSpeed = _burstStunSec = 0f;
                _burstBack = TakenBackOfGuest();
                _keepsOrder = order[2] == Empty && InputCapture.LocalSlot == Friend;
                _keepsUntil = Time.unscaledTime + KeepsSec;
                _togetherAt = 0f;
                if (_keepsOrder)
                {
                    WizardHitSync.HoldUntil = int.MaxValue;
                    _frames.Clear();
                    _frameWas = "";
                }
                _button = CutSlot;
                _tapSec = TapSec;
                _swingStunned = order[2] == InStun;
                _swing = mine;
            }
            if (_keepsOrder) NoteOrder(wizard);
            bool casts = wizard.assignedSkills[CutSlot] != null && ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[CutSlot]);
            _burstCasts |= casts;
            if (wizard.fsm.currentStateName == "Hurt") _burstStunSec += Time.unscaledDeltaTime;
            _heardInIt |= casts && !Test.IsHostRole && PlayerStateSync.StunsOf(Guest).Refuses(AttackDice.LastCast(Guest, CutSlot).Press, CutSlot);
            _toldRefused |= _burstCasts && !Test.IsHostRole && PlayerStateSync.StunsOf(Guest).Refuses(AttackDice.LastCast(Guest, CutSlot).Press, CutSlot);
            if (casts)
            {
                _burstSec += Time.unscaledDeltaTime;
                _burstSpeed = Mathf.Max(_burstSpeed, wizard.rigidbody2D.velocity.magnitude);
            }
            _burstStopped |= _burstCasts && (wizard.fsm.currentStateName == "Hurt" || wizard.fsm.currentStateName == "Frozen");
            if (order[2] == InStun) Answer(order, "watching");
            else if (mine && casts) Answer(order, "has it");
            return true;
        }
    }
}
#endif

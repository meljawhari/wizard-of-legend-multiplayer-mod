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
    // One of the last steps of stun-edge and stun-edge-versus: casts of the first guest that the host does not make, looked at while the wizard is still in them.
    //   SummonTornado (the signature), UseWaterBlast (the plain arcana: as a signature all its blasts are there at once, so there are no steps to stop)
    //                 The host keeps the press back, and then has neither a full meter nor a finished cooldown: no
    //                 cast and no blow. On its player's screen the cast is stopped in its first steps. Nothing in the mod does that today while the
    //                 wizard is still in the arcana (all who call it wait until it is out), so the test gives that order itself.
    //     no-cast-<arcana>      that it came about: the guest's wizard was in the cast, the host's never began it
    //     not-held-<arcana>     its wizard is free again at once
    //     friend-free-<arcana>  the other guest's copy is out of the cast as well, by the host's news alone
    //   UseAquaBlitz  the host keeps the press back until the balls are around the guest's wizard, then hits it.
    //     balls-held            that it came about
    //     balls-go-quietly      no ball that was not thrown bursts, on either guest's screen
    // The screens differ on purpose here; the recording has ended before (StunEdgeProof.cs, Unrecorded).
    //
    // Without the fix: in CastMakers.cs, StopSteps, leave out the lines with HoldsItsWizard. Expected then: both not-held-* fail with "never".
    // Without the fix: in UnthrownBalls.cs, BallsGoQuietly, begin with "return;". Expected then: balls-go-quietly fails.
    internal sealed partial class StunEdgeProof
    {
        private const string Tornado = "SummonTornado", Water = "UseWaterBlast", Blitz = "UseAquaBlitz";
        private const float KeptSec = 0.8f;    // the guest forgets a press without an answer after a second
        private const float FreeLimitSec = 0.3f;

        private static readonly AccessTools.FieldRef<Player.UseAquaBlitz, List<AquaBlitzBall>> BallsOf =
            AccessTools.FieldRefAccess<Player.UseAquaBlitz, List<AquaBlitzBall>>("abList");

        private static readonly System.Reflection.FieldInfo HostMayUse = AccessTools.Field(typeof(OwnActionPrediction), "_hostMayUse");
        private string _keeps = "";               // host: the arcana whose press it keeps back
        private float _pressCameAt;
        private int _stopCasts, _ballsHeld;       // every screen: casts of the first guest's wizard
        private bool _stopped;
        private float _stoppedAt, _freeAfter;
        private static int _handBursts = -1;      // guests: balls that burst without having been thrown; -1 = not counted yet

        private void WatchStop()
        {
            if (Test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepBack)));
        }

        private static void CountHandBurst(AquaBlitzBall __instance, bool ___destroyQueued)
        {
            if (!___destroyQueued && !__instance.activated) _handBursts++;
        }

        // Host: as in refused-sweep. While no press is here the game does not look at all: the network's thread could add it between this look and the game's.
        private static bool KeepBack()
        {
            var test = _running;
            if (test == null || test._keeps == "" || Wizard(Guest) == null) return true;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (presses.Count > 0 && !presses.NextPresses) return true;
            if (presses.Count > 0 && test._pressCameAt == 0f) test._pressCameAt = Time.unscaledTime;
            if (presses.Count == 0 || (test.GuestSays() != "has it" && Time.unscaledTime - test._pressCameAt < KeptSec))
            {
                foreach (var input in NetManager.RemoteInputs)
                {
                    input.PressedButtons.Clear();
                    input.ReleasedButtons.Clear();
                }
                FlushedMs.SetValue(null, (int)NowMs.GetValue(null, null));
                return false;
            }
            Diagnostics.SyncRecorder.StepApart("a held press goes on: " + test._keeps);
            if (test._keeps == Blitz) Strike();
            else if (test._keeps == InTurn) _strikesInTurn = true;
            else if (test._keeps == OldBlow || test._keeps == Home) presses.AllAreOld(); // refused, without a blow
            else if (test._keeps == UnderWay || test._keeps == Empty)
            {
                if (test._keeps == Empty) Wizard(Guest).ForceOverdriveExpire();
                Strike(Guest, test._keeps == UnderWay ? BurstPush * Vector2.right : default(Vector2));
            }
            else
            {
                Wizard(Guest).ForceOverdriveExpire();
                var arcana = Wizard(Guest).assignedSkills[CutSlot];
                arcana.cdStarted = false;
                arcana.StartCooldownTimer(-1f, true);
            }
            test._keeps = "";
            return true;
        }

        private static float PictureOf(Player wizard) => wizard.anim.GetCurrentAnimatorStateInfo(0).normalizedTime;

        private IEnumerator PlayStop()
        {
            GuestClaims.BelieveAll = true; // the guest gives itself arcana
            foreach (string id in new[] { Tornado, Water, Blitz })
            {
                yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
                Order("arm"); // a new number
                Order("stop-give", id);
                yield return Within(LimitSec, () =>
                {
                    Wizard(Guest).OverdriveProgress = id == Tornado ? 100f : 0f;
                    return AllSay("ready");
                });
                bool ready = AllSay("ready");
                _pressCameAt = 0f;
                _keeps = id;
                Order("stop", id);
                yield return Within(LimitSec, () => _keeps == "");
                bool came = _keeps == "";
                _keeps = "";
                yield return Wait(2f * SettleSec);
                Order("stop-over", id);
                yield return Within(LimitSec, () => AllAnswer);
                string[] host = _hostAnswer.Split(';'), own = GuestSays().Split(';'), friend = GuestSays(Friend).Split(';');
                string all = $"{(ready ? "" : "not ready; ")}{(came ? "" : "no press came; ")}casts;state;stopped in it;free after (s);balls held;balls burst: "
                    + $"host {_hostAnswer}, guest {GuestSays()}, other guest {GuestSays(Friend)}";
                bool told = ready && came && host.Length == 6 && own.Length == 6 && friend.Length == 6 && host[0] == "0" && own[0] == "1";
                if (id == Blitz)
                {
                    Check("balls-held", told && own[4] != "0", all);
                    Check("balls-go-quietly", told && own[5] == "0" && friend[5] == "0", all);
                    continue;
                }
                Check("no-cast-" + id, told && own[2] == "yes", all);
                Check("not-held-" + id, told && own[1] == "out" && float.TryParse(own[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float sec)
                    && sec <= FreeLimitSec, all);
                Check("friend-free-" + id, told && friend[1] == "out", all);
            }
        }

        private static RunArcana StopArcana(string id) => new RunArcana { Id = id, Upgraded = id != Blitz, Signature = id == Tornado };

        // True: the order was one of this step.
        private bool ObeyStop(string[] order, bool isNew, float now)
        {
            if (order[1] != "stop-give" && order[1] != "stop" && order[1] != "stop-over") return false;
            string id = order[2];
            var wizard = Wizard(Guest);
            var arcana = wizard.assignedSkills[CutSlot];
            bool mine = InputCapture.LocalSlot == Guest, casts = arcana != null && ReferenceEquals(wizard.fsm.currentState, arcana);
            if (isNew) _hostAnswer = "";
            switch (order[1])
            {
                case "stop-give":
                    if (isNew && mine && !PlayerConfigSync.Is(arcana, StopArcana(id))) Equip(StopArcana(id));
                    if (!Test.IsHostRole && _handBursts < 0)
                    {
                        _handBursts = 0; // not sooner: the game's types are ready now
                        F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AquaBlitzBall), "Reset"),
                            prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(CountHandBurst)));
                    }
                    if (!IsFree(wizard) || !PlayerConfigSync.Is(wizard.assignedSkills[CutSlot], StopArcana(id)) || wizard.overdriveReady != (id == Tornado)) break;
                    // The other guest: a full meter can come one message before the word that it is ready on the host too. signature-refused keeps back all news of the meter from the next order on, and the copy
                    // then rightly began no signature in its stun: 13 of 29 tries at 120 pictures a second met no moment (2027-01-01_01-14-47).
                    if (id == Tornado && InputCapture.LocalSlot == Friend && !((bool[])HostMayUse.GetValue(null))[Guest]) break;
                    wizard.cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "stop":
                    if (isNew)
                    {
                        _stopCasts = _ballsHeld = 0;
                        _stopped = false;
                        _freeAfter = -1f;
                        if (_handBursts > 0) _handBursts = 0;
                        _button = CutSlot;
                        _tapSec = TapSec;
                        _swing = mine;
                    }
                    if (casts && arcana is Player.UseAquaBlitz blitz)
                    {
                        _ballsHeld = Mathf.Max(_ballsHeld, BallsOf(blitz).Count(ball => ball != null && !ball.activated));
                        if (mine && _ballsHeld > 0) Answer(order, "has it");
                    }
                    else if (mine && casts && !_stopped && CastMakers.IsUnderWay(arcana!))
                    {
                        _stopped = true;
                        _stoppedAt = now;
                        LateShots.TakeRefused(wizard, CutSlot, AttackDice.LastCast(Guest, CutSlot).Press);
                        Answer(order, "has it");
                    }
                    if (_stopped && _freeAfter < 0f && !ReferenceEquals(wizard.fsm.currentState, arcana)) _freeAfter = now - _stoppedAt;
                    break;
                case "stop-over":
                    if (!isNew) break;
                    _swing = false;
                    AnswerNow(order, $"{_stopCasts};{(casts ? "in it" : "out")};{(_stopped ? "yes" : "no")};"
                        + $"{(_freeAfter < 0f ? "never" : _freeAfter.ToString("F2", CultureInfo.InvariantCulture))};{_ballsHeld};{Mathf.Max(_handBursts, 0)}");
                    break;
            }
            return true;
        }
    }
}
#endif

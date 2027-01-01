#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A guest's copy that waits for something which cannot come, or not at all (playthrough and playthrough-hard 2026-12-30_14-26-02). The copy is held HeldBack late.
    //   Rogue-lunge-pit, ThunderRogue-strike-pit   the host's rogue strikes and falls into a pit right after. The fall takes all health away, and the guest hears of that before the copy has
    //                           struck: it strikes all the same, once, and its attack lasts as long as the host's. Without the fix (EnemyStateSync.ClientDrive, the line with FallStateName):
    //                           no strike, or up to 0.3 s too long
    //   BlobRoller-bounced-killed  a rolling blob touches a wizard and is killed 0.1 s later. The copy has left fewer puffs of dust and never makes them up: it dies soon. Without the
    //                           fix (AttackBeats.LayoutOf, "dustTimer"): after 0.3 s
    //   GhoulLarge-freeze       a big ghoul dies as the pause after its last strike is over, and the game slows down in that moment, as at a boss's death: the copy dies at once. Without
    //                           the fix (LateAttack.CanStillCome): after 0.3 s
    //   WindRogue-dash-stunned  a wind rogue is hit in the wind-up after its Blast Dash: its outline goes out on both screens. The game itself leaves it lit; without DashGlow.cs too.
    //                           The guest's copy enters and leaves that state by the same methods of the game, so the one patch covers both, and the step asks both
    //   ThunderArcher-anchors-killed  a thunder archer is killed as its two anchors have just begun their second lightning. The guest's are behind and send theirs all the same: three on both
    //                           screens. Without the fix (AnchorBeats.Heard: return): one on the guest
    //   ThunderArcher-anchors-turned-away  the same, but the guest's archer has no health left as they ask, and the news of its death comes 0.1 s later. Without the end of AnchorBeats.Heard
    //                           (no Shoot), or without AnchorBeats.MayStep (they are gone by then): one on the guest
    internal sealed partial class LastShotsProof
    {
        private const string LungePit = "Rogue-lunge-pit", StrikePit = "ThunderRogue-strike-pit", BouncedKilled = "BlobRoller-bounced-killed", GhoulFreeze = "GhoulLarge-freeze", DashStunned = "WindRogue-dash-stunned", AnchorsKilled = "ThunderArcher-anchors-killed", AnchorsTurnedAway = "ThunderArcher-anchors-turned-away";
        private const string DyingOrder = "dying", FreezeOrder = "dying-freeze", TurnAwayOrder = "dying-turn-away", DyingSays = "dying-says", TimeStands = "time-stands";
        private const float HeldBack = 0.1f, FallsAfter = 0.05f, KilledAfter = 0.1f, StunnedAfter = 0.15f;
        private const float SoonSec = (LateAttack.LongestSec + LateAttack.LongestShortSec) / 2f; // the usual wait for a frame ends before that, the wait for a part after it
        private static readonly string[] DyingSteps = { LungePit, BouncedKilled, GhoulFreeze, StrikePit, DashStunned, AnchorsKilled, AnchorsTurnedAway };

        private static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, bool> Bounced = AccessTools.FieldRefAccess<BlobRoller.BlobRollState, bool>("targetHit");
        private static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, ChaosQuickStopwatch> Dust = AccessTools.FieldRefAccess<BlobRoller.BlobRollState, ChaosQuickStopwatch>("dustTimer");

        private static Enemy? _dyer;        // on each screen: the one enemy of the step, from its attack on
        private static IState? _dyerAttack; // while it is in it
        private static float _dyerSince, _dyerRan, _newsAt, _diedAfter; // -1: not yet
        private static int _strikesDone, _puffs, _bolts, _boltsAtNews, _turnedAway, _healthThen;
        private static bool _standsWithNews; // guest: the time all but stands from the news of the next death on
        private static bool _doomedEarly, _behindAtNews, _bounced, _litUp, _freezes, _turnsAway;
        private readonly Dictionary<string, List<string>> _dyingTries = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _dyingWrong = new HashSet<string>();

        private static void PatchDying()
        {
            ForgetDying();
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(LastShotsProof), name);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "OnMoveEnd"), postfix: Own(nameof(TeleStruck)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderAnchor), "ShootLightningStream"), prefix: Own(nameof(BoltAsked)), postfix: Own(nameof(BoltSent)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BlobRoller.BlobRollState), "Update"), prefix: Own(nameof(Puffs)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.ClientKill)), prefix: Own(nameof(DeathNews)));
        }

        private static void ForgetDying()
        {
            _dyer = null;
            _dyerAttack = null;
            _dyerRan = _newsAt = _diedAfter = -1f;
            _strikesDone = _puffs = _bolts = _boltsAtNews = _turnedAway = 0;
            _doomedEarly = _behindAtNews = _bounced = _litUp = _freezes = _turnsAway = _standsWithNews = false;
        }

        private static void TeleStruck() => _strikesDone++;

        private static readonly AccessTools.FieldRef<ThunderAnchor, LightningStream> AnchorsBolt = AccessTools.FieldRefAccess<ThunderAnchor, LightningStream>("currentLS");
        private static readonly AccessTools.FieldRef<ThunderAnchor, Health> AnchorsLife = AccessTools.FieldRefAccess<ThunderAnchor, Health>("parentHealth");

        private static void BoltAsked(ThunderAnchor __instance, out LightningStream __state)
        {
            __state = AnchorsBolt(__instance);
            _healthThen = 0;
            // Guest: as if the news of the blow were here and that of the death were not. Only while the anchor asks.
            if (!_turnsAway || _bolts != 1 || _newsAt >= 0f || !(AnchorsLife(__instance) is Health life) || life == null || life.CurrentHealthValue <= 0) return;
            _healthThen = life.CurrentHealthValue;
            life.CurrentHealthValue = 0;
            _turnedAway++;
        }

        private static void BoltSent(ThunderAnchor __instance, LightningStream __state)
        {
            if (_healthThen > 0) AnchorsLife(__instance).CurrentHealthValue = _healthThen;
            _healthThen = 0;
            if (AnchorsBolt(__instance) != null && !ReferenceEquals(AnchorsBolt(__instance), __state)) _bolts++;
        }

        private static void Puffs(BlobRoller.BlobRollState __instance)
        {
            if (!Bounced(__instance) && !Dust(__instance).IsRunning) _puffs++;
        }

        private static bool IsDyingAttack(IState? state) => state is Enemy.LungeState || state is ThunderRogue.ThunderRogueTeleStrikeState || state is BlobRoller.BlobRollState
            || state is GhoulLarge.GhoulLargeAttackState || state is WindRogue.WindRogueBlastDashState || state is ThunderArcher.ThunderArcherThunderAnchorState;

        // Guest: the first word of the death. A boss's death slows the game down on this screen as it is heard of.
        private static void DeathNews(EnemyDeath __0)
        {
            if (_standsWithNews && !NetManager.IsHost)
            {
                _standsWithNews = false;
                TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
            }
            if (_newsAt >= 0f || _dyer == null || !(EnemyStateSync.EntityOf(__0.Id) is Entity copy) || !ReferenceEquals(copy, _dyer)) return;
            _newsAt = Time.unscaledTime;
            _boltsAtNews = _bolts;
            _behindAtNews = copy.fsm?.currentState is GhoulLarge.GhoulLargeAttackState ghoul && !ghoul.windupComplete;
            if (!_freezes) return;
            _freezes = false;
            TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
        }

        private static bool OutlineIsLit(Enemy enemy) => enemy.spriteRenderer != null && enemy.spriteRenderer.material.GetColor("_OutlineColor") != Color.clear;

        // On each screen, in every frame.
        private void LookAtTheDying()
        {
            if (_dyer == null)
            {
                foreach (var enemy in LivingEnemies())
                    if (enemy is Enemy one && IsDyingAttack(one.fsm?.currentState))
                    {
                        _dyer = one;
                        _dyerAttack = one.fsm!.currentState;
                        _dyerSince = Time.time;
                        break;
                    }
                if (_dyer == null) return;
            }
            if (_dyer.fsm == null) return;
            if (_dyerAttack != null)
            {
                if (_dyerAttack is BlobRoller.BlobRollState roll) _bounced |= Bounced(roll);
                if (!ReferenceEquals(_dyer.fsm.currentState, _dyerAttack))
                {
                    _dyerRan = Time.time - _dyerSince;
                    _dyerAttack = null;
                }
                else
                {
                    _doomedEarly |= _dyer.health.CurrentHealthValue <= 0 && _heard + _strikesDone == 0;
                    _litUp |= _dyerAttack is WindRogue.WindRogueBlastDashState && OutlineIsLit(_dyer);
                }
            }
            if (_newsAt >= 0f && _diedAfter < 0f && _dyer.fsm.currentStateName == "Dead") _diedAfter = Time.unscaledTime - _newsAt;
        }

        // True: the order is one of these.
        private bool ObeyDying(string[] order, bool isNew)
        {
            if (isNew && order[1] == "arm") ForgetDying();
            if (isNew && (order[1] == DyingOrder || order[1] == FreezeOrder || order[1] == TurnAwayOrder))
            {
                ForgetDying();
                _heard = 0;
                if (!Test.IsHostRole)
                {
                    Diagnostics.SyncRecorder.StepApart(order[1]);
                    EnemyStateSync.HoldsStates = true;
                    EnemyStateSync.HoldsFor = HeldBack;
                    _freezes = order[1] == FreezeOrder;
                    _turnsAway = order[1] == TurnAwayOrder;
                }
            }
            LookAtTheDying();
            if (isNew && order[1] == TimeStands) _standsWithNews = !Test.IsHostRole;
            switch (order[1])
            {
                case TimeStands:
                case DyingOrder:
                case TurnAwayOrder:
                case FreezeOrder: Answer(order, "ready"); return true;
                case DyingSays: Answer(order, DyingNow()); return true;
                default: return false;
            }
        }

        // strikes, how long the attack ran, health gone before the strike, puffs, bounced, seconds from the word of the death to the death, behind at that word, outline lit in the attack, and now, bolts of anchors, those at the word of the death, anchors that were turned away
        private static string DyingNow() => string.Format(CultureInfo.InvariantCulture, "{0} {1:F3} {2} {3} {4} {5:F3} {6} {7} {8} {9} {10} {11}",
            _heard + _strikesDone, _dyerRan, _doomedEarly ? 1 : 0, _puffs, _bounced ? 1 : 0, _diedAfter, _behindAtNews ? 1 : 0, _litUp ? 1 : 0, _dyer != null && OutlineIsLit(_dyer) ? 1 : 0, _bolts, _boltsAtNews, _turnedAway);

        private static float Num(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private IEnumerator AskDying()
        {
            Order(DyingSays);
            yield return Until("guest-says-how-it-died", LimitSec, () => GuestSays() != "");
        }

        private IEnumerator TryDying(string step, int before)
        {
            if (step == AnchorsKilled || step == AnchorsTurnedAway)
            {
                yield return TryAnchors(step, before);
                yield break;
            }
            string prefab = step.Substring(0, step.IndexOf('-'));
            string state = step == LungePit ? "Lunge" : step == StrikePit ? "ThunderRogueTeleStrike" : step == DashStunned ? "WindRogueBlastDash" : "Attack";
            yield return TakePlaces();
            var enemy = Wake(prefab, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order(step == GhoulFreeze ? FreezeOrder : DyingOrder);
            yield return Until("guest-holds-the-copy", LimitSec, () => GuestSays() == "ready");
            bool begun = Lives(enemy) && enemy.fsm.HasState(state) && enemy.UpdateTargetInfo(-1f, false) != null, ended = false;
            float since = -1f;
            if (begun) enemy.fsm.ChangeState(state, true);
            var attack = begun ? enemy.fsm.currentState : null;
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy) || !ReferenceEquals(enemy.fsm.currentState, attack)) return true;
                    bool came = step == LungePit || step == StrikePit ? _heard + _strikesDone > 0
                        : attack is BlobRoller.BlobRollState roll ? Bounced(roll)
                        : attack is GhoulLarge.GhoulLargeAttackState ghoul ? ghoul.windupComplete
                        : attack is WindRogue.WindRogueBlastDashState dash && dash.exitQueued && !dash.windupComplete;
                    if (!came) return false;
                    if (since < 0f) since = Time.time;
                    float after = step == GhoulFreeze ? 0f : step == BouncedKilled ? KilledAfter : step == DashStunned ? StunnedAfter : FallsAfter;
                    if (Time.time - since < after || !IsTold(enemy)) return false;
                    ended = true;
                    if (step == LungePit || step == StrikePit) enemy.fsm.ChangeState(Falling, true);
                    else if (step == DashStunned) enemy.fsm.ChangeState(Stun, true);
                    else Blow(enemy);
                    if (step == GhoulFreeze) TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                    return true;
                });
            yield return Wait(2f * ShownSec);
            string here = DyingNow();
            yield return AskDying();
            string there = GuestSays();
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            string[] host = here.Split(' '), guest = there.Split(' ');
            string miss = !begun ? "the attack did not begin" : !ended ? "the attack was over before the moment came"
                : step == LungePit || step == StrikePit ? (guest[2] == "1" ? "" : "the copy had struck before the word of the fall")
                : step == BouncedKilled ? (guest[4] == "1" && Num(guest[3]) < Num(host[3]) ? "" : "the copy lacked no puff, or had not bounced")
                : step == GhoulFreeze ? (guest[6] == "1" ? "" : "the copy was through with its pause already")
                : host[7] == "1" && guest[7] == "1" ? "" : "no outline was lit after the dash";
            if (miss != "" && Repeats(step, before))
            {
                yield return TryDying(step, before + 1);
                yield break;
            }
            bool good = miss == "" && (step == LungePit || step == StrikePit ? guest[0] == host[0] && guest[0] == "1" && Num(guest[1]) >= 0f && Mathf.Abs(Num(guest[1]) - Num(host[1])) < LateAttack.LongestSec
                : step == DashStunned ? host[8] == "0" && guest[8] == "0"
                : Num(guest[5]) >= 0f && Num(guest[5]) < SoonSec);
            string said = step == LungePit || step == StrikePit ? $"strikes {host[0]} / {guest[0]}, the attack ran {host[1]} / {guest[1]} s"
                : step == DashStunned ? $"outline lit {host[8]} / {guest[8]}"
                : $"the copy died {guest[5]} s after the word" + (step == BouncedKilled ? $", puffs {host[3]} / {guest[3]}" : "");
            if (!_dyingTries.TryGetValue(step, out var tries)) _dyingTries[step] = tries = new List<string>();
            tries.Add(said + (miss == "" ? "" : $" (no try: {miss}; host {here}, guest {there})"));
            if (!good) _dyingWrong.Add(step);
        }

        private IEnumerator TryAnchors(string step, int before)
        {
            const int Bolts = 3; // the first alone, then both
            yield return TakePlaces();
            var archer = Wake("ThunderArcher", LeapFrom);
            HarmlessEnemy.Make(archer);
            yield return Wait(AwakeSec);
            Order(step == AnchorsTurnedAway ? TurnAwayOrder : DyingOrder);
            yield return Until("guest-holds-the-copy", LimitSec, () => GuestSays() == "ready");
            const string Throws = "ThunderArcherThunderAnchor";
            bool begun = Lives(archer) && archer.fsm.HasState(Throws) && archer.UpdateTargetInfo(-1f, false) != null;
            if (begun) archer.fsm.ChangeState(Throws, true);
            if (begun) yield return Within(LimitSec, () => _bolts >= Bolts);
            bool ended = Lives(archer) && _bolts == Bolts;
            if (step == AnchorsTurnedAway) yield return Wait(2f * HeldBack); // the guest's have asked by then
            if (Lives(archer)) Blow(archer);
            yield return Wait(2f * ShownSec);
            string here = DyingNow();
            yield return AskDying();
            string there = GuestSays();
            string[] host = here.Split(' '), guest = there.Split(' ');
            string miss = !begun ? "the attack did not begin" : !ended ? "the archer died before the moment came" : Num(guest[10]) >= Bolts ? "the copy's anchors were not behind"
                : step == AnchorsTurnedAway && Num(guest[11]) < Bolts - 1 ? "the copy's anchors were not turned away" : "";
            if (miss != "" && Repeats(step, before))
            {
                yield return TryAnchors(step, before + 1);
                yield break;
            }
            if (!_dyingTries.TryGetValue(step, out var tries)) _dyingTries[step] = tries = new List<string>();
            tries.Add($"{host[9]} / {guest[9]} bolts, {guest[10]} of them before the word" + (miss == "" ? "" : $" (no try: {miss}; host {here}, guest {there})"));
            if (miss != "" || host[9] != guest[9]) _dyingWrong.Add(step);
        }

        private void JudgeDying()
        {
            foreach (string step in DyingSteps)
                Sum(step, "on the host's screen / on the guest's: ", _dyingTries.TryGetValue(step, out var tries) ? tries : new List<string>(), _dyingWrong.Contains(step));
        }
    }
}
#endif

#if DEBUG
using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // A case of attack-meets (AttackMeetsProof.cs says what it shows and when it fails): an attack that asks, late, how far away somebody is.
    internal sealed partial class AttackMeetsProof
    {
        private const string OnTheGuest = "guest", OnTheHost = "host";
        private const float OutOfStab = 7f, StabsSec = 1.2f, AttackEndsSec = 4f; // units; his stabs reach 5
        private const int FarStab = 1, FarTries = 4; // the middle one of three

        private static bool _farHere;     // on this screen somebody is out of reach
        private static bool _asksFar;     // such a case is on
        private static readonly Vector2 NoStab = new Vector2(1234f, 0f);
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueTeleStrikeState, Attack?> StabAttack =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueTeleStrikeState, Attack?>("currentATK");

        private static void NoteDistances()
        {
            _farHere = _asksFar = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "AttackTarget"),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StabBegins)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StabIsOver)));
            // Only the answer: were the place itself moved, his stab would strike there (rehearsal 2026-12-31_04-18-33, 7 units apart).
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AsksDistance), "ToStab"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(IsFar)));
        }

        // Both screens, with the order.
        private static void AskFar(PartCase one, string where, bool isHost)
        {
            _asksFar = one.Far;
            _farHere = one.Far && where == (isHost ? OnTheHost : OnTheGuest);
            if (_farHere) Diagnostics.SyncRecorder.StepApart("somebody is out of reach on one screen");
        }

        private static void IsFar(ref float here, int number)
        {
            if (_farHere && number == FarStab) here = OutOfStab * OutOfStab;
        }

        private static void StabBegins(ThunderRogue.ThunderRogueTeleStrikeState __instance)
        {
            if (!_asksFar) return;
            if (StabAttack(__instance) is Attack attack && attack != null) attack.knockbackOverwriteVector = NoStab;
        }

        private static void StabIsOver(ThunderRogue.ThunderRogueTeleStrikeState __instance)
        {
            if (_asksFar && StabAttack(__instance) is Attack attack && attack != null && attack.knockbackOverwriteVector != NoStab) _parts++;
        }

        // host
        private IEnumerator TryFar(PartCase one, int index, Enemy enemy)
        {
            string detail = "";
            foreach (string where in new[] { OnTheGuest, OnTheHost })
            {
                int meant = where == OnTheHost ? 2 : 3, here = 0;
                string there = "";
                bool played = false;
                for (int i = 0; i < FarTries && !played; i++)
                {
                    if (enemy == null || enemy.health.CurrentHealthValue <= 0)
                    {
                        enemy = Fresh(one);
                        yield return Wait(AwakeSec);
                        yield return Until(5f, () => IsAwake(enemy));
                    }
                    bool ready = false, free = false, met = false;
                    string state = StateOf(enemy, one.State);
                    yield return Until(AttackSec, () => MayBegin(enemy, one.State));
                    KeepStill(enemy, true);
                    StandAt(enemy, _home + Beside * _up);
                    yield return Wait(ThereTooSec);
                    Order(Parts, index.ToString(), where);
                    yield return Until(LimitSec, () => ready = GuestSays() != "");
                    yield return Until(LimitSec, () => free = MayBegin(enemy, one.State));
                    _partOf = _kind = one.State;
                    _once = null;
                    _effect = one.Effect;
                    _sound = _hum = null;
                    _madeIn = null;
                    _make = one.Make;
                    _addsUp = false;
                    AskFar(one, where, true);
                    KeepStill(enemy, false);
                    bool begins = ready && free && state != "" && enemy.UpdateTargetInfo(-1f, false) != null;
                    _parts = 0;
                    if (begins) enemy.fsm.ChangeState(state, true);
                    yield return Until(AttackSec, () => enemy.fsm.currentState.GetType() != one.State || (met = TryTouch(enemy, Wizard(0))));
                    yield return Wait(StabsSec);
                    yield return Until(AttackEndsSec, () => enemy == null || enemy.health.CurrentHealthValue <= 0 || enemy.fsm.currentState.GetType() != one.State);
                    if (enemy != null) KeepStill(enemy, true);
                    here = _parts;
                    played = begins && met && here == meant;
                    AskFar(new PartCase { Name = "" }, "", true);
                    _partOf = null;
                    _effect = null;
                    Order(Count);
                    yield return Until(LimitSec, () => GuestSays() != "");
                    there = GuestSays().Split(' ')[0];
                    detail += $"out of reach on the {where}'s screen: {here} / {there} on the host's / on the guest's{(played ? "" : " (does not count)")}; ";
                    if (enemy != null) Blow(enemy);
                    yield return Wait(ShownSec);
                }
                if (played && there == here.ToString() && _fault == "") continue;
                Tell(one.Name, false, (played ? "" : "nothing was tested: ") + detail + _fault);
                yield break;
            }
            Tell(one.Name, true, detail);
        }
    }
}
#endif

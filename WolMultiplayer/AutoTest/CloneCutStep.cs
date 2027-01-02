#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cut-guest of clone-late and clone-late-versus. Both clones of the guest's Chaos Clone Dash rest on both screens. The guest dashes again, and the host's wizard never does: its press waits there
    // (the test holds it) until a blow has come, and meets the stun. On the guest's screen both clones have dashed along by then. The host's rest until their own clock is over, and dash to their wizard
    // (clear-view-versus-who 2027-01-02_06-37-15, 51.6 s: they faded up to 13 units apart).
    // Judged by whether the guest's went off by their clock too, and where each clone's second dash was over on each screen.
    // Without the fix: in CloneDashes.NeverWas "return;" first. Expected then: it fails, the guest's clones fade some units beside the host's.
    internal sealed partial class CloneLateProof
    {
        private const string Cut = "cut-guest", Rest = "rest-there", Along = "along", CutArm = "cutarm", CutGo = "cutgo", CutDash = "cutdash", CutCount = "cutcount", Second = "the second dash";
        private const int SaidOfEach = 5, SecondDash = 2;
        private const float DashSpeed = 50f, Beyond = 0.1f; // its dash ends by the clock, so a step of the game sooner or later (CloneCornerProof)
        private const float FewestDegrees = 15f;            // between the way along with the wizard and the host's: with less the step would show nothing
        private const string OnlyHere = "the guest's second dash is one that the host's wizard never does";
        private static readonly AccessTools.FieldRef<ChaosClone, bool> ToItsWizard = AccessTools.FieldRefAccess<ChaosClone, bool>("dashToParent");
        private static readonly AccessTools.FieldRef<ChaosClone, FSM> States = AccessTools.FieldRefAccess<ChaosClone, FSM>("fsm");

        private sealed class Seen2
        {
            public ChaosClone It = null!;
            public int Alongs, Dashes;       // how often it began its second dash along with its wizard, and by its own clock
            public float AlongWay, Began;    // degrees; when it last began it
            public Vector2 From, Faded;
        }

        private readonly List<Seen2> _cut = new List<Seen2>();
        private bool _cuts, _again;
        private Vector2 _way = Vector2.right;
        private static bool _holdsPress; // host

        private void WatchCut()
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CloneLateProof), name) { priority = Priority.Last };
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneDashState), "OnEnter"), postfix: Own(nameof(SecondBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneSlideState), "OnEnter"), postfix: Own(nameof(SecondIsOver)));
            if (Test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(CloneLateProof), nameof(MeetsNoPress)));
        }

        private static bool MeetsNoPress() => !_holdsPress;

        private static Seen2? InSecond(ChaosClone clone) => _running == null || !_running._cuts || Dashes(clone) != SecondDash ? null : _running._cut.Find(one => ReferenceEquals(one.It, clone));

        private static void SecondBegins(ChaosClone.CloneDashState __instance)
        {
            var clone = __instance.parent;
            if (!(InSecond(clone) is Seen2 seen)) return;
            var way = Way(clone);
            if (ToItsWizard(clone)) seen.Dashes++;
            else
            {
                seen.Alongs++;
                seen.AlongWay = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
            }
            seen.Began = Time.unscaledTime;
            seen.From = clone.transform.position;
        }

        private static void SecondIsOver(ChaosClone.CloneSlideState __instance)
        {
            if (InSecond(__instance.parent) is Seen2 seen) seen.Faded = __instance.parent.transform.position;
        }

        private bool AllRest => _cut.Count == Clones && _cut.All(one => one.It != null && Dashes(one.It) == SecondDash - 1 && States(one.It)?.currentStateName == "Idle");

        private IEnumerator CutStep(Attempt attempt, Vector2? found)
        {
            if (!(found is Vector2 start))
            {
                attempt.Miss("no room for the clones: " + TestWall.InTheWay);
                yield break;
            }
            HostPlaces.Put(Wizard(Guest), start);
            HostPlaces.Put(Wizard(0), start + 0.5f * Vector2.left); // the clones stay on the other side
            yield return Wait(SettleSec);
            string nth = attempt.Number.ToString(CultureInfo.InvariantCulture);
            Order(CutArm, nth);
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            Order(CutGo, nth);
            yield return Within(AfterSec, () => AllRest && GuestSays() == Rest);
            _holdsPress = true;
            SyncRecorder.PressHeld(Guest, true);
            Order(CutDash, nth);
            yield return Within(AfterSec, () => GuestSays() == Along, orNot: "the try is missed then");
            float struck = Time.unscaledTime;
            bool isHit = MomentHooks.Apply(MomentThing.Blow, Guest);
            _holdsPress = false;
            SyncRecorder.PressHeld(Guest, false);
            yield return Wait(GoneSec); // both clones
            Order(CutCount, nth);
            yield return Within(LimitSec, () => GuestSays() != "");
            float[]? there = Numbers(GuestSays());
            Order("over", "2", nth); // wipes the answer
            yield return Wait(SettleSec);
            if (!isHit || there == null || _cut.Count != Clones)
            {
                attempt.Miss($"the blow came: {isHit}; clones: {_cut.Count} on the host, {(there == null ? "not all" : "as many")} on the guest");
                yield break;
            }
            float off = 0f, turned = 0f, byClock = float.MaxValue;
            bool met = true;
            var said = new List<string>();
            for (int i = 0; i < Clones; i++)
            {
                var here = _cut[i];
                int at = i * SaidOfEach;
                var way = here.Faded - here.From;
                float degrees = Mathf.Abs(Mathf.DeltaAngle(there[at + 1], Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg)), apart = Vector2.Distance(here.Faded, new Vector2(there[at + 3], there[at + 4]));
                met &= here.Alongs == 0 && here.Dashes == 1 && here.Began > struck && there[at] == 1f;
                off = Mathf.Max(off, apart);
                byClock = Mathf.Min(byClock, there[at + 2]);
                turned = Mathf.Max(turned, degrees);
                said.Add($"clone {i + 1}: along with its wizard {there[at]:F0} times on the guest and {here.Alongs} on the host, {degrees:F0} degrees beside the host's way; by its clock {there[at + 2]:F0} and {here.Dashes} times, "
                    + $"{1000f * (here.Began - struck):F0} ms after the blow on the host; {Second} was over {apart:F2} units from the host's");
            }
            string detail = string.Join("; ", said.ToArray());
            if (!met || turned < FewestDegrees) attempt.Miss("the clones did not dash along on the guest's screen alone, and another way; " + detail);
            else if (byClock > 0f && off <= DashSpeed * Time.fixedDeltaTime + Beyond) Test.Pass(Cut, detail);
            else Test.Fail(Cut, detail);
        }

        private static float[]? Numbers(string said)
        {
            string[] parts = said.Split(',');
            return parts.Length != Clones * SaidOfEach ? null : parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        }

        // Both screens, every frame.
        private bool ObeysCut(string[] order, bool isNew)
        {
            switch (order[1])
            {
                case CutArm:
                    var wizard = Wizard(Guest);
                    _cuts = true;
                    _go = _pressed = _again = false;
                    _way = Vector2.right;
                    _walkUntil = _releaseAt = -1f;
                    _cut.Clear();
                    if (!IsFree(wizard)) return true;
                    if (wizard.assignedSkills[DashSlot]?.skillID != Player.ChaosCloneDash.staticID)
                    {
                        wizard.AssignSkillSlot(DashSlot, Player.ChaosCloneDash.staticID, false, false);
                        return true;
                    }
                    wizard.cooldownManager.ResetCooldowns();
                    Answer(order, Ready);
                    return true;
                case CutGo:
                    _go = true;
                    if (!Test.IsHostRole && AllRest) Answer(order, Rest);
                    return true;
                case CutDash:
                    if (isNew && !Test.IsHostRole)
                    {
                        SyncRecorder.StepApart(OnlyHere);
                        _again = true;
                    }
                    if (!Test.IsHostRole && _cut.Count == Clones && _cut.All(one => one.Alongs > 0)) Answer(order, Along);
                    return true;
                case CutCount:
                    if (isNew && !Test.IsHostRole) Answer(order, _cut.Count != Clones ? Nothing : string.Join(",", _cut.SelectMany(one => new[] { one.Alongs, one.AlongWay, one.Dashes, one.Faded.x, one.Faded.y })
                        .Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray()));
                    return true;
                default: return false;
            }
        }
    }
}
#endif

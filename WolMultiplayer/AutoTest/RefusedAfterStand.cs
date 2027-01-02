#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A thing of a first cast stands and has had nothing to do for more than 2 s. Then the first guest presses the same arcana
    // again, and the host refuses that press as refused-sweep does. On every screen:
    //   only the first cast's things stand, the second press has left none
    //   what the first cast's things make from then on stays: none of its attacks is taken back
    //   the sentry, which gets its target only after the refusal, shoots as many arrows as it holds, and they hit
    //   the wards go on pulsing
    //   on a guest, what the first cast's things make is booked on the first press, not on the newer one (LateMakers). This does
    //   not depend on timing: without "LightningWard.OnPulseActivate" in LateMakers.cs the bursts of the pulses are booked on the
    //   refused press, and row refused-after-UseLightningWard fails
    // Without the line `new Later(typeof(AirSentry), "Update")` of CastMakers.cs the sentry's arrows are booked on the refused
    // press and go: row refused-after-UseAirSentry fails. The wards have attacks of their own that protect them without it; their
    // rows show that the second press takes nothing of the first. No arcana of the game makes a turret or a shooting familiar
    // (nothing constructs SummonTurretState, nothing calls ProjectileFamiliar.InitParams), so there is no row for one.
    internal sealed partial class RefusedSweepProof
    {
        private const string Sentry = "UseAirSentry";
        private static readonly string[] Standing = { Sentry, "UseLightningWard", "UseChaosWard" };
        // CastLedger.OthersSec is 2: an attack that is younger protects the others of its arcana.
        private const float QuietSec = 2.5f, SentryStaysSec = 40f, TargetAfterSec = 0.3f, WardAfterSec = 2f, ShotsLimitSec = 12f, Far = 3f;

        private bool _standing;
        private readonly HashSet<int> _first = new HashSet<int>(); // what the first cast left standing, on this screen
        private int _holds;                                         // arrows in the first sentry
        private readonly Dictionary<int, int> _shots = new Dictionary<int, int>(); // by maker: arrows, or pulses after the second press
        private readonly Dictionary<Attack, int> _named = new Dictionary<Attack, int>();
        private int _by, _hits;
        private ushort _firstPress;
        private readonly Dictionary<Attack, ushort> _booked = new Dictionary<Attack, ushort>(); // guest: the press of each as it was named
        private bool _second;
        private Enemy? _target; // host
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("RefusedAfterStand", true, 0);

        private System.Type Kind => _id == Sentry ? typeof(AirSentry) : typeof(Ward);

        private List<Component> Those() => SceneThings.All(Kind).Cast<Component>().ToList();

        private void WatchStanding()
        {
            var h = F4Patches.Harmony;
            var after = new HarmonyMethod(typeof(RefusedSweepProof), nameof(MakingEnds));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), nameof(AirSentry.CreateArrow)),
                prefix: new HarmonyMethod(typeof(RefusedSweepProof), nameof(Arrow)), finalizer: after);
            foreach (var type in new[] { typeof(Ward), typeof(LightningWard), typeof(ChaosWard) })
            {
                var pulse = AccessTools.DeclaredMethod(type, nameof(ChaosWard.OnPulseActivate));
                if (pulse != null) h.Patch(pulse, prefix: new HarmonyMethod(typeof(RefusedSweepProof), nameof(Pulse)), finalizer: after);
            }
            var named = new HarmonyMethod(typeof(RefusedSweepProof), nameof(Named)) { priority = Priority.Last }; // after RefusedAttacks
            h.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.SetAttackInfo), new[] { typeof(string), typeof(string), typeof(int), typeof(bool) }), postfix: named);
            h.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.SetAttackInfo), new[] { typeof(AttackInfo), typeof(int) }), postfix: named);
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)),
                prefix: new HarmonyMethod(typeof(RefusedSweepProof), nameof(Hit)) { priority = Priority.First });
        }

        // __state: who was making before. A ward's pulse calls that of the base, which is watched too.
        private static void Arrow(AirSentry __instance, out int __state)
        {
            var test = _running;
            __state = test?._by ?? 0;
            if (test == null) return;
            test._by = __instance.GetInstanceID();
            test.Count(test._by);
        }

        private static void Pulse(Ward __instance, out int __state)
        {
            var test = _running;
            __state = test?._by ?? 0;
            if (test == null) return;
            test._by = __instance.GetInstanceID();
            if (test._second) test.Count(test._by);
        }

        private static void MakingEnds(int __state)
        {
            if (_running != null) _running._by = __state;
        }

        private void Count(int by)
        {
            _shots.TryGetValue(by, out int many);
            _shots[by] = many + 1;
        }

        private static void Named(Attack __instance)
        {
            var test = _running;
            if (test == null || test._by == 0) return;
            test._named[__instance] = test._by;
            if (RefusedAttacks.TryPress(__instance, out ushort press)) test._booked[__instance] = press;
        }

        // Also a blow that does nothing on a guest: the arrow has come to the knight on this screen.
        private static void Hit(Health __instance, AttackInfo __0)
        {
            var test = _running;
            if (test != null && __0 != null && __0.skillID == test._id && __instance.GetComponent<Enemy>() != null) test._hits++;
        }

        // Every screen: "stands" as soon as the first cast has its things there.
        private string Stands()
        {
            if (_first.Count > 0) return "stands";
            var those = Those();
            // A sentry flies for as long as its flight lasts, and empties itself where that ends, also at a wall. It is held where
            // it is, or the longer flight below takes it into the wall before it has a target (refused-after-stand on combined-462).
            foreach (var sentry in those.OfType<AirSentry>())
            {
                sentry.moveSpeed = 0f;
                var body = sentry.GetComponent<Rigidbody2D>();
                if (body != null) body.velocity = Vector2.zero;
            }
            if (those.Count == 0 || !IsFree(Wizard(Guest))) return "no";
            var arcana = Wizard(Guest).assignedSkills;
            for (int skill = 1; skill < arcana.Length && skill < InputState.Skills; skill++)
                if (arcana[skill] != null && arcana[skill].skillID == _id) _firstPress = AttackDice.LastCast(Guest, skill).Press;
            foreach (var one in those)
            {
                _first.Add(one.GetInstanceID());
                if (one is AirSentry sentry)
                {
                    _holds = sentry.sentryCount;
                    // It waits for its target longer than its flight would last.
                    sentry.flyTime = sentry.lifeTime = SentryStaysSec;
                    sentry.RefreshFlightTime(false);
                }
            }
            return "stands";
        }

        // What stands now is not of the second press, though it has the same name.
        private void SecondBegins()
        {
            Wizard(Guest).cooldownManager.ResetCooldowns();
            _before = new HashSet<int>(Things().Keys);
            _namesBefore = new HashSet<string>();
            _madeHere = false;
            _second = true;
            RefusedAttacks.Gone.Clear();
        }

        private string Kept()
        {
            var wrong = new List<string>(_errors);
            var there = Those();
            int others = there.Count(one => !_first.Contains(one.GetInstanceID()));
            if (others > 0) wrong.Add($"{others} stand of the second press");
            int taken = RefusedAttacks.Gone.Count(attack => _named.TryGetValue(attack, out int by) && _first.Contains(by));
            if (taken > 0) wrong.Add($"{taken} attacks of the first cast taken back");
            if (!Test.IsHostRole)
            {
                var ofFirst = _booked.Where(p => _named.TryGetValue(p.Key, out int by) && _first.Contains(by)).ToList();
                int other = ofFirst.Count(p => p.Value != _firstPress);
                if (other > 0) wrong.Add($"{other} attacks of the first cast booked on another press than {_firstPress}");
                if (ofFirst.Count == 0 && _id != "UseChaosWard") wrong.Add("nothing that the first cast's things made was booked");
            }
            int made = _shots.Where(p => _first.Contains(p.Key)).Sum(p => p.Value);
            if (_id == Sentry)
            {
                if (made != _holds) wrong.Add($"{made} of {_holds} arrows");
                if (_hits == 0) wrong.Add("no arrow came to the knight");
            }
            else
            {
                if (there.Count - others != _first.Count) wrong.Add($"{there.Count - others} of {_first.Count} wards left");
                if (made == 0) wrong.Add("no pulse since");
            }
            return wrong.Count == 0 ? "ok" : string.Join(", ", wrong.ToArray());
        }

        private IEnumerator PlayStanding()
        {
            foreach (string id in Standing)
            {
                _expected++;
                yield return StandingRow(id);
            }
        }

        private IEnumerator StandingRow(string id)
        {
            string name = "refused-after-" + id;
            string[] what = { id, "0" };
            var problems = new List<string>();
            // The wards of the row before are gone first.
            yield return Within(SettleLimitSec, () => SceneThings.All<Ward>().Length == 0);
            Turn(id, false);
            PlaceWizards(id);
            Order("arm", what);
            yield return Within(ArmLimitSec, () => AllSay(s => s == "ready"));
            if (!AllSay(s => s == "ready")) problems.Add($"not ready: host '{_mine}', guest '{GuestSays()}', other guest '{GuestSays(Friend)}'");

            Order("first", what[0], what[1], Say.Placed[Guest].ToString());
            yield return Within(LimitSec, () => AllSay(s => s == "stands"));
            if (!AllSay(s => s == "stands")) problems.Add($"the first cast: host '{_mine}', guest '{GuestSays()}', other guest '{GuestSays(Friend)}'");
            yield return Wait(QuietSec);

            _holding = true;
            _madeAtStrike = false;
            _heldAt = 0f;
            SyncRecorder.PressHeld(Guest, true);
            Order("cast", what[0], what[1], Say.Placed[Guest].ToString());
            yield return Within(LimitSec, () => !_holding);
            bool struck = !_holding, made = _madeAtStrike;
            if (_holding)
            {
                _holding = false;
                SyncRecorder.PressHeld(Guest, false);
            }
            if (!struck || !made) problems.Add(struck ? "the second press made nothing before the blow" : "the second press was no cast");

            yield return Wait(TargetAfterSec);
            if (id == Sentry)
            {
                var sentry = SceneThings.All<AirSentry>().FirstOrDefault(one => _first.Contains(one.GetInstanceID()));
                if (sentry == null) problems.Add("the host's sentry is gone before it had a target");
                else
                {
                    _target = Enemy.Spawn("Knight", (Vector2)sentry.transform.position + Far * Vector2.up, Level.levelContainer, false, true, false, true, false);
                    KeepAlive(_target.health, _survive, true);
                    HarmlessEnemy.Make(_target);
                }
                yield return Within(ShotsLimitSec, () => SceneThings.All<AirSentry>().Length == 0);
                yield return Wait(AgainSec); // the last arrow flies
            }
            else yield return Wait(WardAfterSec);
            yield return Ask("kept", what, problems, "after the refusal");
            if (_entered != 1) problems.Add($"the host cast {_entered} times");

            _rows++;
            if (made) _forced++;
            string detail = $"{_first.Count} stood, {_shots.Where(p => _first.Contains(p.Key)).Sum(p => p.Value)} arrows or pulses, {_hits} hits on the host's screen";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, string.Join("; ", problems.ToArray()) + " (" + detail + ")");

            if (_target != null)
            {
                KeepAlive(_target.health, _survive, false);
                _target.health.TakeDamage(new AttackInfo { skillID = "RefusedAfterStand", damage = 99999 });
                _target = null;
            }
        }

        private void JudgeStanding()
        {
            string detail = $"{_rows} of {_expected} rows, {_forced} with something made by the refused press";
            if (_expected == Standing.Length && _rows == _expected && _forced == _rows) Test.Pass("all-after-stand", detail);
            else Test.Fail("all-after-stand", detail);
        }

        private void ForgetStanding()
        {
            _first.Clear();
            _shots.Clear();
            _named.Clear();
            _booked.Clear();
            _firstPress = 0;
            _holds = _by = _hits = 0;
            _second = false;
            RefusedAttacks.Gone.Clear();
        }
    }
}
#endif

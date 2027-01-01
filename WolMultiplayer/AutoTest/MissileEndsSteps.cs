#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // More steps of missile-cloud and missile-cloud-versus, each with a missile of the guest's own wizard and one of the host's. One missile, on both screens alike.
    //   circles-on-*             on the guest's screen somebody is just in reach, on the host's nobody: the guest's circles as long as the host's and ends where that does
    //   ends-with-the-hosts-*    the host's bursts early and somewhere else: the guest's bursts there too
    //   waits-for-the-end-*      something ends the guest's early: it waits, and bursts where the host's does
    //   touched-elsewhere-*      the guest's touches somebody first, the host's a little later and somewhere else, and both fly on: they end at one place. Without the fix: in GoesOn,
    //                            "flight.KnowsItsWay = true;": the guest's own fails with units apart
    //   touches-nobody-more-*    the same, and the guest's waits with its blow on, in versus at the other wizard: it touches nobody there. Without the fix: in MissilesPast.MayEnd leave out
    //                            "blow.enabled = false;": both modes fail with "could still strike", versus with a touch
    // Without the fix: in MissilesPast.cs, begin MaySetOff with "return true;": circles-on-* fail with "set off". Leave out what asks flight.End.MayEnd, and flight.End.Told: ends-with-* fail with
    // units apart, waits-for-* with "over too soon" or units apart.
    internal sealed partial class MissileCloudProof
    {
        private const string CirclesOn = "circles-on", EndsWith = "ends-with-the-hosts", WaitsFor = "waits-for-the-end", Elsewhere = "touched-elsewhere", NoMore = "touches-nobody-more";
        private const float NobodySec = 0.15f; // after so long the host's bursts
        private const float HereFirstSec = 0.03f; // so long after it set off the guest's touches
        private const float EarlySec = 0.1f;   // and the guest's would
        private const float InReachBy = 0.5f;  // less than MissileEnd.Edge
        private const float SamePlace = 0.3f, SameTime = 0.6f; // a round trip of 0.2 s, and the guest's begins first
        private const float LongestSec = 6f;
        private static readonly string[] Ends = { CirclesOn, EndsWith, WaitsFor, Elsewhere, NoMore };

        private static IEnumerable<string> EndSteps => Ends.SelectMany(kind => new[] { Guest, 0 }.Select(caster => EndStep(kind, caster)));

        private static string EndStep(string kind, int caster) => $"{kind}-{NameOf(caster)}";

        private int _endId, _endCaster;
        private string _endKind = "";
        private float _endMade, _endLived = -1f;
        private Vector2 _endAt;
        private bool _setOff, _cutShort;
        private static HomingMissile? _sees;  // guest: finds the other wizard wherever it is
        private static int _found;            // so often
        private static bool _endPatched;
        private static bool _touchesByTheTest; // the touch that the test makes in touched-elsewhere-*
        private static HomingMissile? _waits; // guest: from its end on, for touches-nobody-more
        private static int _waited, _couldStrike, _touched; // frames, frames with its blow on, touches

        private static void EndTouches(HomingMissile __instance, Entity? __0)
        {
            if (__0 != null && ReferenceEquals(__instance, _waits)) _touched++;
        }

        private static void FindsSomebody(Vector3 __1, float __2, ref TargetInfo? __result)
        {
            if (_sees == null || (Vector2)__1 != (Vector2)_sees.transform.position || !(_sees.parentEntity is Player wizard) || !Mathf.Approximately(__2, Range(_sees))) return;
            __result = Entity.GetTargetInfoFromObject(Wizard(1 - wizard.playerID).gameObject, __2 - InReachBy);
            _found++;
        }

        // Both screens: that touch shows no burst. The test makes it on purpose at two places, in versus 2.5 to 3.6 units apart, as its wizards stand 10 units from one another there (in
        // co-op one), and the comparison would take the two bursts for a fault of the mod (missile-cloud-versus 2026-12-31_18-57-50, 5 laps, six rows). The burst at its end is compared.
        private static bool TouchBursts() => !_touchesByTheTest;

        private static readonly AccessTools.FieldRef<HomingMissile, float> Range = AccessTools.FieldRefAccess<HomingMissile, float>("homingRadius");

        private IEnumerator PlayEnds(ICollection<string> wanted)
        {
            foreach (string kind in Ends)
                foreach (int caster in new[] { Guest, 0 })
                {
                    string name = EndStep(kind, caster);
                    if (!wanted.Contains(name)) continue;
                    Order("arm", "both");
                    yield return Within(LimitSec, () => Arm() && GuestSays() == "ready" && Cloud(Wizard(Guest)) != null); // the guest is ready before its copy here is
                    if (GuestSays() != "ready" || Cloud(Wizard(caster)) == null)
                    {
                        Test.Fail(name, $"the arcana was not there: the guest says \"{GuestSays()}\", its copy here {(Cloud(Wizard(Guest)) == null ? "has none" : "has it")}");
                        continue;
                    }
                    int id = OneOfTheTest + 1000 + ++_ends;
                    Order("end", kind, caster.ToString(), id.ToString());
                    yield return Within(LimitSec, () => GuestSays() != "");
                    BeginEnd(kind, caster, id);
                    yield return Within(LongestSec, () =>
                    {
                        WatchEnd();
                        return _endLived >= 0f && GuestSays().StartsWith("then ", StringComparison.Ordinal);
                    });
                    JudgeEnd(name, kind, GuestSays());
                }
        }

        private int _ends;

        private void JudgeEnd(string name, string kind, string says)
        {
            string here = $"the host's lived {_endLived:F2} s and ended at ({_endAt.x:F1}, {_endAt.y:F1}); guest {says}";
            string[] parts = says.Split(' ');
            if (_endLived < 0f || parts.Length != 9)
            {
                Check(name, false, "proves nothing: one of the two never ended; " + here);
                return;
            }
            float Number(int i) => float.Parse(parts[i], CultureInfo.InvariantCulture);
            bool setOff = parts[2] == "1";
            float lived = Number(3), apart = Vector2.Distance(_endAt, new Vector2(Number(4), Number(5)));
            string wrong = kind == CirclesOn && Number(1) == 0f ? "proves nothing: nobody was in reach on the guest's screen"
                : kind == CirclesOn && _setOff ? "proves nothing: the host's set off"
                : (kind == WaitsFor || kind == NoMore) && _endLived < EarlySec * 2f ? "proves nothing: the host's was over as early"
                : kind == Elsewhere && !_cutShort ? "proves nothing: the host's was over before it touched"
                : kind == NoMore && Number(6) < 2f ? "proves nothing: the guest's did not wait"
                : kind == NoMore && Number(8) > 0f ? "it touched somebody while it waited"
                : kind == NoMore && Number(7) > 0f ? "it could still strike while it waited"
                : kind == CirclesOn && setOff ? "set off on the guest's screen alone"
                : apart > SamePlace ? $"{apart:F1} units apart"
                : (kind == WaitsFor || kind == NoMore) && lived < _endLived - EarlySec ? "the guest's was over too soon"
                : Mathf.Abs(lived - _endLived) > SameTime ? $"{lived - _endLived:F2} s apart" : "";
            Check(name, wrong == "", (wrong == "" ? "" : wrong + "; ") + $"{here} (found somebody so often, set off, lived, where, frames in which it waited, could strike, touches), {apart:F2} units apart");
        }

        private void BeginEnd(string kind, int caster, int id)
        {
            var arcana = Cloud(Wizard(caster))!;
            Vector2 at = arcana.parent.attackOriginTrans.position;
            Diagnostics.SyncRecorder.StepApart("a missile that the test makes");
            AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "CreateHomingMissile")
                .Invoke(arcana, new object[] { at, Globals.GetCirclePositionVector(CirclePlaces, 0), false });
            _one = Made(arcana);
            AttackDice.Renumber(_one, id);
            if (!_endPatched)
            {
                _endPatched = true;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Entity), nameof(Entity.GetClosestTarget)), postfix: new HarmonyMethod(typeof(MissileCloudProof), nameof(FindsSomebody)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "OnTargetHit"), prefix: new HarmonyMethod(typeof(MissileCloudProof), nameof(EndTouches)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireExplosion), "SpawnExplosion"), prefix: new HarmonyMethod(typeof(MissileCloudProof), nameof(TouchBursts)));
            }
            _endKind = kind;
            _endId = id;
            _endCaster = caster;
            _endMade = Time.time;
            _endLived = -1f;
            _setOff = _cutShort = false;
            _found = _waited = _couldStrike = _touched = 0;
            _waits = null;
            Range(_one) = 0.01f; // it finds nobody by itself
            _sees = kind == CirclesOn && !Test.IsHostRole ? _one : null;
            MissilesPast.Ended = (one, where) =>
            {
                if (one != _endId || _endLived >= 0f) return;
                _endLived = Time.time - _endMade;
                _endAt = where;
            };
        }

        // Both screens, in each frame.
        private void WatchEnd()
        {
            if (_endKind == "" || _one == null || _endLived >= 0f) return;
            float since = Time.time - _endMade;
            if (_waits != null)
            {
                _waited++;
                if (_one.attackBox.collider.enabled) _couldStrike++;
            }
            if (_sees != null && Orbits(_one)) Range(_one) = Vector2.Distance(_one.transform.position, Wizard(1 - _endCaster).transform.position) + InReachBy;
            _setOff |= ShotTargetSync.HomesNow(_one);
            if (_endKind == CirclesOn) return;
            if (!_setOff)
            {
                if (since < StrikeAfterSec) return;
                Target(_one) = Entity.GetTargetInfoFromObject(Wizard(1 - _endCaster).gameObject, 0f);
                Orbits(_one) = false;
                AccessTools.DeclaredMethod(typeof(HomingMissile), "StartHoming").Invoke(_one, null); // its collider is still off, so it touches nobody
                return;
            }
            if (_endKind == Elsewhere)
            {
                if (_cutShort || since < StrikeAfterSec + (Test.IsHostRole ? NobodySec : HereFirstSec)) return;
                _cutShort = true;
                if (Test.IsHostRole) _one.transform.position += (Vector3)Aside;
                _touchesByTheTest = true;
                try { AccessTools.DeclaredMethod(typeof(HomingMissile), "OnTargetHit").Invoke(_one, new object?[] { null }); }
                finally { _touchesByTheTest = false; }
                return;
            }
            if (_cutShort || since < StrikeAfterSec + (Test.IsHostRole ? NobodySec : EarlySec) || Test.IsHostRole != (_endKind == EndsWith)) return;
            _cutShort = true;
            if (Test.IsHostRole) _one.transform.position += (Vector3)Aside;
            if (_endKind == NoMore)
            {
                Vector3 other = Wizard(1 - _endCaster).hurtBoxTransform.position;
                _one.transform.position = new Vector3(other.x, other.y, _one.transform.position.z);
                _one.attackBox.collider.enabled = true;
                _waits = _one;
            }
            _one.ResetProjectile();
        }

        private string EndText() => string.Format(CultureInfo.InvariantCulture, "then {0} {1} {2:F2} {3:F2} {4:F2} {5} {6} {7}", _found, _setOff ? 1 : 0, _endLived, _endAt.x, _endAt.y, _waited, _couldStrike, _touched);
    }
}
#endif

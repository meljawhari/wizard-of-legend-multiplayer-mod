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
    // More cases of last-shots, for repairs that only whole runs stood for.
    //   SkeletonMage-arm-held   while the fireballs of a mage hang there, on a guest's screen too its arm stays up: the picture of the cast never gets
    //                           past its half. Without the fix: in MageVolley.cs, Before, leave out "else if (!Fired(__instance)) __instance.OnProjectileHold();".
    //                           Looked at in all the tries with a skeleton mage above; a waiting copy is what SkeletonMage-left and -fired make.
    //                           Only fireballs of the volley that runs: until its first step a mage's fields still tell of the volley before
    //   WindZoneEnemy-walk-sound, FrostZoneEnemy-walk-sound   the guest's copy is told to walk to where it stands, as when its own dice name a place
    //                           close by: the wind or the chime of the walk sounds there all the same. Without the fix: in EnemyStateSync.cs, EndState,
    //                           leave out "&& !(puppet.Entity.fsm.currentState is ZoneEnemy.ZoneRepositionState)"
    //   SuperRogue-clone-place  the host's super rogue moves a clone elsewhere and lets it lunge; the guest's copy is shown 0.3 s late in its place, as
    //                           after news that came late. It lunges from the new place. Without the fix: in EnemyStateSync.cs leave out
    //                           "if (news.Jumps) netId.ShownLate = netId.Late;"
    //                           Or, for the first of the two clones, leave out PutBeforeItsState in SceneEnemySyncPatch.cs: 5 units and more from the host's place
    //   summoned-health         the guest hears nothing of the stream while a super rogue calls a clone: it starts with the host's 5 all the same, not with the 140 of its kind.
    //                           Without the fix: in SpawnSyncPatch.cs tell guests at once (EnemyStateSync.HostTell with payload) instead of SummonedHealth.Tell
    //   EarthMage-rock-at-hand  the host's wizard stands where an earth mage lifts its rock: it breaks at him as it is thrown, and the mage leaves its attack in the next
    //                           frame. The guest's copy is 0.1 s of game time behind, as in a slow motion, and throws first all the same: the burst of air and its sound come.
    //                           Without the fix: in EnemyStateSync.cs, TakeState, leave out the part with "HostSteps == RockThrown": 0 thrown on the guest's screen
    //   Knight-hit-and-taken    the host's blow hurts a knight, and the knight is gone in the next frame without dying, as a dove that flies off. The guest's copy goes
    //                           while the look of the blow waits: its spark and its sound come all the same. Without the fix: in EnemyStateSync.cs, ClientKill, put
    //                           "death.Vanished ||" back into the line before FellPlace. Expected then: 0 looks
    internal sealed partial class LastShotsProof
    {
        private const string ArmHeld = "SkeletonMage-arm-held", ClonePlace = "SuperRogue-clone-place", HitAndTaken = "Knight-hit-and-taken", WalkSound = "-walk-sound";
        private const string CloneState = "Lunge", WalkState = "Reposition";
        private const float ArmUpTo = 0.5f, CloneLate = 0.3f, Near = 2f, LeapsFar = 4f, WalkSec = 2.5f, WalkOff = 3f;

        private const string SummonedHealthCase = "summoned-health", Deaf = "deaf";
        private const float DeafSec = 0.4f; // from the order on: the clone comes within it. Longer, and the host's enemies walk away from copies that stand (1.5 s: 54 rows)
        private static readonly List<string> _clonesBegin = new List<string>(); // health and maximum of each clone as it starts
        private readonly List<string> _begins = new List<string>();
        private bool _beginsWrong;

        private const string AtHand = "EarthMage-rock-at-hand", RockLags = "rock-lags";
        private const float RockBeside = 1f, RockLag = 0.1f, LeavesWithin = 0.05f; // by itself it leaves 0.07 s or more after its throw
        private static bool _rockLags; // guest
        private readonly List<string> _atHand = new List<string>();
        private bool _atHandWrong;

        private static bool _walkHere, _walkAway; // guest: a walk ends where it begins; host: it takes a while
        private static int _walkSounds;
        private static Vector2 _walkWay;
        private bool _cloneWatch;
        private readonly HashSet<int> _lunged = new HashSet<int>();
        private float _lungeOff, _armFar;
        private int _lunges, _armLooks;

        private static readonly AccessTools.FieldRef<ZoneEnemy.ZoneRepositionState, Vector2> WalkTo =
            AccessTools.FieldRefAccess<ZoneEnemy.ZoneRepositionState, Vector2>("targetLocation");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Hanging =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("projectilesCreated");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Flew =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("projectilesFired");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Begun =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("attackInitalized");
        private static readonly AccessTools.FieldRef<Enemy.SkillState, string> CastPicture =
            AccessTools.FieldRefAccess<Enemy.SkillState, string>("castingAnimName");

        private void PatchMore()
        {
            _walkHere = _walkAway = _rockLags = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMage.EarthMageShootRockState), "SummonBoulder"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(RockIsThere)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ZoneEnemy.ZoneRepositionState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(WalkBegins)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(WalkSounds)));
            PatchNobody(); // LastShotsNobody.cs
            PatchDying(); // LastShotsDying.cs
        }

        private static void WalkBegins(ZoneEnemy.ZoneRepositionState __instance)
        {
            if (!_walkHere && !_walkAway) return;
            Vector2 stands = __instance.parent.transform.position;
            WalkTo(__instance) = _walkHere ? stands : stands - WalkOff * _walkWay;
        }

        // The clock of its wind-up begins right after this call, so it is made longer in the next WindupUpdate (HoldsRock).
        private static void RockIsThere() => _rockIsNew = _rockLags;
        private static bool _rockIsNew;

        private static void RockWaits(EarthMage.EarthMageShootRockState rock)
        {
            if (!_rockIsNew) return;
            _rockIsNew = false;
            ChaosStopwatch.Stop(rock.windupStopwatchID);
            rock.windupStopwatchID = ChaosStopwatch.Begin(rock.StdWindupTime + RockLag, false, 0f, 0, 0);
        }

        private static void WalkSounds(string __0)
        {
            if (__0 == "WindAmbience" || __0 == "IceChime") _walkSounds++;
        }

        // True: the order is one of these.
        private bool ObeyMore(string[] order, bool isNew)
        {
            if (isNew && order[1] == "arm") EnemyStateSync.WordLate = 0f;
            if (isNew && (order[1] == "arm" || order[1] == FromNowOn)) { _rockLags = false; HitNumbers.AfterHealth = false; }
            if (isNew && order[1] == "arm") { _walkHere = _walkAway = _cloneWatch = _rockLags = _rockIsNew = false; }
            if (!Test.IsHostRole) LookAtArms();
            if (_cloneWatch) LookAtClones();
            if (ObeyDying(order, isNew)) return true;
            if (ObeyLong(order, isNew)) return true; // LastShotsLong.cs
            if (ObeyNobody(order, isNew)) return true;
            if (ObeyEnds(order, isNew)) return true; // LastShotsEnds.cs
            switch (order[1])
            {
                case Deaf:
                    if (isNew) _clonesBegin.Clear();
                    if (isNew && !Test.IsHostRole)
                    {
                        EnemyStateSync.WordLate = DeafSec;
                        EnemyStateSync.WordIsLate();
                    }
                    Answer(order, "ready");
                    return true;
                case "clones-begin": Answer(order, ClonesBegin()); return true;
                case "walk-here":
                    if (isNew)
                    {
                        _walkSounds = 0;
                        _walkWay = _up;
                        _walkHere = !Test.IsHostRole;
                        _walkAway = Test.IsHostRole;
                    }
                    Answer(order, "ready");
                    return true;
                case WordLate:
                    if (isNew && !Test.IsHostRole)
                    {
                        EnemyStateSync.WordLate = WordLateSec;
                        AttackBeats.HeldForWord = false;
                    }
                    Answer(order, "ready");
                    return true;
                case NumberLate:
                    if (isNew && !Test.IsHostRole)
                    {
                        _rockLags = true;
                        HitNumbers.AfterHealth = true;
                    }
                    Answer(order, "ready");
                    return true;
                case WordHeard:
                    Answer(order, _heard.ToString(CultureInfo.InvariantCulture) + (AttackBeats.HeldForWord ? WaitedForWord : ""));
                    return true;
                case RockLags:
                    if (isNew) { _rockLags = !Test.IsHostRole; _heard = 0; }
                    Answer(order, "ready");
                    return true;
                case "taken":
                    if (isNew) HitLooks.OverNobody = 0;
                    Answer(order, "ready");
                    return true;
                case "taken-looks": Answer(order, HitLooks.OverNobody.ToString(CultureInfo.InvariantCulture)); return true;
                case "walked": Answer(order, _walkSounds.ToString(CultureInfo.InvariantCulture)); return true;
                case "clone-watch":
                    if (isNew) { _cloneWatch = !Test.IsHostRole; _lunged.Clear(); _lunges = 0; _lungeOff = 0f; }
                    Answer(order, "ready");
                    return true;
                case "cloned":
                    Answer(order, $"{_lunges} {_lungeOff.ToString("F1", CultureInfo.InvariantCulture)}");
                    return true;
                case "arms":
                    Answer(order, $"{_armLooks} {_armFar.ToString("F2", CultureInfo.InvariantCulture)}");
                    return true;
                default: return false;
            }
        }

        private void LookAtArms()
        {
            foreach (var enemy in LivingEnemies())
            {
                if (!enemy.name.StartsWith("SkeletonMage") || !(enemy.fsm?.currentState is Mage.BaseSpreadShotState volley)) continue;
                // OnEnter clears only attackInitalized. In the "late" tries this test holds back the copy's first step, and its arm falls: that is no hanging fireball.
                if (!Begun(volley) || !Hanging(volley) || Flew(volley)) continue;
                var picture = enemy.anim.GetCurrentAnimatorStateInfo(0);
                if (!picture.IsName(CastPicture(volley))) continue;
                _armLooks++;
                _armFar = Mathf.Max(_armFar, picture.normalizedTime);
            }
        }

        // Guest: every clone is shown late in its place until it lunges; then it must be where the host's is.
        private void LookAtClones()
        {
            foreach (var enemy in LivingEnemies())
            {
                if (enemy.GetType() != typeof(Rogue) || !(EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId copy)) continue;
                if (enemy.fsm!.currentStateName != CloneState) { copy.ShownLate = CloneLate; continue; }
                if (!_lunged.Add(copy.Id) || !(EnemyStateSync.ToldPlace(copy) is Vector2 told)) continue;
                _lunges++;
                _lungeOff = Mathf.Max(_lungeOff, Vector2.Distance(enemy.transform.position, told));
            }
        }

        private static readonly string[] Walkers = { "WindZoneEnemy", "FrostZoneEnemy" };
        private readonly Dictionary<string, KeyValuePair<string, bool>> _walks = new Dictionary<string, KeyValuePair<string, bool>>();
        private KeyValuePair<string, bool>? _clonesSay;
        private string _armsSay = "", _takenSay = "";

        private IEnumerable<Row> MoreRows()
        {
            foreach (string walker in Walkers) yield return Of(walker + WalkSound, () => TryWalk(walker, 0), 1);
            yield return Of(ClonePlace, () => TryClone(0), 1);
            yield return Of(NobodyLeft, () => TryNobodyLeft(0));
            yield return Of(NobodyForMage, () => TryNobodyForMage(0));
            foreach (string who in Strikers) yield return Of(who + NoStrike, () => TryNoStrike(who, 0));
            yield return Of(BodyCase, () => TryBody(0));
            foreach (string step in DyingSteps) yield return Of(step, () => TryDying(step, 0));
            yield return Of(AtHand, () => TryAtHand(0));
            yield return Of(HitAndTaken, () => TryTaken(0), 1);
            yield return Of(MimicShuts, () => TryMimic(0));
            foreach (var row in EndRows()) yield return row; // LastShotsEnds.cs
            yield return Of(SummonedHealthCase, () => TrySummoned(0));
        }

        private void JudgeMore()
        {
            string[] says = _armsSay.Split(' ');
            bool held = says.Length == 2 && says[0] != "0" && float.Parse(says[1], CultureInfo.InvariantCulture) <= ArmUpTo;
            Tell(ArmHeld, $"looks at a mage with hanging fireballs, and how far its picture got: {_armsSay}", held);
            JudgeNobody();
            JudgeEnds();
            JudgeDying();
            foreach (string walker in Walkers)
            {
                _walks.TryGetValue(walker, out var walk);
                Tell(walker + WalkSound, walk.Key ?? "not played", walk.Value);
            }
            JudgeLong();
            Sum(AtHand, "rocks thrown on the host's screen / on the guest's: ", _atHand, _atHandWrong);
            Tell(HitAndTaken, _takenSay == "" ? "not played" : $"looks of the blow on the guest's screen after the knight was gone: {_takenSay}", _takenSay == "1");
            Sum(MimicShuts, "what the mimic does on the host's screen / on the guest's: ", _mimicTries, _mimicWrong);
            Sum(SummonedHealthCase, "clones as they start on the host's screen / on the guest's: ", _begins, _beginsWrong);
            Tell(ClonePlace, _clonesSay?.Key ?? "not played", _clonesSay?.Value ?? false);
        }

        // At the end of the row of the mages: over all of its tries.
        private IEnumerator AskArms()
        {
            Order("arms");
            yield return Until("guest-looked", LimitSec, () => GuestSays() != "");
            _armsSay = GuestSays();
        }

        private IEnumerator TryTaken(int before)
        {
            yield return TakePlaces();
            var knight = Wake("Knight", LeapFrom);
            HarmlessEnemy.Make(knight);
            yield return Wait(AwakeSec);
            Order("taken");
            yield return Until("guest-looks", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            if (!Lives(knight))
            {
                // It fell before the blow. What the guest saw of a blow that came is never a reason to repeat.
                if (Repeats(HitAndTaken, before)) yield return TryTaken(before + 1);
                yield break;
            }
            knight.health.invulnerable = false;
            knight.health.TakeDamage(new AttackInfo { skillID = "LastShots", damage = 1, showDamageEffect = true, attackerPosition = Wizard(0).transform.position });
            yield return null;
            if (knight != null) Object.Destroy(knight.gameObject);
            yield return Wait(ShownSec);
            Order("taken-looks");
            yield return Until("guest-looked", LimitSec, () => GuestSays() != "");
            _takenSay = GuestSays();
        }

        private IEnumerator TryWalk(string prefab, int before)
        {
            yield return TakePlaces();
            Order("walk-here");
            yield return Until("guest-walks-so", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            var enemy = Wake(prefab, LeapFrom);
            yield return Wait(AwakeSec);
            if (Lives(enemy)) enemy.fsm.ChangeState(WalkState, true);
            yield return Wait(WalkSec);
            Order("walked");
            yield return Until("guest-listened", LimitSec, () => GuestSays() != "");
            int here = _walkSounds;
            string there = GuestSays();
            _walkAway = false;
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (here == 0 && Repeats(prefab + WalkSound, before))
            {
                yield return TryWalk(prefab, before + 1);
                yield break;
            }
            _walks[prefab] = new KeyValuePair<string, bool>($"{here} sounds of the walk on the host's screen, {there} on the guest's" + (here > 0 ? "" : " (no try)"),
                here > 0 && there != "0");
        }

        private IEnumerator TryAtHand(int before)
        {
            yield return TakePlaces();
            var mage = Wake(Thrower, RockBeside);
            HarmlessEnemy.Make(mage); // it throws only when it is told to
            yield return Wait(AwakeSec);
            Order(RockLags);
            yield return Until("guest-lags", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            bool begun = Lives(mage) && mage.fsm.HasState(ShootsRock) && mage.UpdateTargetInfo(-1f, false) != null;
            if (begun) mage.fsm.ChangeState(ShootsRock, true);
            yield return Within(DrawSec, () => _heard > 0);
            bool threw = _heard > 0;
            yield return Within(LeavesWithin, () => Lives(mage) && mage.fsm.currentStateName != ShootsRock);
            bool left = Lives(mage) && mage.fsm.currentStateName != ShootsRock;
            int here = _heard;
            yield return Wait(ShownSec);
            Order("heard");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (Lives(mage)) Blow(mage);
            yield return Wait(ShownSec);
            if (!(threw && left && here == 1) && Repeats(AtHand, before))
            {
                yield return TryAtHand(before + 1);
                yield break;
            }
            _atHand.Add($"{here} / {there}" + (threw && left ? "" : $" (no try: begun {begun}, threw {threw}, left at once {left})"));
            _atHandWrong |= !threw || !left || here != 1 || there != "1";
        }

        private static string ClonesBegin() => _clonesBegin.Count == 0 ? "none" : string.Join(", ", _clonesBegin.ToArray());

        private IEnumerator TrySummoned(int before)
        {
            yield return TakePlaces();
            var rogue = (SuperRogue)Wake("SuperRogue", LeapFrom);
            HarmlessEnemy.Make(rogue);
            yield return Wait(AwakeSec);
            Order(Deaf);
            yield return Until("guest-hears-nothing", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            _noClonePortal = true;
            if (Lives(rogue)) AccessTools.Method(typeof(SuperRogue), "SummonClone").Invoke(rogue, new object[] { _home + 2.5f * _up, "" });
            yield return Wait(ShownSec);
            _noClonePortal = false;
            string here = ClonesBegin();
            Order("clones-begin");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            yield return Wait(DeafSec); // it hears again
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            bool tried = here != "none";
            if (!tried && Repeats(SummonedHealthCase, before))
            {
                yield return TrySummoned(before + 1);
                yield break;
            }
            _begins.Add($"{here} / {there}" + (tried ? "" : " (no try: the host's called none)"));
            _beginsWrong |= !tried || here != there;
        }

        private IEnumerator TryClone(int before)
        {
            yield return TakePlaces();
            var rogue = (SuperRogue)Wake("SuperRogue", LeapFrom);
            HarmlessEnemy.Make(rogue);
            yield return Wait(AwakeSec);
            var clones = (List<Rogue>)AccessTools.Field(typeof(SuperRogue), "cloneList").GetValue(rogue);
            int most = (int)AccessTools.Field(typeof(SuperRogue), "maxCloneCount").GetValue(rogue);
            var summon = AccessTools.Method(typeof(SuperRogue), "SummonClone");
            Vector2 far = _home + 6f * _up, close = _home + 2.5f * _up;
            _noClonePortal = true;
            for (int i = 0; i < most; i++)
            {
                summon.Invoke(rogue, new object[] { far, "" });
                yield return Wait(0.2f);
            }
            foreach (var clone in clones.Where(c => c != null)) HarmlessEnemy.Make(clone);
            yield return Wait(AwakeSec);
            Order("clone-watch");
            yield return Until("guest-watches", LimitSec, () => GuestSays() == "ready");
            yield return Wait(ShownSec);
            // As many as there may be are there, so the first of them is moved (SuperRogue.SummonClone). It is there at once, and its lunge begins in the next
            // frame: once a message goes out between the two, once not.
            int moved = 0;
            foreach (bool between in new[] { true, false })
            {
                var to = between ? close : far;
                yield return Within(LimitSec, () => EnemyStateSync.TellsNow == between
                    && clones.FirstOrDefault(c => c != null) is Rogue first && Vector2.Distance(first.transform.position, to) > LeapsFar);
                if (!Lives(rogue) || most == 0 || EnemyStateSync.TellsNow != between) break;
                summon.Invoke(rogue, new object[] { to, CloneState });
                moved++;
                yield return Wait(WalkSec);
            }
            _noClonePortal = false;
            Order("cloned");
            yield return Until("guest-saw-it", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(' ');
            bool there = moved == 2 && says.Length == 2 && says[0] == "2" && float.Parse(says[1], CultureInfo.InvariantCulture) <= Near;
            string said = $"clones that lunged on the guest's screen, and how far from the host's place: {GuestSays()} (of {moved} that were moved, {most} clones)";
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            if (moved < 2 && Repeats(ClonePlace, before))
            {
                yield return TryClone(before + 1);
                yield break;
            }
            _clonesSay = new KeyValuePair<string, bool>(said + (moved == 2 ? "" : " (no try)"), there);
        }

        // In a game the attack that summons runs on both screens, and each shows the portal itself (GuestSummonBlock.ClonePrefix). Here only the host's is asked for a clone,
        // so it shows none either (2026-12-28_23-41-39, 1196.4 s).
        private static bool _noClonePortal;

        private static bool NoPortalByTheTest() => !_noClonePortal;
    }
}
#endif

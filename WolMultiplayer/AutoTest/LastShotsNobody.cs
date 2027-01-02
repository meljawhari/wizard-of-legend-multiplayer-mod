#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One more case of LastShotsProof.cs:
    //   Archer-nobody-left      while the guest's archer draws its bow, nobody is left alive for it; the host's had drawn before that, and shoots. The guest's shoots too.
    //                           Without ExtraSkillsPrefix in EnemySyncPatch.cs ("return true;"): 1 on the host, 0 on the guest
    //   SkeletonMage-nobody-left  the run is over just before the guest's mage begins its volley; the host's had begun it before that. The guest's lets its balls fly too.
    //                           Without StoodThen in EnemySyncPatch.cs, TargetPrefix: 1 on the host, 0 on the guest
    internal sealed partial class LastShotsProof
    {
        private const string NobodyLeft = "Archer-nobody-left", NobodyForMage = Mage + "-nobody-left";
        private const float JustOver = 0.02f;

        // Only while an enemy of this screen asks for another skill, so that the run is not over for anything else.
        private static bool _nobodyLeft, _nobodyNow;
        private static int _bowShots, _foundNobody;
        private readonly List<string> _nobodySays = new List<string>();
        private bool _nobodyWrong;

        [HarmonyPriority(Priority.First)]
        private static void AsksForSkills(Enemy __instance)
        {
            _nobodyNow = _nobodyLeft && __instance.fsm.currentState is Archer.ArcherAttackSkillState;
            if (_nobodyNow) _foundNobody++;
        }

        private static void HasAsked() => _nobodyNow = false;

        private static void AllDead(ref bool __result) => __result |= _nobodyNow;

        private static void NobodyThere(ref TargetInfo? __result)
        {
            if (_nobodyNow) __result = null;
        }

        private static void BowBefore(Archer.ArcherAttackSkillState __instance, out bool __state) => __state = __instance.projectileReleased;

        private static void BowAfter(Archer.ArcherAttackSkillState __instance, bool __state)
        {
            if (!__state && __instance.projectileReleased) _bowShots++;
        }

        // The guest's mage, from the begin of its volley on.
        private static bool _nobodyForMage;
        private static int _volleys, _mageFoundNobody;
        private readonly List<string> _mageSays = new List<string>();
        private bool _mageWrong;

        private static void VolleyBegins()
        {
            if (!_nobodyForMage) return;
            Spectate.SetRunOverFor(JustOver);
            _nobodyNow = true;
            _mageFoundNobody++;
        }

        private static void VolleyGoesOn() => _nobodyNow |= _nobodyForMage;
        private static void VolleyFlies() => _volleys++;

        private static void PatchNobody()
        {
            _nobodyLeft = _nobodyNow = _nobodyForMage = false;
            var volley = typeof(Mage.BaseSpreadShotState);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(LastShotsProof), name);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(volley, nameof(global::Mage.BaseSpreadShotState.OnEnter)), prefix: Own(nameof(VolleyBegins)), finalizer: Own(nameof(HasAsked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(volley, nameof(global::Mage.BaseSpreadShotState.ExecuteSkill)), prefix: Own(nameof(VolleyGoesOn)), finalizer: Own(nameof(HasAsked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(volley, nameof(global::Mage.BaseSpreadShotState.FireAllProjectiles)), postfix: Own(nameof(VolleyFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), nameof(Enemy.HandleExtraSkills)),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(AsksForSkills)) { priority = Priority.First }, finalizer: new HarmonyMethod(typeof(LastShotsProof), nameof(HasAsked)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.AllPlayersDead)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(AllDead)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyTarget), nameof(EnemyTarget.NobodyStands)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(AllDead)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.GetClosestTarget)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(NobodyThere)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), nameof(Archer.ArcherAttackSkillState.ReleaseProjectile)),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(BowBefore)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(BowAfter)));
        }

        // True: the order is one of these.
        private bool ObeyNobody(string[] order, bool isNew)
        {
            if (isNew && order[1] == "arm") _nobodyLeft = _nobodyForMage = false;
            switch (order[1])
            {
                case "nobody-left":
                    if (isNew) { _bowShots = _foundNobody = 0; _nobodyLeft = !Test.IsHostRole; }
                    Answer(order, "ready");
                    return true;
                case "bow-shots":
                    _nobodyLeft = false;
                    Answer(order, $"{_bowShots} {_foundNobody}");
                    return true;
                case "nobody-for-mage":
                    if (isNew) { _volleys = _mageFoundNobody = 0; _nobodyForMage = !Test.IsHostRole; }
                    Answer(order, "ready");
                    return true;
                case "volleys":
                    _nobodyForMage = false;
                    Answer(order, $"{_volleys} {_mageFoundNobody}");
                    return true;
                default: return false;
            }
        }

        private void JudgeNobody()
        {
            Tell(NobodyLeft, "shots on the host / on the guest: " + string.Join(", ", _nobodySays.ToArray()), _nobodySays.Count > 0 && !_nobodyWrong);
            Tell(NobodyForMage, "volleys on the host / on the guest: " + string.Join(", ", _mageSays.ToArray()), _mageSays.Count > 0 && !_mageWrong);
        }

        private IEnumerator TryNobodyForMage(int before)
        {
            yield return TakePlaces();
            var mage = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(mage);
            yield return Wait(AwakeSec);
            Order("nobody-for-mage");
            yield return Until("guest-mage-finds-nobody", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            bool begun = Lives(mage) && mage.UpdateTargetInfo(-1f, false) != null;
            if (begun) mage.fsm.ChangeState(Volley, true);
            yield return Within(LimitSec, () => _volleys > 0 || !Lives(mage) || mage.fsm.currentStateName != Volley);
            yield return Wait(ShownSec);
            int here = _volleys;
            Order("volleys");
            yield return Until("guest-counted-volleys", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(' ');
            if (mage != null) Blow(mage);
            yield return Wait(ShownSec);
            bool tried = begun && here == 1 && says.Length == 2 && says[1] != "0";
            if (!tried && Repeats(NobodyForMage, before))
            {
                yield return TryNobodyForMage(before + 1);
                yield break;
            }
            _mageSays.Add($"{here} / {says[0]}" + (tried ? "" : " (no try)"));
            _mageWrong |= !tried || says[0] != "1";
        }

        private IEnumerator TryNobodyLeft(int before)
        {
            yield return TakePlaces();
            var archer = Wake("Archer", LeapFrom);
            HarmlessEnemy.Make(archer);
            yield return Wait(AwakeSec);
            Order("nobody-left");
            yield return Until("guest-finds-nobody", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            bool begun = Lives(archer) && archer.UpdateTargetInfo(-1f, false) != null;
            if (begun) archer.fsm.ChangeState("Attack", true);
            yield return Within(LimitSec, () => _bowShots > 0 || !Lives(archer) || !(archer.fsm.currentState is Archer.ArcherAttackSkillState));
            yield return Wait(ShownSec);
            int here = _bowShots;
            Order("bow-shots");
            yield return Until("guest-counted-bows", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(' ');
            if (archer != null) Blow(archer);
            yield return Wait(ShownSec);
            bool tried = begun && here == 1 && says.Length == 2 && says[1] != "0";
            if (!tried && Repeats(NobodyLeft, before))
            {
                yield return TryNobodyLeft(before + 1);
                yield break;
            }
            _nobodySays.Add($"{here} / {says[0]}" + (tried ? "" : " (no try)"));
            _nobodyWrong |= !tried || says[0] != "1";
        }
    }
}
#endif

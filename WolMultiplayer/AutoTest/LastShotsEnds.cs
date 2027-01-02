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
    // More cases of LastShotsProof.cs: an attack that ends right after its sound on the host. The guest's copy has not come to that sound, and makes it as it leaves, once.
    //   *-nobody                the guest's archer has nobody left to aim at and leaves by itself, as when the last wizard falls. Then the host's goes on to stand, or is hit, or killed
    //   *-late                  the guest's copy began its attack 0.2 s late, and the host's goes on to stand by itself: no blow, no death
    // A lancer's wind-up is not among them: it sounds in the first frame of its attack, so every copy that begins it makes it (tried 2026-12-30_14-47-12: nine times).
    // Without the fix (EnemyStateSync.cs, MakeUp, both: "return;" first): 1 on the host, 0 on the guest, in all of them.
    //   FlameRogue-burst-*       the host's rush comes to its own end, with its burst in that very call, and the copy is so late that it is put into the next state before that: -late during its dash,
    //                           -windup before it, -hit and -killed with a blow or the death right after the end. Without the fix (EnemyStateSync.BurstFirst: "return false;"): 1 on the host, 0 on the guest
    //   SkeletonMage-arm-doomed  a mage begins its second volley, and the guest's copy knows the number of its last blow by then, but the death is late: it waits before its first
    //                           fireball with its arm up. Without the fix (MageVolley.Before, without "first ||"): the arm goes through its whole throw, for the fields still tell of the
    //                           volley before. That the number is there is made by this test; the mage lives
    internal sealed partial class LastShotsProof
    {
        private const string ArmDoomed = "SkeletonMage-arm-doomed";
        private const float ArmStaysUnder = 0.25f; // a step of the game or two; over 0.6 after 0.2 s without the fix
        private static bool _dooms; // guest: the next volley that a copy begins
        private static EnemyNetId? _doomed;
        private int _doomedLooks;
        private float _doomedFar;
        private string _doomedSay = "";

        // Guest, before OnEnter: the attack is known already (AttackBeats.Enters).
        private static void DoomsAsItBegins(Mage.BaseSpreadShotState __instance)
        {
            if (!_dooms || NetManager.IsHost || !(EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId copy) || copy.LastBlow == null) return;
            _dooms = false;
            _doomed = copy;
            int health = copy.Entity.health.CurrentHealthValue;
            copy.LastBlow.Doomed(health, health, Time.unscaledTime);
        }

        private void LookAtDoomed()
        {
            if (_doomed == null || _doomed.Entity == null || !(_doomed.Entity.fsm?.currentState is Mage.BaseSpreadShotState volley)) return;
            // Only if the fields still tell of a volley that flew: without that nothing is tried here.
            if (volley.attackInitalized || !volley.projectilesCreated || !volley.projectilesFired || _doomed.VolleySteps != 0 || !AttackBeats.AwaitsDeath(_doomed, volley)) return;
            var picture = _doomed.Entity.anim.GetCurrentAnimatorStateInfo(0);
            if (!picture.IsName(volley.castingAnimName)) return;
            _doomedLooks++;
            _doomedFar = Mathf.Max(_doomedFar, picture.normalizedTime);
        }

        private IEnumerator TryDoomed(int before)
        {
            yield return TakePlaces();
            var mage = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(mage);
            yield return Wait(AwakeSec);
            int had = _flown;
            if (Lives(mage)) mage.fsm.ChangeState(Volley, true);
            yield return Within(LimitSec, () => _flown >= had + 5);
            yield return Wait(ShownSec); // the copy's fly too
            Order("doomed");
            yield return Until("guest-will-know", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            if (Lives(mage)) mage.fsm.ChangeState(Volley, true);
            yield return Wait(ShownSec);
            Order("doomed-arm");
            yield return Until("guest-looked", LimitSec, () => GuestSays() != "");
            _doomedSay = GuestSays();
            if (Lives(mage)) Blow(mage);
            yield return Wait(ShownSec);
            if (_doomedSay.StartsWith("0 ") && Repeats(ArmDoomed, before)) yield return TryDoomed(before + 1);
        }

        private struct EndCase
        {
            public string Name, Enemy, State, Sound;
            public string End;   // what the host's goes on to
            public bool Nobody;
            public float EndsAfter;   // its sound on the host. 0: SoundedFor
            public bool ByItself;     // the host's sounds as it leaves by itself, and End, if any, comes in the next frame
            public float HeldFor;     // the copy begins so late. 0: EndLateSec
        }

        private const string Bow = "ArcherAttackWindup", Rush = "FlameRogueFlameRush", RushEnds = "BlazingBlitzEnd";
        private const float InTheDashSec = 0.14f; // the copy waits 0.1 s for its end (LongestWait), and the dash takes at least 0.05 s
        private const float EndLateSec = 0.2f, SoundedFor = 0.03f, BehindBy = 0.02f;
        // A frost archer lays another arrow of ice on its bow every 0.1 s, and the fourth is due 0.03 s after the sound: with the end in that same frame it was a matter of chance whether the host's
        // had made it. If it had, the copy waits for its own fourth (EnemyStateSync, ShotCount.Awaits), and comes to the sound by its own clock before that. So the end comes in the frame after the sound.
        private const float NextFrame = 0.005f;
        private static readonly EndCase[] EndCases =
        {
            new EndCase { Name = "Archer-bow-nobody", Enemy = "Archer", State = "Attack", Sound = Bow, End = Rest, Nobody = true },
            new EndCase { Name = "Archer-bow-nobody-hit", Enemy = "Archer", State = "Attack", Sound = Bow, End = "Hurt", Nobody = true },
            new EndCase { Name = "Archer-bow-nobody-killed", Enemy = "Archer", State = "Attack", Sound = Bow, End = "Dead", Nobody = true },
            new EndCase { Name = "Archer-bow-late", Enemy = "Archer", State = "Attack", Sound = Bow, End = Rest },
            new EndCase { Name = "FrostArcher-bow-late", Enemy = "FrostArcher", State = "Attack", Sound = Bow, End = Rest, EndsAfter = NextFrame },
            new EndCase { Name = "SuperArcher-bow-late", Enemy = "SuperArcher", State = "Attack", Sound = Bow, End = Rest },
            new EndCase { Name = "SuperArcher-fan-late", Enemy = "SuperArcher", State = "SuperArcherSpreadShot", Sound = Bow, End = Rest },
            new EndCase { Name = "Knight-swing-late", Enemy = "Knight", State = "Attack", Sound = "KnightAttack", End = Rest },
            new EndCase { Name = "FlameRogue-burst-late", Enemy = "FlameRogue", State = Rush, Sound = RushEnds, End = "", ByItself = true, HeldFor = InTheDashSec },
            new EndCase { Name = "FlameRogue-burst-windup", Enemy = "FlameRogue", State = Rush, Sound = RushEnds, End = "", ByItself = true },
            new EndCase { Name = "FlameRogue-burst-hit", Enemy = "FlameRogue", State = Rush, Sound = RushEnds, End = "Hurt", ByItself = true },
            new EndCase { Name = "FlameRogue-burst-killed", Enemy = "FlameRogue", State = Rush, Sound = RushEnds, End = "Dead", ByItself = true },
        };

        private static EndCase? _endCase; // on every screen, from its order on
        private static int _endSounds, _endFoundNobody;
        private static float _endSoundAt, _endRan;
        private readonly Dictionary<string, KeyValuePair<string, bool>> _ends = new Dictionary<string, KeyValuePair<string, bool>>();

        private static void PatchEnds()
        {
            _endCase = null;
            _dooms = false;
            _doomed = null;
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(LastShotsProof), name);
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudioWithDistance)), postfix: Own(nameof(EndSounds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), nameof(Archer.ArcherAttackSkillState.Update)), prefix: Own(nameof(EndFindsNobody)), finalizer: Own(nameof(HasAsked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Mage.BaseSpreadShotState), nameof(global::Mage.BaseSpreadShotState.OnEnter)), prefix: Own(nameof(DoomsAsItBegins)));
        }

        private static void EndSounds(string __0)
        {
            if (!(_endCase is EndCase one) || __0 != one.Sound) return;
            _endSounds++;
            _endSoundAt = Time.time;
        }

        // Guest: from its second update on, before it is due to sound.
        private static void EndFindsNobody(Archer.ArcherAttackSkillState __instance)
        {
            if (NetManager.IsHost || !(_endCase is EndCase one) || !one.Nobody || ArcherVolley.StepsOf(__instance) == 0 || ArcherVolley.Sounded(__instance)) return;
            __instance.parent.closestTargetInfo = null;
            _nobodyNow = true;
            _endFoundNobody++;
        }

        // Guest, in every frame: how long the copy has been in that attack.
        private static void WatchEnds()
        {
            if (!(_endCase is EndCase one) || NetManager.IsHost || one.ByItself && _endSounds > 0) return; // what it does before it goes on takes a frame more
            foreach (var enemy in LivingEnemies())
                if (enemy.fsm != null && enemy.fsm.currentStateName == one.State && EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId copy && copy.AppliedSeq >= 0) _endRan = Time.time - copy.AppliedAt;
        }

        private bool ObeyEnds(string[] order, bool isNew)
        {
            WatchEnds();
            LookAtDoomed();
            if (isNew && order[1] == "arm") { EndIsOver(); _dooms = false; _doomed = null; }
            switch (order[1])
            {
                case "doomed":
                    if (isNew)
                    {
                        _dooms = !Test.IsHostRole;
                        _doomed = null;
                        _doomedLooks = 0;
                        _doomedFar = 0f;
                        if (_dooms) Diagnostics.SyncRecorder.StepApart(order[1]);
                    }
                    Answer(order, "ready");
                    return true;
                case "doomed-arm":
                    Answer(order, string.Format(CultureInfo.InvariantCulture, "{0} {1:F2}", _doomedLooks, _doomedFar));
                    return true;
                case "ends":
                    if (isNew)
                    {
                        _endCase = EndCases[int.Parse(order[2], CultureInfo.InvariantCulture)];
                        _endSounds = _endFoundNobody = 0;
                        _endRan = 0f;
                        if (!Test.IsHostRole && !_endCase.Value.Nobody)
                        {
                            EnemyStateSync.HoldsStates = true;
                            EnemyStateSync.HoldsFor = _endCase.Value.HeldFor > 0f ? _endCase.Value.HeldFor : EndLateSec;
                            EnemyStateSync.HoldsOnly = _endCase.Value.State;
                        }
                        if (!Test.IsHostRole) Diagnostics.SyncRecorder.StepApart(order[1]);
                    }
                    Answer(order, "ready");
                    return true;
                case "end-sounds":
                    string says = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:F3}", _endSounds, _endFoundNobody, _endRan);
                    if (isNew) EndIsOver();
                    Answer(order, says);
                    return true;
                default: return false;
            }
        }

        private static void EndIsOver()
        {
            if (_endCase == null) return;
            _endCase = null;
            EnemyStateSync.HoldsStates = false;
            EnemyStateSync.HoldsOnly = null;
            EnemyStateSync.HoldsFor = EnemyStateSync.UsualHold;
        }

        private IEnumerable<Row> EndRows()
        {
            yield return Of(ArmDoomed, () => TryDoomed(0), 1);
            for (int i = 0; i < EndCases.Length; i++)
            {
                int index = i;
                yield return Of(EndCases[i].Name, () => TryEnd(index, 0), 1);
            }
        }

        private void JudgeEnds()
        {
            string[] arm = _doomedSay.Split(' ');
            Tell(ArmDoomed, $"looks at a mage that waits for its death before its first fireball, and how far its arm got: {_doomedSay}{(_doomedSay.StartsWith("0 ") ? " (no try: no copy waited so after a volley that flew)" : "")}",
                arm.Length == 2 && arm[0] != "0" && float.Parse(arm[1], CultureInfo.InvariantCulture) < ArmStaysUnder);
            foreach (var one in EndCases)
            {
                _ends.TryGetValue(one.Name, out var says);
                Tell(one.Name, says.Key ?? "not played", says.Value);
            }
        }

        private IEnumerator TryEnd(int index, int before)
        {
            var one = EndCases[index];
            yield return TakePlaces();
            var enemy = Wake(one.Enemy, one.Enemy == "Knight" ? Beside : LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order("ends", index.ToString(CultureInfo.InvariantCulture));
            yield return Until("guest-copy-will-lag", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            _endSounds = 0;
            bool begun = Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null, told = false, ended = false;
            float began = Time.time;
            if (begun)
            {
                enemy.fsm.ChangeState(one.State, true);
                enemy.anim.Update(0f); // the game changes a state before the pictures run, and this comes after them
            }
            yield return Within(LimitSec, () =>
            {
                if (begun && one.ByItself && _endSounds > 0 && Lives(enemy) && enemy.fsm.currentStateName != one.State)
                {
                    if (one.End == "") return ended = true;
                    if (Time.time <= _endSoundAt) return false;
                    if (one.End == "Dead") Blow(enemy);
                    else enemy.fsm.ChangeState(one.End, true);
                    return ended = true;
                }
                if (!begun || !Lives(enemy) || enemy.fsm.currentStateName != one.State) return true;
                told |= IsTold(enemy);
                if (one.ByItself || _endSounds == 0 || Time.time < _endSoundAt + (one.EndsAfter > 0f ? one.EndsAfter : SoundedFor)) return false;
                if (one.End == "Dead") Blow(enemy);
                else enemy.fsm.ChangeState(one.End, true);
                return ended = true;
            });
            float after = _endSoundAt - began;
            yield return Wait(ShownSec);
            int here = _endSounds;
            Order("end-sounds");
            yield return Until("guest-counted-sounds", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(' ');
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            float ran = says.Length == 3 ? float.Parse(says[2], CultureInfo.InvariantCulture) : 0f;
            // It counts only if the copy could not have made it by its own clock.
            bool tried = ended && told && here == 1 && says.Length == 3 && (one.Nobody ? says[1] != "0" : ran > 0f && ran + BehindBy < after);
            if (!tried && Repeats(one.Name, before))
            {
                yield return TryEnd(index, before + 1);
                yield break;
            }
            string what = string.Format(CultureInfo.InvariantCulture, "{0} on the host's screen / on the guest's: {1} / {2}, after {3:F3} s, and the copy was in it for {4:F3} s{5}",
                one.Sound, here, says[0], after, ran, tried ? "" : $" (no try: ended {ended}, told {told}, sounds on the host {here}; the copy has to leave more than {BehindBy} s before its own sound is due)");
            _ends[one.Name] = new KeyValuePair<string, bool>(what, tried && says[0] == "1");
        }
    }
}
#endif

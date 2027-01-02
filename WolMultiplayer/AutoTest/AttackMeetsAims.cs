#if DEBUG
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Three cases of attack-meets (AttackMeetsProof.cs says what they show and when they fail).
    internal sealed partial class AttackMeetsProof
    {
        private const string DecoyCase = "ThunderMage-decoy-aim", ClapCase = "EarthBoss-clap-long-frame";
        private const float DecoyAway = 1.5f;                      // the wizards are twice as far
        private const float LongFrameSec = 0.3f, SamePlaceOfHand = 0.5f;
        private const float SleepsFrom = 0.25f, SleepsUntil = 0.08f; // so long before the hand strikes: within the long frame it does
        private static Vector2? _handStruck, _stonesFrom;
        // The hand's own clip crumbles 0.41 s after the stroke, when the hand has been gone for 0.03 s and nobody hears it. Its time begins at the end of the long frame, in which the
        // clip has gone on: so the guest hears it then. The game does that by itself after any long frame (18 kept runs of 18, attack-meets-4 2027-01-01_04-53-04, 80.6 s).
        private const string HandIsAhead = "the stone hand is ahead after the long frame, and crumbles before it goes";
        private static float _sleptBefore;                         // 0: no long frame; else how long before the stroke it began

        // FrostMage-two-looks.
        private const string TwoLooksCase = "FrostMage-two-looks";
        private const float MovedOnDegrees = 30f;
        private const int ShardsAtLeast = 3;
        private static Enemy? _looksTwice;  // host: the mage of the step
        private static int _lookedFrame;    // in which its attack began
        private static int _lookedAgain;    // so often it looked after that

        private static void WatchVolleys()
        {
            ForgetTheLooks();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Mage.BaseSpreadShotState), nameof(Mage.BaseSpreadShotState.CreateProjectile)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShardMade)));
        }

        private static void ForgetTheLooks()
        {
            _looksTwice = null;
            _lookedAgain = 0;
        }

        // Host: from the second look on the wizard has moved on, as the mage sees it. That is what its aim is, on the guest the opposite way (InfoOpposite).
        private static void MovedOn(Enemy enemy, TargetInfo? seen)
        {
            if (_looksTwice == null || !ReferenceEquals(enemy, _looksTwice) || seen == null || Time.frameCount == _lookedFrame) return;
            _lookedAgain++;
            Vector3 mage = enemy.transform.position;
            var turned = Quaternion.Euler(0f, 0f, MovedOnDegrees);
            seen.position = mage + turned * (seen.position - mage);
            seen.hurtBoxPosition = mage + turned * (seen.hurtBoxPosition - mage);
        }

        private static readonly System.Collections.Generic.List<Vector2> _shards = new System.Collections.Generic.List<Vector2>();

        // Both screens: which way each shard is to fly.
        private static void ShardMade(Mage.BaseSpreadShotState __instance, Vector2 __0)
        {
            if (_notesWay && __instance is FrostMage.FrostMageSpreadShotState) _shards.Add(__0);
        }

        private static string ShardsNow() => _shards.Count == 0 ? "none" : string.Join("/", _shards.Select(w => Exact(w.x) + ":" + Exact(w.y)).ToArray());

        private IEnumerator TryTwoLooks()
        {
            Enemy mage = null!;
            yield return Spawned("FrostMage", made => mage = made);
            string volley = StateOf(mage, typeof(FrostMage.FrostMageSpreadShotState));
            bool ready = false, begun = false;
            var first = Vector2.zero;
            Order(LeaveArm, OneAim, TwoLooksCase);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _shards.Clear();
            _ways.Clear();
            ForgetTheLooks();
            // The message about the attack goes out in the frame in which it begins, after the first look.
            yield return Until(LimitSec, () => EnemyStateSync.TellsNow && !EnemyKept.Attacks(mage.fsm.currentState));
            if (ready && volley != "" && mage.UpdateTargetInfo(-1f, false) != null)
            {
                begun = EnemyStateSync.TellsNow;
                _notesWay = true;
                _lookedFrame = Time.frameCount;
                _looksTwice = mage;
                mage.fsm.ChangeState(volley, true);
                if (_ways.Count > 0) first = _ways[0];
            }
            yield return Wait(ShownSec);
            _notesWay = false;
            int again = _lookedAgain;
            ForgetTheLooks();
            Order(LeaveSay, OneAim, TwoLooksCase);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new Vector2(Number(p[0]), Number(p[1]))).ToList();
            bool all = _shards.Count >= ShardsAtLeast && there.Count == _shards.Count;
            float apart = all ? Enumerable.Range(0, there.Count).Max(i => Vector2.Angle(_shards[i], there[i])) : -1f;
            // The middle shard flies where the mage aimed.
            float off = all && first != Vector2.zero ? _shards.Min(way => Vector2.Angle(way, first)) : -1f;
            Tell(TwoLooksCase, begun && again > 0 && all && apart <= SameWay && off >= 0f && off <= SameWay && _fault == "",
                $"its shards fly {(all ? Text(apart) : "?")} degrees apart on the two screens, and {(off >= 0f ? Text(off) : "?")} degrees from its first look; looked again {again} times, "
                + $"told in between: {begun}, here: {ShardsNow()}, on the guest: {GuestSays()} {_fault}");
        }

        private static void WatchTheHand()
        {
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthClap), nameof(EarthClap.OnImpact)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HandStrikes)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthClap), nameof(EarthClap.PelletExplosion)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StonesFly)));
            ForgetTheHand();
        }

        private static void ForgetTheHand()
        {
            Diagnostics.SyncRecorder.StepOver(HandIsAhead);
            _handStruck = _stonesFrom = null;
            _sleptBefore = 0f;
        }

        // Where the crater, the dust and the circle go: only when the game's own code runs, not when ClapPlace puts it off.
        private static void HandStrikes(Transform ___impactTrans, bool __runOriginal)
        {
            if (!__runOriginal) return;
            _handStruck = ___impactTrans.position;
            if (_sleptBefore > 0f && !NetManager.IsHost) Diagnostics.SyncRecorder.StepApart(HandIsAhead, more: "snd/EarthCrumble");
        }

        private static void StonesFly(Transform ___impactTrans)
        {
            _stonesFrom = ___impactTrans.position;
            Diagnostics.SyncRecorder.StepOver(HandIsAhead);
        }

        // Guest, each frame: one long frame, in which the hand strikes.
        private static void SleepBeforeTheStroke()
        {
            if (_sleptBefore > 0f || _handStruck != null) return;
            var hand = SceneThings.One<EarthClap>();
            if (hand == null || hand.anim == null) return;
            var clip = hand.anim.GetCurrentAnimatorClipInfo(0).Select(c => c.clip).FirstOrDefault();
            var stroke = clip == null ? null : clip.events.FirstOrDefault(e => e.functionName == "OnImpact");
            if (stroke == null) return;
            var now = hand.anim.GetCurrentAnimatorStateInfo(0);
            float left = (stroke.time / clip!.length - now.normalizedTime) * now.length; // now.length knows how fast it plays
            if (left < SleepsUntil || left > SleepsFrom) return;
            _sleptBefore = left;
            LaneLink.Nap((int)(1000f * LongFrameSec));
        }

        // How far the crater lies from the stones, and how long before the stroke the long frame began.
        private static string HandNow() => _handStruck is Vector2 crater && _stonesFrom is Vector2 stones ? Text(Vector2.Distance(crater, stones)) + ":" + Text(_sleptBefore) : "none";

        private IEnumerator TryClap()
        {
            yield return MeetBoss(ClapCase, "EarthBossLevel");
            if (_boss != null) yield return UntilMet(ClapCase, attempt => Clap(attempt, _boss));
        }

        private IEnumerator Clap(Attempt attempt, Boss boss)
        {
            string clap = StateOf(boss, typeof(EarthBoss.EarthBossEarthClapState));
            bool ready = false;
            yield return Until(LimitSec, () => MayBegin(boss, typeof(EarthBoss.EarthBossEarthClapState)));
            Order(LeaveArm, ClapCase);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            ForgetTheHand();
            yield return Until(LimitSec, () => MayBegin(boss, typeof(EarthBoss.EarthBossEarthClapState)));
            if (ready && clap != "" && boss.UpdateTargetInfo(-1f, false) != null) yield return BeginAsInGame(boss, clap);
            yield return Until(AttackSec, () => _stonesFrom != null);
            yield return Wait(ShownSec);
            Order(LeaveSay, ClapCase);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            if (said.Length != 2 || Number(said[1]) <= 0f)
            {
                attempt.Miss($"the guest saw no stroke in a long frame ({GuestSays()}; the host {HandNow()}) {_fault}");
                yield break;
            }
            Tell(ClapCase, Number(said[0]) <= SamePlaceOfHand && _fault == "",
                $"in a frame of {Text(LongFrameSec)} s that began {said[1]} s before the stroke, the guest's crater lay {said[0]} units from its stones, at most {Text(SamePlaceOfHand)} {_fault}");
        }

        // The game lets an enemy go for anything among the allies: a stone wall or a decoy stands there without being an entity, as this does.
        private IEnumerator TryDecoy()
        {
            Enemy mage = null!;
            yield return Spawned("ThunderMage", made => mage = made);
            string spread = StateOf(mage, typeof(ThunderMage.ThunderMageIonSpreadState));
            bool ready = false, atDecoy = false;
            yield return Until(AttackSec, () => MayBegin(mage, typeof(ThunderMage.ThunderMageIonSpreadState)));
            // It runs at the wizard, and after a second it was nearer to him than to the decoy, and went for him (2026-12-28_16-46-23, 384.2 to 386.3 s).
            // So it goes back to where it came from and stands there until both screens are ready.
            KeepStill(mage, true);
            mage.movement.EndMovement();
            EnemyPlaces.Put(mage, _home + Beside * _up);
            Order(LeaveArm, OneAim);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Wait(ShownSec); // the guest's stands there too
            var decoy = new GameObject("DecoyOfTheTest");
            decoy.transform.position = mage.transform.position + DecoyAway * Vector3.right;
            GameController.allies.Add(decoy);
            try
            {
                _ways.Clear();
                _notesWay = true;
                atDecoy = mage.UpdateTargetInfo(-1f, false)?.gameObject == decoy;
                KeepStill(mage, false);
                if (ready && spread != "" && atDecoy) yield return BeginAsInGame(mage, spread);
                yield return Wait(ShownSec);
                _notesWay = false;
            }
            finally
            {
                GameController.allies.Remove(decoy);
                UnityEngine.Object.Destroy(decoy);
            }
            Order(LeaveSay, OneAim);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestAims().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new Vector2(Number(p[0]), Number(p[1]))).ToList();
            float apart = _ways.Count > 0 && there.Count > 0 ? there.Max(way => Vector2.Angle(_ways[0], way)) : -1f;
            _fault += AimedAlike();
            bool tested = atDecoy && _ways.Count > 0 && Vector2.Angle(_ways[0], Vector2.right) < 45f;
            Tell(DecoyCase, tested && apart >= 0f && apart <= SameWay && _fault == "",
                (tested ? "" : $"nothing was tested, the host's mage {(atDecoy ? "saw the decoy and did not aim at it" : "went for another")}; ")
                + $"its aims on the two screens are {(apart < 0f ? "?" : Text(apart))} degrees apart, on the guest: {GuestSays()} {_fault}");
        }
    }
}
#endif

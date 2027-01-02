#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A case of attack-meets (AttackMeetsProof.cs says what it shows and when it fails).
    internal sealed partial class AttackMeetsProof
    {
        private const string PartnerCase = "LightningBoss-partner-struck", PartnerArm = "partner-arm", PartnerStrike = "partner-strike", NoPartner = "no partner";
        private const string PartnerComes = "LightningBoss-partner-comes", PartnerAway = "partner-away", PartnerBack = "partner-back";
        private const float AwaySec = 0.15f, NoWordSec = 2f; // how long she is not here after the word, and at most without one
        private static float _noWordAt, _backAt;
        private static int _shownEarly;
        private static bool _hearsPartner, _seesPartner;
        private static int _ownNumbers, _ownHeavy, _looksBefore, _partnerLooks; // guest, of its own blow on the partner
        private static float _answerAt;
        private static readonly List<string> _overPartner = new List<string>(); // the numbers that rise from the partner on this screen

        // Every number that anybody sees begins here, the game's and those that the mod shows for the host.
        private static void NumberRises(string __0, Transform __5, bool __8)
        {
            var partner = FightingBoss() is Boss boss ? HitLooks.PartnerOf(boss) : null;
            if (partner != null && __5 != null && __5.GetComponentInParent<Entity>() == partner.GetComponentInParent<Entity>()) _overPartner.Add(new string(__0.Where(char.IsDigit).ToArray()) + (__8 ? "!" : ""));
        }

        private static string RisesOverPartner() => string.Join("+", _overPartner.ToArray());

        private static void WatchPartner()
        {
            _overPartner.Clear();
            if (_seesPartner) return;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(OverheadNumber), nameof(OverheadNumber.Activate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NumberRises)));
            _seesPartner = true;
        }

        private static void NumberOfOwn(bool __runOriginal)
        {
            if (__runOriginal && HitNumbers.BeingHit is HealthProxy) _ownNumbers++;
        }

        private static void HeavyOfOwn(string __0, bool __runOriginal)
        {
            if (__runOriginal && __0 == HitEffects.CriticalSound && HitNumbers.BeingHit is HealthProxy) _ownHeavy++;
        }

        private static bool StrikePartner(int damage, bool critical)
        {
            var boss = FightingBoss();
            var partner = boss != null ? HitLooks.PartnerOf(boss) : null;
            if (partner == null) return false;
            partner.invulnerable = false;
            partner.TakeDamage(new AttackInfo
            {
                skillCategory = Wizard(0).skillCategory, skillID = "AttackMeets", damage = damage, elementType = ElementType.Fire, subElementType = ElementType.Fire,
                critHitChance = critical ? 2f : 0f, critDmgModifier = 1.5f, showDamageEffect = true, showDamageNumber = true,
                attackerPosition = (Vector2)partner.transform.position + Vector2.left
            });
            return true;
        }

        private IEnumerator TryPartner()
        {
            yield return MeetBoss(PartnerCase, "LightningBossLevel");
            if (_boss == null) yield break;
            Order(PartnerArm);
            yield return Until(LimitSec, () => GuestSays() != "");
            bool ready = GuestSays() == Ready;
            HitNumbers.OverPartner.Clear();
            WatchPartner();
            bool struck = ready && StrikePartner(30, false);
            yield return Wait(1f);
            Order(PartnerStrike);
            struck &= StrikePartner(40, true);
            yield return Until(LimitSec, () => GuestSays() != "");
            string seen = RisesOverPartner(), here = string.Join(",", HitNumbers.OverPartner.ToArray()), there = GuestSays();
            Tell(PartnerCase, struck && HitNumbers.OverPartner.Count == 2 && _overPartner.Count == 2 && there == here + " own 0 heavy 0 looks 1 seen " + seen && _fault == "",
                $"numbers over the partner: on the host {here} seen {seen}, the guest says: {(ready ? there : NoPartner)} {_fault}");
        }

        private IEnumerator TryPartnerComes()
        {
            yield return MeetBoss(PartnerComes, "LightningBossLevel");
            if (_boss == null) yield break;
            Order(PartnerAway);
            yield return Until(LimitSec, () => GuestSays() != "");
            bool ready = GuestSays() == Ready;
            HitNumbers.OverPartner.Clear();
            WatchPartner();
            bool struck = ready && StrikePartner(30, false);
            Order(PartnerBack);
            yield return Until(LimitSec, () => GuestSays() != "");
            string seen = RisesOverPartner(), here = string.Join(",", HitNumbers.OverPartner.ToArray()), there = GuestSays();
            Tell(PartnerComes, struck && HitNumbers.OverPartner.Count == 1 && _overPartner.Count == 1 && there == here + " early 0 looks 1 seen " + seen && _fault == "",
                $"a number over the partner before the guest has her: on the host {here} seen {seen}, the guest says: {(ready ? there : NoPartner)} {_fault}");
        }

        private void ObeyPartnerComes(string[] order, bool isNew)
        {
            float now = Time.unscaledTime;
            if (order[1] == PartnerAway)
            {
                if (!isNew) return;
                bool stands = FightingBoss() is Boss boss && HitLooks.PartnerOf(boss) != null;
                HitNumbers.OverPartner.Clear();
                WatchPartner();
                HitNumbers.BeforePartner = 0;
                _looksBefore = HitLooks.ShownForHost;
                _backAt = _answerAt = 0f;
                Diagnostics.SyncRecorder.StepApart("the lightning boss's partner counts as not made yet on this screen only, until the word of a blow on her is here");
                HitLooks.PartnerToCome = stands;
                Answer(order, stands ? Ready : NoPartner);
                return;
            }
            if (isNew) _noWordAt = now + NoWordSec;
            if (HitLooks.PartnerToCome)
            {
                if (_backAt == 0f && HitNumbers.BeforePartner > 0) _backAt = now + AwaySec;
                if (now < (_backAt > 0f ? _backAt : _noWordAt)) return;
                _shownEarly = HitNumbers.OverPartner.Count;
                HitLooks.PartnerToCome = false;
                _answerAt = now + 1f;
            }
            if (_answerAt == 0f || now < _answerAt) return;
            _answerAt = 0f;
            Answer(order, HitNumbers.BeforePartner == 0 ? "no word came while she was away"
                : $"{string.Join(",", HitNumbers.OverPartner.ToArray())} early {_shownEarly} looks {HitLooks.ShownForHost - _looksBefore} seen {RisesOverPartner()}");
        }

        private void ObeyPartner(string[] order, bool isNew)
        {
            if (order[1] == PartnerArm)
            {
                if (!isNew) return;
                if (!_hearsPartner)
                {
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(OverheadNumberPool), nameof(OverheadNumberPool.DisplayOverheadNumber)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NumberOfOwn)));
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayWithDistAndSPR)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HeavyOfOwn)));
                    _hearsPartner = true;
                }
                HitNumbers.OverPartner.Clear();
                WatchPartner();
                _ownNumbers = _ownHeavy = 0;
                _looksBefore = HitLooks.ShownForHost;
                Answer(order, FightingBoss() is Boss boss && HitLooks.PartnerOf(boss) != null ? Ready : NoPartner);
                return;
            }
            if (isNew)
            {
                _partnerLooks = HitLooks.ShownForHost - _looksBefore; // of the blow that this screen did not strike
                StrikePartner(47, true);
                _answerAt = Time.unscaledTime + 1f; // the host's second number is on its way still
            }
            if (_answerAt == 0f || Time.unscaledTime < _answerAt) return;
            _answerAt = 0f;
            Answer(order, $"{string.Join(",", HitNumbers.OverPartner.ToArray())} own {_ownNumbers} heavy {_ownHeavy} looks {_partnerLooks} seen {RisesOverPartner()}");
        }
    }
}
#endif

#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The step burn-before-its-enemy of last-moments: LastMomentsProof.cs says what it shows and when it fails.
    internal sealed partial class LastMomentsProof
    {
        private const float NumberWaitsSec = 0.2f, HeldAtMostSec = 5f; // a number is kept for half a second
        private static readonly System.Reflection.MethodInfo ApplySpawn = AccessTools.DeclaredMethod(typeof(EnemyStateSync), "ClientApplySpawn");
        private static readonly System.Reflection.FieldInfo EarlyBurns = AccessTools.Field(typeof(EnemyStatusSync), "_news");

        // Guest.
        private static readonly List<object[]> _heldSpawns = new List<object[]>();
        private static readonly List<string> _numbersEarly = new List<string>(), _numbersShown = new List<string>();
        private static bool _holdsSpawns, _burnWasEarly, _burned;
        private static float _releaseAt;

        private static void HoldTheKnight()
        {
            _holdsSpawns = false;
            _heldSpawns.Clear();
            F4Patches.Harmony.Patch(ApplySpawn, prefix: new HarmonyMethod(typeof(LastMomentsProof), nameof(ComesLater)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitNumbers), "Show"), prefix: new HarmonyMethod(typeof(LastMomentsProof), nameof(NumberComes)));
        }

        private static bool ComesLater(byte[] __0, bool __1)
        {
            if (!_holdsSpawns) return true;
            _heldSpawns.Add(new object[] { __0, __1 });
            return false;
        }

        private static void NumberComes(HitNumber __0)
        {
            if (__0.IsWizard) return;
            bool early = EnemyStateSync.ArrivalOf(__0.Target) == Arrival.ToCome;
            (early ? _numbersEarly : _numbersShown).Add($"{__0.Target}:{__0.Damage}");
            if (early && _holdsSpawns) _releaseAt = Mathf.Min(_releaseAt, Time.unscaledTime + NumberWaitsSec);
        }

        private void ObeyBurns(string[] order, bool isNew)
        {
            if (order[1] == Burnt)
            {
                if (isNew) Answer(order, $"{(_burnWasEarly ? "early" : "late")} {(_burned ? "burns" : "no flames")} numbers {_numbersEarly.Count} early, {_numbersEarly.Count(n => !_numbersShown.Contains(n))} lost");
                return;
            }
            if (isNew)
            {
                _burnWasEarly = _burned = false;
                _numbersEarly.Clear();
                _numbersShown.Clear();
                _releaseAt = Time.unscaledTime + HeldAtMostSec;
                _holdsSpawns = true;
                Diagnostics.SyncRecorder.NewsHeld(true);
            }
            Answer(order, "ready");
            if (_holdsSpawns)
            {
                if (Time.unscaledTime < _releaseAt) return;
                _holdsSpawns = false;
                _burnWasEarly = ((EarlyNews<EnemyStatus>)EarlyBurns.GetValue(null)).Count > 0;
                foreach (var spawn in _heldSpawns) ApplySpawn.Invoke(null, spawn);
                _heldSpawns.Clear();
                Diagnostics.SyncRecorder.NewsHeld(false);
            }
            foreach (var enemy in LivingEnemies())
                _burned |= enemy.dotManager != null && EnemyStatusSync.RunningOn(enemy.dotManager).Values.Any(status => status is BurnDoTEffect);
        }

        private IEnumerator BurnsBeforeItComes(Vector2 at)
        {
            Order(Burns);
            yield return Until("guest-holds-the-knight", LimitSec, () => GuestSays() == "ready");
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            knight.health.deathProof.AddMod(_survive);
            yield return Until("knight-of-the-burn-is-known", LimitSec, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
            yield return Wait(0.1f); // Enemy.Start sets the health
            knight.dotManager.AddDot(new BurnDoTEffect(Wizard(0).skillCategory, 1, knight, Wizard(0)));
            knight.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 5, entity = Wizard(0) });
            yield return Wait(1.5f);
            Order(Burnt);
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            bool tested = there.StartsWith("early") && !there.Contains("numbers 0 early");
            Check("burn-before-its-enemy", tested && there.Contains(" burns ") && there.EndsWith(", 0 lost"), "on the guest: " + there + (tested ? "" : "; nothing was tested, burning and number were to come before the knight"));
            knight.health.deathProof.RemoveMod(_survive);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
            yield return Wait(1f);
        }
    }
}
#endif

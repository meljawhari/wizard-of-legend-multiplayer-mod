#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // fire-boomerang: the boomerang of a fire archer bends round from the way it flew as it turned, so the word of its turn must say that way. The guest's copy is turned aside by 60 degrees right after the
    // throw; 0.4 s after it turned for home it must be where the host's was 0.4 s after its turn. In ReboundSync.cs, HasTurned, with "byte way = 0;" only this one fails, several units off
    // (playthrough-hard 2026-12-30_14-26-02, 434.5 s: 6.5 units).
    internal sealed partial class ShotsApartProof
    {
        private const string FireBoomerangs = "fire-boomerang";
        private const float ThrowsFrom = 3f, AsideDegrees = 60f, AfterTurnSec = 0.4f, SameCurve = 1.5f, ArcherLivesSec = 1.5f;

        private static readonly HashSet<FireBoomerang> _boomerangsBefore = new HashSet<FireBoomerang>();
        private static FireBoomerang? _boomerang;
        private static bool _boomerangAside;
        private static float _boomerangTurned;
        private static Vector2? _boomerangAt;

        private static void AwaitBoomerang()
        {
            _boomerangsBefore.Clear();
            foreach (var one in SceneThings.All<FireBoomerang>()) _boomerangsBefore.Add(one);
            _boomerang = null;
            _boomerangAside = false;
            _boomerangTurned = -1f;
            _boomerangAt = null;
        }

        private static void WatchBoomerang(bool aside)
        {
            if (_boomerang == null)
            {
                if (_boomerangTurned >= 0f) return; // it was over before its time
                _boomerang = SceneThings.All<FireBoomerang>().FirstOrDefault(one => !one.boomerangReturning && !_boomerangsBefore.Contains(one));
                if (_boomerang == null) return;
            }
            if (aside && !_boomerangAside && !_boomerang.boomerangReturning)
            {
                _boomerangAside = true;
                Diagnostics.SyncRecorder.StepApart("the fire archer's boomerang flies another way on this screen");
                _boomerang.moveVector = Quaternion.Euler(0f, 0f, AsideDegrees) * _boomerang.moveVector;
            }
            if (!_boomerang.boomerangReturning) return;
            if (_boomerangTurned < 0f) _boomerangTurned = Time.time;
            if (_boomerangAt == null && Time.time - _boomerangTurned >= AfterTurnSec) _boomerangAt = _boomerang.transform.position;
        }

        private static string BoomerangText() => _boomerangAt is Vector2 at ? $"{Text(at.x)}:{Text(at.y)}:{(_boomerangAside ? 1 : 0)}" : "";

        private IEnumerator FireArcher(Vector2 middle, Vector2 way)
        {
            yield return Places(0, middle - ThrowsFrom * way, middle - (ThrowsFrom + 2f) * way);
            var archer = Enemy.Spawn("FlameArcher", middle + ThrowsFrom * way, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(archer); // it winds up and shoots again and again in one Attack state, and would never rest (rehearsal of 31 Dec 14:39)
            archer.health.deathProof.AddMod(_survive);
            yield return Until("archer-has-a-target", LimitSec, () => archer.GetComponent<EnemyNetId>() != null && archer.closestTargetInfo != null && archer.closestTargetInfo.hurtBoxTransform != null);
            Order(FireBoomerangs);
            yield return Until("guest-awaits-it", LimitSec, () => GuestSays() == Ready);
            yield return Until("archer-rests", LimitSec, () => !EnemyKept.Attacks(archer.fsm.currentState)); // not in the middle of an attack of its own
            AwaitBoomerang();
            archer.fsm.ChangeState("FlameArcherFireBoomerang", true);
            yield return Within(LimitSec, () =>
            {
                WatchBoomerang(false);
                return _boomerangAt != null;
            });
            yield return Wait(0.5f); // the guest's is a little later
            Order(Count, FireBoomerangs);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(':');
            bool both = _boomerangAt != null && there.Length == 3;
            if (_boomerangAt == null || both && there[2] != "1") Check(FireBoomerangs, false, $"nothing was tested: \"{BoomerangText()}\" on the host, \"{GuestSays()}\" on the guest, which was to be turned aside");
            else
            {
                float apart = both ? Vector2.Distance(_boomerangAt!.Value, new Vector2(Number(there[0]), Number(there[1]))) : float.PositiveInfinity;
                Check(FireBoomerangs, both && apart <= SameCurve, $"{apart.ToString("F2", CultureInfo.InvariantCulture)} units apart {AfterTurnSec} s after it turned, at most {SameCurve} ({BoomerangText()} on the host, {GuestSays()} on the guest)");
            }
            archer.health.deathProof.RemoveMod(_survive);
            if (archer != null) archer.health.TakeDamage(new AttackInfo { skillID = "ShotsApart", damage = 99999 });
            yield return Wait(ArcherLivesSec);
        }
    }
}
#endif

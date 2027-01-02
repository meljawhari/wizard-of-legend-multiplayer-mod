#if DEBUG
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps ended-at-birth-* of shots-meet: what ends in the very frame in which it was made, before its Start sets its clocks anew. Each screen makes three shots there:
    // - the wind of an Air Trap Dash before a blade that takes it at once: the guest's by the host's word, as in soak-versus-4p 2026-12-30_15-26-47 (568.4 s), the host's by the blade itself;
    // - the same wind without a blade, so that it is seen that this wind flies at all;
    // - a boomerang whose flight is over at once (HostsWord.EndFlight): it has to turn.
    internal sealed class EndedAtBirth
    {
        internal const float FliesSec = 0.6f, TurnsWithinSec = 0.25f, FreeAtLeast = 2.5f;
        private const float Apart = 2.5f, Speed = 8f, LastsSec = 2f; // the blade reaches no other shot
        private const int WindOfTheTest = 66000;
        private static readonly MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D"), ReadTheWord = AccessTools.DeclaredMethod(typeof(ShotsMeet), "Tick");

        private static readonly FieldInfo ParentTrans = AccessTools.Field(typeof(EarthBoomerang), "parentTrans");

        private sealed class Way
        {
            internal Projectile? Shot;
            internal Vector2 From;
            internal float Far;

            internal bool Follow()
            {
                if (Shot == null || !Shot.gameObject.activeInHierarchy) return false;
                Far = Mathf.Max(Far, Vector2.Distance(From, Shot.transform.position));
                return true;
            }
        }

        private readonly Way _taken, _free;
        private readonly Projectile _turns;
        private readonly float _madeAt = Time.time;
        private float _turnedAfter = -1f;
        internal bool Took { get; }

        internal EndedAtBirth(Vector2 at, Player caster, ReflectShield blade, bool host, int step)
        {
            _taken = Wind(at, caster);
            _free = Wind(at + Apart * Vector2.down, caster);
            var its = _taken.Shot!.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == _taken.Shot.transform, "the wind's own collider");
            Diagnostics.SyncRecorder.StepApart("each screen makes shots of its own that end at once");
            if (host) Negates.Invoke(blade.GetComponentInChildren<NegateProjectiles>(true), new object[] { its });
            else
            {
                AttackDice.Renumber(_taken.Shot, WindOfTheTest + step); // the word finds it by that
                ShotsMeet.Hear(new ShotMet { Kind = ShotMetKind.Negated, Flight = WindOfTheTest + step, X = at.x, Y = at.y, BladeX = at.x, BladeY = at.y, Wizard = ShotMet.Nobody });
                ReadTheWord.Invoke(null, null);
            }
            Took = _taken.Shot.forcedReturn;

            Vector2 above = at + Apart * Vector2.up;
            _turns = Make(EarthBoomerang.Prefab, above, caster, "UseEarthBoomerang");
            // The cast gives it the place to come back to (UseEarthBoomerang.ExecuteSkill). Without one it is gone as its flight is over, and never turns (EarthBoomerang.Update; the rehearsal
            // of 2026-12-30_18-26-25). It has no number, so no word of the host's has a part in its turn (ReboundSync.Started).
            ParentTrans.SetValue(_turns, caster.attackOriginTrans);
            _turns.flyTime = FliesSec;
            _turns.moveSpeed = Speed;
            HostsWord.EndFlight(_turns);
        }

        private static Way Wind(Vector2 at, Player caster) => new Way { Shot = Make(VacuumShot.Prefab, at, caster, "AirTrapDash"), From = at };

        private static Projectile Make(GameObject prefab, Vector2 at, Player caster, string skill)
        {
            var shot = Projectile.CreateProjectile(caster, prefab, at, Quaternion.identity, null);
            shot.attackBox.SetAttackInfo(caster.skillCategory, skill, 1, false);
            shot.moveVector = Vector2.right;
            return shot;
        }

        /// <summary>Once in each frame. How far the two winds came and after what time the boomerang turned (-1: it never did); "" as long as it goes on.</summary>
        internal string Follow()
        {
            if (_turnedAfter < 0f && _turns != null && _turns.boomerangReturning) _turnedAfter = Time.time - _madeAt;
            bool flies = _taken.Follow() | _free.Follow();
            if ((flies || _turnedAfter < 0f) && Time.time - _madeAt < LastsSec) return "";
            if (_turns != null) Object.Destroy(_turns.gameObject);
            return string.Join(",", new[] { _taken.Far, _free.Far, _turnedAfter, Took ? 1f : 0f }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
        }
    }
}
#endif

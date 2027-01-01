#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Two checks of last-moments (LastMomentsProof.cs says what they show and when they fail): the host's game puts an enemy somewhere else at once.
    internal sealed partial class LastMomentsProof
    {
        private const string Puts = "puts", Hides = "Stealth", Summoner = "SuperSummoner", CallsOrbs = "SuperSummonerOrbMinion";
        private const float Leap = 0.4f;    // units in a picture: an enemy that walks makes 0.1
        private const float PutBy = 3f;     // units in all
        private const float PushedOut = 1f; // units: one that is put into a wall is pushed out of it in the next pictures, on the host too (2026-12-28_23-49-17: 10 and then 0.48)
        private const float StandSec = 0.4f, SeesAll = 40f, OrbSec = 8f, CalledTo = 6f;
        private const int LeastOrbs = 2;
        // An orb's own rush, and that of one that the summoner has called into a line: that one counted as put elsewhere, and seen in between, if it ended before
        // the guest was asked (2026-12-28_19-50-53: one hit something after 5.5 units, "7 1").
        private static readonly string[] Rushes = { "Attack", "QueuedAttack" };

        private static readonly AccessTools.FieldRef<SuperSummoner, List<Entity>> CalledOrbs = AccessTools.FieldRefAccess<SuperSummoner, List<Entity>>("orbChList");

        // Guest: how often one came to stand elsewhere, and how often it took more than one picture for that.
        private sealed class Way
        {
            public Vector2 At;
            public float Far;
            public float Longest; // step
            public int Pictures;
        }

        private readonly Dictionary<Enemy, Way> _ways = new Dictionary<Enemy, Way>();
        private int _puts, _glides;

        private void ForgetPuts()
        {
            _ways.Clear();
            _puts = _glides = 0;
        }

        private void WatchPuts(string kind)
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (!(pair.Value is Enemy enemy) || enemy.GetType().Name != kind || enemy.fsm == null) continue;
                Vector2 at = enemy.transform.position;
                if (System.Array.IndexOf(Rushes, enemy.fsm.currentStateName) >= 0 && enemy.attack != null && enemy.attack.gameObject.activeSelf)
                {
                    _ways.Remove(enemy); // an orb rushes off, fast
                    continue;
                }
                if (!_ways.TryGetValue(enemy, out Way way)) _ways[enemy] = way = new Way { At = at };
                float step = Vector2.Distance(at, way.At);
                way.At = at;
                if (step > Leap)
                {
                    way.Far += step;
                    way.Longest = Mathf.Max(way.Longest, step);
                    way.Pictures++;
                    continue;
                }
                if (way.Far >= PutBy)
                {
                    _puts++;
                    if (way.Pictures > 1 && way.Far - way.Longest > PushedOut) _glides++;
                }
                way.Far = way.Longest = 0f;
                way.Pictures = 0;
            }
        }

        private static void Leave()
        {
            foreach (var enemy in SceneThings.All<Enemy>()) enemy.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
        }

        // It sees nobody by itself: it stands until the test lets it act. An attack or a rush would look like a glide.
        private static void Blind(Enemy enemy)
        {
            enemy.alertRadius = enemy.maxAlertDistance = 0f;
            HarmlessEnemy.Make(enemy);
        }

        private void JudgePuts(string name, int here, int tries)
        {
            string[] there = GuestSays().Split(' ');
            bool tested = here >= tries && there.Length == 2 && int.Parse(there[0]) >= tries;
            Check(name, tested && there[1] == "0", (tested ? "" : "nothing was tested: ") + $"put elsewhere {here} times on the host, expected at least {tries}; on the guest: \"{GuestSays()}\", times and how often it was seen in between");
        }

        private IEnumerator RoguesHide(Vector2 at)
        {
            yield return Wait(1f);
            Order(Puts, Rogue);
            yield return Until("guest-watches-rogues", LimitSec, () => GuestSays() == "0 0");
            int here = 0;
            for (int i = 0; i < Times; i++)
            {
                var rogue = (MiniBoss)Enemy.Spawn(Rogue, at, Level.levelContainer, false, true, false, true, false);
                Blind(rogue);
                yield return Until("hiding-rogue-is-known", LimitSec, () => EnemyStateSync.HasId(rogue) && rogue.fsm != null && rogue.fsm.currentState != null);
                Blind(rogue); // once more: its own Start can have set them
                yield return Wait(StandSec);
                Vector2 before = rogue.transform.position;
                if (rogue.UpdateTargetInfo(SeesAll, false) != null) rogue.fsm.ChangeState(Hides, true);
                yield return Wait(0.05f);
                if (rogue != null && Vector2.Distance(before, rogue.transform.position) >= PutBy) here++;
                yield return Wait(1f);
                Leave();
                yield return Wait(1f);
            }
            JudgePuts("rogue-hides-at-once", here, Times);
        }

        /// <summary>What a super summoner does to one of its orbs, without its bursts of light. With a way it rushes off that way.</summary>
        internal static void Call(OrbChargeFamiliar orb, Vector3 place, Vector2? way = null)
        {
            SummonerOrbs.Puts = true;
            try
            {
                orb.fsm.ChangeState(orb.fsm.defaultStateName, true);
                if (way != null) orb.QueueAttackState(way, true);
            }
            finally
            {
                SummonerOrbs.Puts = false;
            }
            orb.transform.position = place;
            orb.movement.EndMovement();
        }

        private const string ArmorAgain = "armor-again";
        private const int BreaksInARow = 2;
        private static int _armorBroke; // on this screen, for all to see

        // Under the same conditions the game shows it (MiniBoss.AllowHurtState).
        private static void WatchArmor()
        {
            _armorBroke = 0;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MiniBoss), "AllowHurtState"), prefix: new HarmonyMethod(typeof(LastMomentsProof), nameof(ArmorBreaks)));
        }

        private static void ArmorBreaks(MiniBoss __instance, bool __0, bool __1)
        {
            if (__0 && !__1 && __instance is SuperSummoner && __instance.fsm != null && !__instance.fsm.currentStateName.Contains("Dead")) _armorBroke++;
        }

        // As after his blast: his armor is off. Then the last of his orbs falls, which breaks it once more and stuns him.
        private IEnumerator ArmorBreaksAgain(Vector2 at)
        {
            var summoner = (SuperSummoner)Enemy.Spawn(Summoner, at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(summoner);
            yield return Until("armored-summoner-is-known", LimitSec, () => EnemyStateSync.HasId(summoner) && summoner.fsm != null && summoner.fsm.currentState != null);
            yield return Wait(StandSec);
            Entity[] Orbs() => CalledOrbs(summoner).Where(o => o is OrbChargeFamiliar && o.health.CurrentHealthValue > 0 && EnemyStateSync.HasId(o)).ToArray();
            if (summoner.UpdateTargetInfo(SeesAll, false) != null) summoner.fsm.ChangeState(CallsOrbs, true);
            yield return Within(OrbSec, () =>
            {
                foreach (var orb in Orbs()) Blind((Enemy)orb);
                return Orbs().Length >= LeastOrbs && summoner.fsm.currentStateName != CallsOrbs;
            });
            Blind(summoner);
            yield return Wait(StandSec);
            Order(ArmorAgain);
            yield return Until("guest-watches-armor", LimitSec, () => GuestSays() == "0 on");
            _armorBroke = 0;
            int orbs = Orbs().Length;
            bool wasOn = !EnemyArmor.IsOff(summoner);
            summoner.AllowHurtState(true, false, false);
            yield return Within(ShownSec, () => GuestSays() == "1 off");
            string between = GuestSays();
            bool stillOff = EnemyArmor.IsOff(summoner);
            foreach (var orb in Orbs()) orb.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
            yield return Within(ShownSec, () => _armorBroke >= BreaksInARow && GuestSays().StartsWith(_armorBroke + " ", System.StringComparison.Ordinal));
            yield return Wait(1f);
            int here = _armorBroke;
            string there = GuestSays().Split(' ')[0];
            bool tested = orbs >= LeastOrbs && wasOn && between == "1 off" && stillOff && here == BreaksInARow;
            Check("armor-breaks-again", tested && there == here.ToString(), (tested ? "" : $"nothing was tested ({orbs} orbs, armor on before {wasOn}, the guest saw \"{between}\", off as they fell {stillOff}): ")
                + $"his armor broke for all to see: {here} times on the host, {there} times on the guest");
            Leave();
            yield return Wait(1f);
        }

        // In the middle of its attack the summoner calls them around itself (SuperSummonerBlastState.RecallMinions). Here only what that does to an orb,
        // it stands anew and is 6 units away: the call itself would show its bursts of light on the host's screen alone.
        private IEnumerator OrbsAreCalled(Vector2 at)
        {
            var summoner = (SuperSummoner)Enemy.Spawn(Summoner, at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(summoner);
            yield return Until("summoner-is-known", LimitSec, () => EnemyStateSync.HasId(summoner) && summoner.fsm != null && summoner.fsm.currentState != null);
            yield return Wait(StandSec);
            Entity[] Orbs() => CalledOrbs(summoner).Where(o => o is OrbChargeFamiliar && o.health.CurrentHealthValue > 0 && EnemyStateSync.HasId(o)).ToArray();
            if (summoner.UpdateTargetInfo(SeesAll, false) != null) summoner.fsm.ChangeState(CallsOrbs, true);
            yield return Within(OrbSec, () =>
            {
                foreach (var orb in Orbs()) Blind((Enemy)orb);
                return Orbs().Length >= LeastOrbs && summoner.fsm.currentStateName != CallsOrbs;
            });
            Blind(summoner);
            var orbs = Orbs();
            foreach (var orb in orbs)
            {
                orb.transform.position = summoner.transform.position;
                if (orb.rigidbody2D != null) orb.rigidbody2D.position = summoner.transform.position;
            }
            yield return Wait(StandSec);
            Order(Puts, nameof(OrbChargeFamiliar));
            yield return Until("guest-watches-orbs", LimitSec, () => GuestSays() == "0 0");
            var before = orbs.Select(o => (Vector2)o.transform.position).ToArray();
            for (int i = 0; i < orbs.Length; i++)
                Call((OrbChargeFamiliar)orbs[i], summoner.transform.position + Quaternion.Euler(0f, 0f, 360f * i / orbs.Length) * (CalledTo * Vector3.right));
            int here = 0;
            for (int i = 0; i < orbs.Length; i++)
                if (Vector2.Distance(before[i], orbs[i].transform.position) >= PutBy) here++;
            yield return Wait(1f);
            JudgePuts("orbs-called-at-once", here, LeastOrbs);

            // As SuperSummonerBlastState.FireMinions does: they stand for one frame, then wind up and rush off.
            orbs = Orbs();
            Order(Puts, nameof(OrbChargeFamiliar), "line");
            yield return Until("guest-watches-the-line", LimitSec, () => GuestSays() == "0 0");
            before = orbs.Select(o => (Vector2)o.transform.position).ToArray();
            here = 0;
            for (int i = 0; i < orbs.Length; i++)
            {
                Vector2 place = (Vector2)summoner.transform.position + new Vector2(i - orbs.Length / 2f, -2f);
                Call((OrbChargeFamiliar)orbs[i], place, Vector2.down);
                if (Vector2.Distance(before[i], place) >= PutBy) here++;
            }
            yield return Wait(1f);
            JudgePuts("orbs-called-into-a-line", here, LeastOrbs);
            Leave();
            yield return Wait(1f);
        }
    }
}
#endif

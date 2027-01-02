#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A test keeps an enemy still on the host, and says so to the comparison. Not in the middle of an attack: its copy would go on with that alone. The step that waited for his rest
    /// in vain did so all the same, and the last boss threw on on the guest's screen only (attack-meets-2 2026-12-29_12-01-23, 555 s). PatchCheck (Scripted.cs) keeps this the only way.
    /// </summary>
    [ModFeature]
    internal static class EnemyKept
    {
        // One kept still that has no health left is let go: the game lets nobody die whose Update does not run. Three knights that a step had struck down stood in the way of every shot
        // after it, hurt and with no health, to the end of the test (shots-meet 2026-12-30_19-30-13, O574).
        private static readonly List<Entity> _kept = new List<Entity>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(997, "kept enemies", LetTheDeadFall);

        private static void LetTheDeadFall()
        {
            for (int i = _kept.Count - 1; i >= 0; i--)
            {
                var enemy = _kept[i];
                if (enemy == null) _kept.RemoveAt(i);
                else if (enemy.health.CurrentHealthValue <= 0) Still(enemy, false); // takes it out of the list
            }
        }

        /// <summary>In an attack of any kind. A plain blow (Enemy.AttackState, of rogues, lancers, knights and more) is no SkillState: a rogue was kept still 83 ms after it had begun one,
        /// and the copy alone struck (ground-aims 2026-12-29_14-22-03, 234.8 s). Behind his shield and as he gets ready a boss may be kept.
        /// PatchCheck (Scripted.cs) fails for a state of an enemy that is neither here nor among those that do not attack.</summary>
        internal static bool Attacks(IState? state) =>
            state is Enemy.SkillState && !(state is FinalBoss.FinalBossIdleShieldState || state is Boss.BossReadyState)
            || state is Enemy.AttackState || state is EnemyTurret.TurretAttackState || state is PoisonPlant.PoisonPlantAttackState
            || state is Coffin.CoffinAttackState || state is Spider.AttackState || state is ZoneEnemy.ZoneAttackState
            || state is OrbChargeFamiliar.OrbChargeAttackState || state is OrbShootFamiliar.OrbShootAttackState || state is OrbMetalFamiliar.BurstAttackState || state is OrbMetalFamiliar.SpinAttackState
            || state is Contestant.AttackState || state is Contestant.DashState || state is Contestant.TornadoState || state is Contestant.SwordThrowState || state is Contestant.FireballState;

        /// <summary>He rests, a message has told the guests so, and they had the time to show it. Between two attacks a boss rests for half a second at least (BossIdleState), and drops his armor. An attack that a test begins
        /// in the very frame in which the last one ended leaves that out for the guests, which no game does (ground-aims 2026-12-29_19-10-39, 307.2 s: he rested 18 ms, by himself 2 s).
        /// NumberedWordsTests keeps this the only way.
        /// Told alone was not enough: the message goes out in the frame in which the rest begins, and LightningBoss-drum-dash put him 4 units on 18 ms later. The guests' copy came to its
        /// rest after that, and called his partner to the new place (attack-meets-4 2026-12-29_22-26-45, 130.0 s).</summary>
        internal static bool Rests(Boss? boss) => boss != null && boss.fsm != null && boss.fsm.currentStateName == "Idle" && EnemyStateSync.IdOf(boss.fsm) is EnemyNetId its && its.Span.IsShown(Time.time);

        /// <summary>The same for the last boss's rest behind his shield, after which he stands 1.5 s at least before he attacks again (91 times in 40 recordings). A grab that a step began 34 ms
        /// into it left that rest out for the guest, and with it the picture that only the rest puts up: his copy held its shield up all through the grab, 1.4 s
        /// (attack-meets-4 2026-12-30_06-46-05, 49.8 s).</summary>
        internal static bool RestsBehindHisShield(Boss? boss) => boss != null && boss.fsm != null && boss.fsm.currentState is FinalBoss.FinalBossIdleShieldState
            && EnemyStateSync.IdOf(boss.fsm) is EnemyNetId its && its.Span.IsShown(Time.time);

        /// <summary>A test lets a boss begin an attack. The animator goes over to its picture at once: the game's own attacks begin so that it has before the attack looks at the picture again.
        /// The ice boss's lances set RainbowCast on to where the picture is, and begun from outside that was still the one of his rest: 0.18 of its length on the host, 0 on the guest
        /// (ground-aims 2026-12-29_23-45-00, 37.9 s).</summary>
        internal static void Begins(Boss boss, string attack)
        {
            boss.fsm.ChangeState(attack, true);
            if (boss.anim != null) boss.anim.Update(0f);
        }

        /// <param name="inAttack">The step wants it to stop in its attack, and knows that the copy stops there too.</param>
        /// <returns>False: it is in an attack and goes on.</returns>
        internal static bool Still(Entity enemy, bool begins, bool inAttack = false)
        {
            if (begins && !inAttack && Attacks(enemy.fsm.currentState))
            {
                Plugin.Log.LogWarning($"[AUTOTEST] {enemy.name} is in {enemy.fsm.currentStateName} and is not kept still");
                return false;
            }
            if (enemy == null) { _kept.Remove(enemy!); return true; } // it fell into a pit meanwhile, and its body is gone
            enemy.enabled = !begins;
            _kept.Remove(enemy);
            if (begins) _kept.Add(enemy);
            if (EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId its) Diagnostics.SyncRecorder.KeptStill(its.Id, begins);
            return true;
        }
    }
}
#endif

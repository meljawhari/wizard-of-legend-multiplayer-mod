using System;
using System.Collections.Generic;
using HarmonyLib;

namespace WolMultiplayer
{
    // Attacks that let something off where the body stands and then move that body off at once: thrown back by their own shot, a step into the blow, a dash. A guest shows the body at
    // the host's places in real time, and its copy winds up in the game's time. So if slow motion begins, or a picture takes long, right after the host's shot, the copy was moved
    // first and let off from there: a water minion's shots 1.8 units off (spells-water 2026-12-29_15-21-12, 240.7 s). For these the host says when and from where it let off, and
    // the copy stays there until it has let off itself (StrikeHold, LetOffNews). Only bodies that go at 15 units a second and more. All attacks of the game that move and make something are looked at in tools/PatchCheck/Kicking.cs.
    internal static class OwnKicks
    {
        internal const int Nothing = -1;
        internal const int Dropped = Network.LetOffWatch.Dropped; // the part that was to come never does: its attack is ending

        // For a mark that is set once in an attack. If the game takes it back for a next part, that part needs a number of its own: the host's word about the first one still counted,
        // and after each of his dashes the fire boss leapt back to where it had begun, 9 units, for 0.3 s (own-kicks 2026-12-29_18-36-37, 53.5 s). tools/PatchCheck/Kicking.cs reads that.
        internal static readonly List<KeyValuePair<Type, string>> SetOnce = new List<KeyValuePair<Type, string>>();

        /// <summary>By kind of attack: which part comes next, or Nothing if none does from where it stands now.</summary>
        internal static readonly Dictionary<Type, Func<object, int>> Next = new Dictionary<Type, Func<object, int>>
        {
            // The strikes of the thunder rogue, down on a wizard and through one, over in 0.05 s.
            { typeof(ThunderRogue.ThunderRogueLightningMoveState), Until(typeof(ThunderRogue.ThunderRogueLightningMoveState), nameof(ThunderRogue.ThunderRogueLightningMoveState.delayCompleted), attack => ((ThunderRogue.ThunderRogueLightningMoveState)attack).delayCompleted) },
            // The fire boss runs along his dragon line, and his trail of fire begins where his body is as he sets off: up to 1.5 units further here (playthrough-earth 2026-12-27, version 282, 632.6 s).
            { typeof(FireBoss.FireBossDragonLineState), Until(typeof(FireBoss.FireBossDragonLineState), nameof(FireBoss.FireBossDragonLineState.shotStarted), attack => ((FireBoss.FireBossDragonLineState)attack).shotStarted) },
            // A summoner's orb rushes off with a burst of air and a sound. A guest was 0.2 s late after two long pictures, and the burst came 6 units from the host's (enemies-people-2
            // 2026-12-29_23-25-01, 102.9 s).
            { typeof(OrbChargeFamiliar.OrbChargeAttackState), Until(typeof(OrbChargeFamiliar.OrbChargeAttackState), nameof(OrbChargeFamiliar.OrbChargeAttackState.attackStarted), attack => ((OrbChargeFamiliar.OrbChargeAttackState)attack).attackStarted) },
            // The same: a spider's, a rogue's and a super knight's lunge begins with a burst of dust, a wind minion's with one of air. 20 units a second, from a standstill.
            { typeof(Enemy.LungeState), Until(typeof(Enemy.LungeState), nameof(Enemy.LungeState.lungeStarted), attack => ((Enemy.LungeState)attack).lungeStarted) },
            { typeof(WindMinion.WindMinionAttackState), Until(typeof(WindMinion.WindMinionAttackState), nameof(WindMinion.WindMinionAttackState.windupComplete), attack => ((WindMinion.WindMinionAttackState)attack).windupComplete) },
            // Thrown back by their shot. The laser of a chaos minion has its place from the beginning.
            { typeof(WaterMinion.WaterMinionAttackState), Until(typeof(WaterMinion.WaterMinionAttackState), nameof(WaterMinion.WaterMinionAttackState.atkCompleted), attack => ((WaterMinion.WaterMinionAttackState)attack).atkCompleted) },
            { typeof(LightningMinion.LightningMinionAttackState), LightningMinionsNext() },
            { typeof(FinalBoss.FinalBossSuperEraserState), Until(typeof(Enemy.SkillState), nameof(Enemy.SkillState.windupComplete), attack => ((Enemy.SkillState)attack).windupComplete) },
            // A step into each blow.
            { typeof(FinalBoss.FinalBossAirAttackState), attack => ((Enemy.SkillState)attack).windupComplete ? Nothing : ((FinalBoss.FinalBossAirAttackState)attack).comboCount },
            { typeof(FireBoss.FireBossFireComboState), CombosNext() },
            // He dashes, aims, shoots and is moved on by it at 60 units a second.
            { typeof(AirBoss.AirBossAirRailState), RailsNext() },
            // What a dash leaves where it begins: bombs, decoys, waves, trails of fire, blows.
            { typeof(Enemy.DashState), Until(typeof(Enemy.SkillState), nameof(Enemy.SkillState.windupComplete), attack => ((Enemy.SkillState)attack).windupComplete) },
            { typeof(FrostKnight.FrostKnightIceBashState), Until(typeof(Enemy.SkillState), nameof(Enemy.SkillState.windupComplete), attack => ((Enemy.SkillState)attack).windupComplete) },
            { typeof(ThunderKnight.ThunderKnightThunderChargeState), Until(typeof(ThunderKnight.ThunderKnightThunderChargeState), nameof(ThunderKnight.ThunderKnightThunderChargeState.dashStarted), attack => ((ThunderKnight.ThunderKnightThunderChargeState)attack).dashStarted) },
            { typeof(WindKnight.WindKnightWindLungeState), Until(typeof(WindKnight.WindKnightWindLungeState), nameof(WindKnight.WindKnightWindLungeState.attackStarted), attack => ((WindKnight.WindKnightWindLungeState)attack).attackStarted) },
            { typeof(FireBoss.FireBossFireDashState), DashesNext() }, // three in one attack
            { typeof(FireBoss.FireBossFlareFadeState), Until(typeof(FireBoss.FireBossFlareFadeState), nameof(FireBoss.FireBossFlareFadeState.dashStarted), attack => ((FireBoss.FireBossFlareFadeState)attack).dashStarted) },
        };

        /// <summary>Which part of its attack this enemy or helper lets off next from where it stands, or Nothing.</summary>
        internal static int NextOf(Entity entity)
        {
            object? state = entity.fsm?.currentState;
            if (state == null) return Nothing;
            for (var type = state.GetType(); type != null; type = type.BaseType)
                if (Next.TryGetValue(type, out var next)) return next(state);
            return Nothing;
        }

        private static Func<object, int> Until(Type owner, string mark, Func<object, bool> done)
        {
            SetOnce.Add(new KeyValuePair<Type, string>(owner, mark));
            return attack => done(attack) ? Nothing : 0;
        }

        // The mark goes before the next dash, and the number of dashes goes up as one begins. A wizard that he has touched ends the attack (exitQueued): then there is none any more, whatever the number.
        // Nothing in place of Dropped told a guest that he had let the next one off where he was touched, and the copy leapt back there for a picture, 1 unit (own-kicks 2026-12-30_10-19-59).
        private static Func<object, int> DashesNext()
        {
            return attack => ((FireBoss.FireBossFireDashState)attack).dashStarted ? Nothing : ((Enemy.SkillState)attack).exitQueued ? Dropped : ((FireBoss.FireBossFireDashState)attack).dashCounter >= ((FireBoss.FireBossFireDashState)attack).maxDashCount ? Nothing : ((FireBoss.FireBossFireDashState)attack).dashCounter;
        }

        // With the beat after his last blow he only steps back.
        private static Func<object, int> CombosNext()
        {
            return attack => ((FireBoss.FireBossFireComboState)attack).chasing || ((FireBoss.FireBossFireComboState)attack).comboCounter >= ((FireBoss.FireBossFireComboState)attack).maxComboCount ? Nothing : ((FireBoss.FireBossFireComboState)attack).comboCounter;
        }

        private static Func<object, int> LightningMinionsNext()
        {
            return attack => ((LightningMinion.LightningMinionAttackState)attack).moveCompleted && !((LightningMinion.LightningMinionAttackState)attack).attackCompleted ? 0 : Nothing;
        }

        private static Func<object, int> RailsNext()
        {
            return attack => ((AirBoss.AirBossAirRailState)attack).lockStarted && !((AirBoss.AirBossAirRailState)attack).lockCompleted ? ((AirBoss.AirBossAirRailState)attack).shotCounter : Nothing;
        }
    }
}

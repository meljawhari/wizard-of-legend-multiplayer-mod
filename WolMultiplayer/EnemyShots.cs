using System;
using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Counts the projectiles that enemies make, whatever the attack: each as it is made (see Network/ShotBooks.cs), and
    // those that are only seen when the game announces them. See ShotCount in Network/EnemyStream.cs for what the count is
    // for. The last boss has his own rules, and of a wizard's helpers only those count that WizardHelpers.CountsShots names.
    // Six attacks of the game never write into their shot whose it is (Nameless): nobody counted those, and one that only a guest's copy
    // fired stayed. What the shot itself says is left as the game has it, as the game reads it: who made it is kept beside it.
    [ModFeature]
    internal static class EnemyShots
    {
        private static readonly ShotBirths<Projectile> _births = new ShotBirths<Projectile>();
        private static readonly ShotMakers<Projectile, Entity> _makers = new ShotMakers<Projectile, Entity>(shot => shot == null);

        // All of them, of the enemies that are no bosses. A boss's go by the parts of the attack (AttackBeats), whoever they name.
        internal static readonly KeyValuePair<Type, string>[] Nameless =
        {
            new KeyValuePair<Type, string>(typeof(OrbShootFamiliar.OrbShootAttackState), "ShootFireball"),
            new KeyValuePair<Type, string>(typeof(EarthKnight.EarthKnightPoisonBolasState), "CreateBola"),
            new KeyValuePair<Type, string>(typeof(EarthMage.EarthMageShootRockState), "SummonBoulder"),
            new KeyValuePair<Type, string>(typeof(FrostRogue.FrostRogueThrowDaggerState), "CreateDagger"),
            new KeyValuePair<Type, string>(typeof(SuperRogue.SuperRogueShurikenState), "ThrowShuriken"),
            new KeyValuePair<Type, string>(typeof(WindRogue.WindRogueSlicingBarrageState), "CreateSlice"),
        };
#if DEBUG
        // Which these are is known only from the game's code: a run names each once.
        private static readonly HashSet<string> _uncounted = new HashSet<string>();
#endif

        private static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.Awake)), postfix: new HarmonyMethod(typeof(EnemyShots), nameof(Made)));
            Projectile.projectileSpawnEvent += Announced;
            foreach (var one in Nameless)
                harmony.Patch(AccessTools.DeclaredMethod(one.Key, one.Value), prefix: new HarmonyMethod(typeof(EnemyShots), nameof(MakesOne)),
                    finalizer: new HarmonyMethod(typeof(EnemyShots), nameof(HasMadeIt)));
        }

        private static void MakesOne(FSM ___fsm)
        {
            if (Online) _makers.Begin(EnemyStateSync.IdOf(___fsm)?.Entity);
        }

        private static void HasMadeIt() => _makers.Begin(null);

        private static void OnSessionEnd() => Clear();
        private static void OnSceneLoaded(string scene) => Clear();

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            _births.LetGo(shot => shot == null);
            _makers.LetGo();
        }

        private static void Clear()
        {
            _births.Clear();
            _makers.Clear();
        }

        private static bool Online => NetManager.IsHost || NetManager.IsConnected;

        // Its owner is not set yet.
        private static void Made(Projectile __instance)
        {
            if (!Online) return;
            _makers.Made(__instance);
            _births.Made(__instance);
            EnemyStateSync.ShotInAttack(__instance);
        }

        /// <summary>Counts the shots that have been made and not yet announced.</summary>
        internal static void Settle() => _births.Settle(Count);

        internal static ShotStage StageOf(Projectile shot) => _births.StageOf(shot);
        internal static void NoneBegins() => _births.NoneBegins();

        private static bool Count(Projectile shot)
        {
            var owner = OwnerOf(shot);
            if (ReferenceEquals(owner, null)) return shot == null; // gone without an owner: forgotten
            Tell(owner, shot);
            return true;
        }

        // The game calls this at the end of Projectile.Start: a throw here would end that for the handlers after ours.
        private static void Announced(Projectile shot)
        {
            if (!Online) return;
            try
            {
                EnemyStateSync.ShotInAttack(shot); // a boss's pool announces it as the attack launches it
                var told = _births.Announced(shot);
                var owner = OwnerOf(shot);
                if (told != ShotBirths<Projectile>.Told.Counted && !ReferenceEquals(owner, null)) Tell(owner, shot);
            }
            catch (Exception e)
            {
                Pump.Fault("enemy shots", e);
            }
        }

        // As Projectile.Start finds it, and else the enemy whose attack made it. One that a shield threw back has a new owner.
        internal static Entity? OwnerOf(Projectile shot) =>
            shot.parentEntity != null ? shot.parentEntity
            : shot.parentObject != null ? shot.parentObject.GetComponentInParent<Entity>() : MakerOf(shot);

        /// <summary>The enemy that made it, if the game does not write that into the shot (Nameless).</summary>
        internal static Entity? MakerOf(Projectile shot) => _makers.Of(shot);

        private static void Tell(Entity owner, Projectile shot)
        {
            // The bosses use the projectiles of fixed pools again and again, and none of these is counted anywhere. The game marks them, as it makes the
            // pool. By the game's code a guest who came in the middle of the fight, with a fresh pool, would count as many as the host: the game announces
            // each use, and once more at the first, where the owner is not known the first time (EnemyDeathTests.AShotOfAPoolCountsOnceWhetherNewOrNot).
            if (!shot.destroyOnDisable)
            {
#if DEBUG
                if (shot != null && owner != null && !(owner is Player) && _uncounted.Add(shot.name)) Plugin.Log.LogInfo($"[EnemyShots] not counted, as it does not end with its use: {shot.name} of {owner.GetType().Name}");
#endif
                return;
            }
            // Among enemies only a wind trap makes these, and names whoever set it off. The host counted one in the archer's chase and the copy had
            // it in the dash before, so its chase waited for one more, and its next arrow came 0.38 s late (playthrough-hard 2026-12-28_06-41-42, 705.9 s).
            if (shot is VacuumShot) return;
            if (owner == null || owner.fsm == null || owner is Player || owner is FinalBoss || (WizardHelpers.IsOne(owner) && !WizardHelpers.CountsShots(owner))) return;
            EnemyStateSync.Shot(owner, shot);
        }
    }
}

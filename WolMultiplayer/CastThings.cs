using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // What an arcana sends out that is no Projectile: a thrown axe, a wave, a trap. LateShots counts them with the shots of
    // the cast and takes back what the host's wizard never made.
    // Only arcana that let go of the thing at once, all of it in ExecuteSkill: they never look at it again, so it can simply go.
    // Lightning Sword to Earth Drill are also of arcana that keep nothing of it afterwards; the drills of Earth Drill are Projectiles that the state makes past CreateProjectile.
    // And what a swing of a basic arcana makes, for its lightning or sparks can come a while after it; its shots go the way of all shots.
    // Not here: what the wizard holds or stands in, what comes from a coroutine that a blow does not stop (meteors, the big
    // tornado), what is made as the cast begins, and what helps the wizard (WizardHelpers).
    internal static class CastThings
    {
        // Arcana, the method that makes one thing, and the field in which it is then. A second field: it makes two.
        private static readonly string[] Makers =
        {
            "UseEarthAxe CreateEarthAxe currentEA",
            "UseIceChakram CreateIceChakram currentIC",
            "UseFireBombard CreateThrownFireball currentFB",
            "UseChaosCluster ExecuteSkill currentCC",
            "SummonShark ExecuteSkill currentSB",
            "SummonBlizzardState CreateBlizzard currentSB",
            "SummonChurningEarth ExecuteSkill currentCE",
            "SummonFireWall CreateFireWall currentFW",
            "SummonIceWaveState CreateIceWave currentIW",
            "SummonPoisonWave ExecuteSkill currentPW",
            "SummonThunderWaveState CreateThunderWave currentTW",
            "UseAirWave ExecuteSkill currentAW",
            "UseCombustionWave ExecuteSkill currentCW",
            "UseDragonStomp CreateDragonStomp currentDS",
            "UseGraspingEarth CreateGraspingWave currentWave",
            "UseSpikeRing CreateSpikeRing currentSR",
            "UseVineWave CreateVineWave currentVW",
            "UseAquaDragon CreateAquaDragon currentAD",
            "UseBoulderDrop ExecuteSkill currentBD",
            "UseCircleBurner ExecuteSkill currentCB",
            "UseCoiledVine CreateCoiledVine currentLS",
            "UseEarthWheel CreateEarthWheel currentEW",
            "UseFlameTrap CreateFlameTrap currentFT",
            "UseIonSpike CreateIonSpike currentIS",
            "UseLightningSword ExecuteSkill currentLS",
            "UseRockBarrage ExecuteSkill curRock",
            "UseRockBarrage CreateBoulderDrop currentBoulder",
            "UseWaterSlam DropWaterBomb currentWB",
            "UseWaterSlam ThrowWaterBomb currentWB",
            "UseEarthDrill CreateEarthProjDrill currentEDP",
            "UseAquaBlitz FireAquaBlitz currentAB", // all of them are there from the start, and this throws one (UnthrownBalls)
            "MeleeAttackState ExecuteAttack currentAttackObject",
            "IceDaggerBasic CreateAttackObject currentAttackObject",
            "IceDaggerBasic CreateProjectile currentProjectile",
            "UseEarthAxeBasic ExecuteAttack currentAttackObject", // makes it as the cast begins, so that MeleeAttackState says it makes none; thrown when it was charged
            "UseAirStreakBasic CreateAirStreak currentAttackObject",
            "FlameCrossBasic CreateFireCross currentFC",
            "AirDartBasic CreateAirDart currentAD",
            "AirSpinBasic CreateAirSpinner currentAS",
            "AquaCrestBasic CreateAquaCrest currentAC",
            "FireBounceBasic CreateFireBounce currentFB",
            "ThunderOrbBasic CreateThunderOrb currentTO",
            "UseChaosBasic CreateChaosBasic currentCB",
            "UseFireOrbBasic CreateFlameReturner currentFR",
            "UseRockThrowBasic CreateRockThrow currentRT",
            "WaterArcBasic CreateWaterArc currentWA",
            "WindSlashBasic CreateEmpoweredProjectile currentWS",
            // Once swung they go on by themselves and burst, whatever becomes of the wizard: two bursts after the blow that came before the swing on the host
            // (soak-versus-4p 2026-12-29_22-02-09, 601.9 and 849.6 s).
            "UseIceChargeSwordBasic ExecuteAttack firstSword secondSword",
        };

        internal sealed class Thing
        {
            public Component It = null!;
            public string Name = "", Skill = "";
            public float At; // unscaled time
            public object? By; // the thing that made it, null: the cast itself
        }

        /// <summary>What these arcana make, by the types of their fields.</summary>
        internal static IEnumerable<Type> Kinds
        {
            get
            {
                foreach (string line in Makers)
                {
                    string[] words = line.Split(' ');
                    yield return AccessTools.Field(AccessTools.Inner(typeof(Player), words[0]), words[2]).FieldType;
                }
                yield return typeof(PhantomRogue);
            }
        }

        private static readonly Dictionary<MethodBase, FieldInfo> _fields = new Dictionary<MethodBase, FieldInfo>(), _second = new Dictionary<MethodBase, FieldInfo>();

        /// <summary>One method a part, so that no frame is long (ModFeature.PatchParts).</summary>
        internal static IEnumerable<Action> Watch(Harmony h, HarmonyMethod made)
        {
            foreach (string each in Makers)
            {
                string line = each;
                yield return () =>
                {
                    string[] words = line.Split(' ');
                    var state = AccessTools.Inner(typeof(Player), words[0]);
                    var maker = AccessTools.DeclaredMethod(state, words[1]);
                    _fields[maker] = AccessTools.Field(state, words[2]) ?? throw new MissingFieldException(words[0], words[2]);
                    if (words.Length > 3) _second[maker] = AccessTools.Field(state, words[3]) ?? throw new MissingFieldException(words[0], words[3]);
                    h.Patch(maker, postfix: made);
                };
            }
            // The phantom of this arcana is in no field.
            yield return () =>
            {
                _phantoms = AccessTools.DeclaredMethod(typeof(Player.UsePhantomRoguesBasic), "ExecuteAttack");
                h.Patch(_phantoms, postfix: made);
                h.Patch(AccessTools.DeclaredMethod(typeof(PhantomRogue), "Awake"), postfix: new HarmonyMethod(typeof(CastThings), nameof(PhantomMade)));
            };
        }

        private static readonly AccessTools.FieldRef<Player.MeleeAttackState, bool> MakesNone =
            AccessTools.FieldRefAccess<Player.MeleeAttackState, bool>("skipAtkObjSpawn");
        private static MethodBase? _phantoms;
        private static PhantomRogue? _phantom;

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        internal static void LetGoOfGone()
        {
            if (_phantom == null) _phantom = null; // Unity's null
        }

        private static void PhantomMade(PhantomRogue __instance)
        {
            if (Network.NetManager.IsConnected || Network.NetManager.IsHost) _phantom = __instance;
        }

        /// <summary>What this method has just made, null = nothing.</summary>
        internal static Component? MadeBy(MethodBase maker, Player.SkillState arcana)
        {
            if (maker == _phantoms)
            {
                var phantom = _phantom;
                _phantom = null;
                return phantom != null ? phantom : null;
            }
            // It keeps the one of the last swing if it makes none itself.
            if (maker.DeclaringType == typeof(Player.MeleeAttackState) && MakesNone((Player.MeleeAttackState)arcana)) return null;
            var thing = _fields[maker].GetValue(arcana) as Component;
            return thing != null ? thing : null; // Unity's null: gone since the last cast
        }

        /// <summary>The other one of a method that makes two, null = there is none.</summary>
        internal static Component? SecondMadeBy(MethodBase maker, Player.SkillState arcana)
        {
            var thing = _second.TryGetValue(maker, out var field) ? field.GetValue(arcana) as Component : null;
            return thing != null ? thing : null; // Unity's null
        }

        /// <summary>It goes, with the sound and the sparks that follow it. Those are of a pool and would go on for good.</summary>
        internal static void End(Component thing)
        {
            Quiet(thing);
            // The game destroys it only at the end of the frame, and one that was made in this frame would still begin before: the burst at the end of
            // Rising Dragon's signature lit up on both guests as the word of its refusal took it away (refused-sweep-fire 2026-12-28_11-27-35, 265.0 s).
            thing.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(thing.gameObject);
        }

        internal static void Quiet(Component thing)
        {
            QuietEnds.Of(thing);
            StopHeldBy(thing);
        }

        /// <summary>The sounds, sparks and circles of a pool that a thing, or a state (LeftLit), holds in its fields.</summary>
        internal static void StopHeldBy(object thing)
        {
            for (var type = thing.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType == typeof(CastingCircle))
                    {
                        if (field.GetValue(thing) is CastingCircle circle && circle != null) circle.Reset(true); // of a pool too
                    }
                    else if (field.FieldType == typeof(AudioSource)) Stop(field.GetValue(thing) as AudioSource);
                    else if (typeof(ParticleEffect).IsAssignableFrom(field.FieldType)) Stop(field.GetValue(thing) as ParticleEffect);
                    else if (field.FieldType == typeof(ParticleEffect[]) && field.GetValue(thing) is ParticleEffect[] all)
                        foreach (var one in all) Stop(one);
                }
        }

        private static void Stop(AudioSource? sound)
        {
            if (sound != null) sound.Stop();
        }

        private static void Stop(ParticleEffect? effect)
        {
            if (effect != null) effect.Stop();
        }
    }
}

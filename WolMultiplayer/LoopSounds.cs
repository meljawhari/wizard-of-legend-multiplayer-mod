using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // The game's sounds share 50 sources. A sound that goes on (an air spin, a tornado, a fire) remembers its source and is only
    // begun when that one is silent. But the source may have been given to another sound since, and for as long as that lasts
    // the new spin is not heard. With four wizards that is often, and on each screen at another time.
    // Many arcana ask their source themselves whether it still sounds (the table below). And when such an arcana was over it stopped whatever
    // its old source was playing by then. The water beams of a signature were silent on both guests' screens
    // (moments-random 2026-12-28_12-35-13, 196.6 s).
    // Without a session the sounds stay as the game has them, faults included.
    [ModFeature]
    internal static class LoopSounds
    {
        private static AccessTools.FieldRef<Dictionary<string, SoundManager.SoundClip>>? _clips;

        internal struct Keeper
        {
            public string Of, Method, Sound;
            public FieldInfo Source;
        }

        // Type, the field with its source, the sound, and the methods that ask that source or stop it.
        private static readonly string[][] Known =
        {
            new[] { "AquaBeam", "beamAudioSource", "AquaBeamLoop", "Update", "StopBeam" },
            new[] { "ChaosBeam", "beamAudio", "ChaosBeamLoop", "HandleAudio" },
            new[] { "ChaosCircle", "stormAudio", "ChaosStormLoop", "HandleAudio" },
            new[] { "ChaosPillar", "pillarAudio", "ChaosPillar", "HandleAudio" },
            new[] { "FireBeam", "beamAudio", "IgnitionOrbLoop", "HandleAudio" },
            new[] { "FirePillar", "audioSource", "FireWallLoop", "PlayAudio" },
            new[] { "FireWall", "audioSource", "FireWallLoop", "Update" },
            new[] { "MagSphere", "magAudio", "ElectricField", "Update" },
            new[] { "MagmaBomb", "burnAudio", "IgnitionOrbLoop", "HandleAudio" },
            new[] { "Tornado", "tornadoAudio", "TornadoLoop", "PlayAudio" },
            new[] { "EarthBoss", "earthLoopAudio", "EarthLoop", "PlayEarthLoop" },
            new[] { "FlameShield", "audioSource", "FireWallLoop", "HandleAudio" },
            new[] { "FireBoomerang", "spinAudio", "FireSpinLoop", "PlayAudio" },
            new[] { "IceChakram", "spinAudio", "BlizzardLoop", "PlayAudio" },
            new[] { "IgnitionOrb", "burnAudio", "IgnitionOrbLoop", "HandleAudio" },
            new[] { "PoisonArrow", "poisonEffectAudio", "PoisonEmit", "PlayAudio" },
            new[] { "PoisonBolasProjectile", "spinningAudioSource", "StandardSpin", "PlayAudio", "ResetProjectile" },
            new[] { "SwordStorm", "swordAudioSource", "SwordStorm", "Update", "ResetProjectile" },
            new[] { "Twister", "twistAudio", "TornadoLoop", "SetAudioStatus" },
            new[] { "AeroRing", "loopAudio", "TornadoLoop", "Reset" },
            new[] { "EarthDrill", "drillAudio", "Drill", "Start", "Reset" },
            new[] { "EarthWheel", "wheelAudio", "Drill", "Disable" },
            new[] { "ChurningEarth", "churningAudio", "ChurningEarth", "OnDestroy" },
            new[] { "MeteorStrike", "currentAudio", "MeteorLoop", "Explode" },
            new[] { "Laser+ShootState", "beamAudio", "ChaosBeamLoop", "Update" },
            new[] { "WindZoneEnemy+WindZoneRepositionState", "windAudio", "WindAmbience", "Update" },
            new[] { "AirBoss+AirBossVortexState", "loopAudio", "TornadoLoop", "ExecuteSkill", "StopVortexEffects" },
            new[] { "Player+UseWhirlwind", "spinAudio", "TornadoLoop", "SetAudioStatus" },
            new[] { "Player+UseFrostSurf", "iceSFX", "IceField", "CleanUpObjects" },
        };

        internal static readonly Dictionary<MethodBase, Keeper> Keepers = new Dictionary<MethodBase, Keeper>();

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            _clips = AccessTools.StaticFieldRefAccess<Dictionary<string, SoundManager.SoundClip>>(AccessTools.Field(typeof(SoundManager), "soundClipDict"));
            yield return () => h.Patch(AccessTools.Method(typeof(SoundManager), "PlayIfNotPlaying"), prefix: new HarmonyMethod(typeof(LoopSounds), nameof(OnlyItsOwn)));
            foreach (var keeper in FindKeepers())
            {
                var method = keeper.Key;
                // A static method has no instance to ask for.
                string asks = keeper.Value.Source.IsStatic ? nameof(AsksShared) : nameof(AsksOwn);
                yield return () => h.Patch(method, prefix: new HarmonyMethod(typeof(LoopSounds), asks));
            }
        }

        /// <summary>The table above as methods and fields of the game. Looked up once, by whoever asks first.</summary>
        internal static Dictionary<MethodBase, Keeper> FindKeepers()
        {
            if (Keepers.Count > 0) return Keepers;
            foreach (string[] one in Known)
            {
                var type = typeof(SoundManager).Assembly.GetType(one[0]) ?? throw new TypeLoadException(one[0]);
                var source = AccessTools.Field(type, one[1]) ?? throw new MissingFieldException(one[0], one[1]);
                for (int i = 3; i < one.Length; i++)
                {
                    var method = AccessTools.DeclaredMethod(type, one[i]) ?? throw new MissingMethodException(one[0], one[i]);
                    Keepers[method] = new Keeper { Of = one[0], Method = one[i], Sound = one[2], Source = source };
                }
            }
            return Keepers;
        }

        private static void AsksOwn(object __instance, MethodBase __originalMethod) => LetGo(__originalMethod, __instance);
        private static void AsksShared(MethodBase __originalMethod) => LetGo(__originalMethod, null);

        /// <summary>The source has been given to another sound: it is not this one's any more. Without a source the game takes a free one.</summary>
        internal static void LetGo(MethodBase asks, object? instance)
        {
            if (!Network.NetManager.SessionActive || !Keepers.TryGetValue(asks, out var keeper)) return;
            var source = keeper.Source.GetValue(instance) as AudioSource;
            if (source != null && _clips!().TryGetValue(keeper.Sound, out var its) && source.clip != its.audioClip) keeper.Source.SetValue(instance, null);
        }

        // Without a source the game takes a free one.
        private static void OnlyItsOwn(string audioID, ref AudioSource? givenAudio)
        {
            if (Network.NetManager.SessionActive && givenAudio != null && _clips!().TryGetValue(audioID, out var its) && givenAudio.clip != its.audioClip) givenAudio = null;
        }
    }
}

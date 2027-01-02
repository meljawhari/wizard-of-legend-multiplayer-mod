using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A super rogue and a super summoner heal themselves four times a second, each time with a number and a sound (Enemy.RegenState). A guest's
    // copy reckons at the start how often, by health that has already gone up with the host's, and was one short every time; and
    // the host's next state could end it before its first (enemies-super-1 2026-12-28_04-18-27, 123.8 s). Each heal is doubled by
    // chance too. So the number and the sound are the host's, as those of a wizard's heal: they come with HitNumbers. The copy heals nothing itself.
    [ModFeature]
    internal static class EnemyHeals
    {
        private const string Sound = "Heal";
        private const float Reach = 24f, Loudness = 1.15f; // the game's own

        /// <summary>An enemy is healing itself just now.</summary>
        internal static bool Running { get; private set; }

        private static bool _isCopy; // the sound comes right after the heal

#if DEBUG
        /// <summary>Guest, for last-moments: heals and sounds that a copy made by its own count.</summary>
        internal static int OwnOnGuest;

        private static void CountOwn()
        {
            if (NetManager.IsConnected && !NetManager.IsHost) OwnOnGuest++;
        }
#endif

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy.RegenState), nameof(Enemy.RegenState.Update)), transpiler: new HarmonyMethod(typeof(EnemyHeals), nameof(ByTheHost)));

        private static IEnumerable<CodeInstruction> ByTheHost(IEnumerable<CodeInstruction> code)
        {
            var heal = AccessTools.Method(typeof(Health), nameof(Health.RestoreHealth));
            var sound = AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudioWithDistance));
            int found = 0;
            foreach (var instruction in code)
            {
                string? own = instruction.Calls(heal) ? nameof(Heal) : instruction.Calls(sound) ? nameof(Play) : null;
                if (own != null)
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EnemyHeals), own);
                    found++;
                }
                yield return instruction;
            }
            if (found != 2) throw new System.InvalidOperationException($"RegenState.Update: {found} of 2 calls found");
        }

        private static void Heal(Health health, int amount, bool number, bool sound, bool fully, bool events)
        {
            _isCopy = health.entityScript != null && EnemyStateSync.PuppetOf(health.entityScript) != null;
            if (_isCopy) return;
#if DEBUG
            CountOwn();
#endif
            Running = true;
            try { health.RestoreHealth(amount, number, sound, fully, events); }
            finally { Running = false; }
        }

        private static AudioSource? Play(string name, Vector2? at, Transform with, float reach, float pitch, float loudness, bool always)
        {
            if (_isCopy) return null;
#if DEBUG
            CountOwn();
#endif
            return SoundManager.PlayAudioWithDistance(name, at, with, reach, pitch, loudness, always);
        }

        /// <summary>Guest: with the host's number.</summary>
        internal static void Heard(Entity enemy) =>
            SoundManager.PlayAudioWithDistance(Sound, (Vector2)enemy.transform.position, null, Reach, -1f, Loudness, false);
    }
}

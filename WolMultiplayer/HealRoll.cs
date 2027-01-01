using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // Health.RestoreHealth doubles a heal by chance. A healing orb and the shop's potion are given out by the host, and every
    // screen repeats the heal: there the host's roll counts, or the big number would be on one screen only.
    // What a relic heals is rolled on each screen, but shown and heard as the host rolled it (HitNumbers).
    [ModFeature]
    internal static class HealRoll
    {
        // The game asks whether the roll is below the chance.
        internal const float Doubled = -1f, Plain = 2f;

        private static readonly FieldInfo WasDoubled = AccessTools.Field(typeof(Health), "isCriticalHeal");

        private static float? _given; // for the next roll

#if DEBUG
        internal static float? TestRoll; // in place of chance
#endif

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Health), "RestoreHealth"), transpiler: new HarmonyMethod(typeof(HealRoll), nameof(UseRoll)));

        /// <summary>The heal as the host rolled it.</summary>
        internal static void Repeat(Health health, int amount, bool doubled)
        {
            _given = doubled ? Doubled : Plain;
            try { health.RestoreHealth(amount); }
            finally { _given = null; }
        }

        /// <summary>Whether the last heal was doubled here.</summary>
        internal static bool LastWasDoubled(Health health) => (bool)WasDoubled.GetValue(health);

        /// <summary>One bit for each slot whose last heal was doubled.</summary>
        internal static byte LastDoubled()
        {
            int slots = 0;
            foreach (Player wizard in GameController.activePlayers)
                if (wizard != null && wizard.health != null && LastWasDoubled(wizard.health)) slots |= 1 << wizard.playerID;
            return (byte)slots;
        }

        private static IEnumerable<CodeInstruction> UseRoll(IEnumerable<CodeInstruction> code)
        {
            var value = AccessTools.PropertyGetter(typeof(Random), "value");
            foreach (var instruction in code)
            {
                if (instruction.Calls(value)) instruction.operand = AccessTools.Method(typeof(HealRoll), nameof(Roll));
                yield return instruction;
            }
        }

        // Only once: a relic may heal again because of this heal.
        private static float Roll()
        {
            float? given = _given;
            _given = null;
#if DEBUG
            given ??= TestRoll;
#endif
            return given ?? Random.value;
        }
    }
}

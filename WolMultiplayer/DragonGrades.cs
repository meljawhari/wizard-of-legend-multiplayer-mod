using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Dragon Grade takes in, as it is cast, the other dragons that its wizard has: it remembers them, and the wizard loses those arcana. The others heard of the
    // loss before the cast, and their copies found nothing to take in. So the Dragon Grade of a friend sent only its first dragon for the rest of the run, and that of a guest struck
    // only with that one, since the host's copy deals the damage (steps-cut-2 2026-12-29_15-37-25, both steps of Dragon Grade).
    // What it has taken in goes with the loadout now (PlayerConfig), and to whoever comes back with the run (RunState). Only ever more: a new wizard has a new arcana.
    internal static class DragonGrades
    {
        private static readonly System.Func<Player.UseDragonGrade, bool>[] Has =
        {
            grade => grade.fireUnlocked, grade => grade.airUnlocked, grade => grade.earthUnlocked, grade => grade.thunderUnlocked, grade => grade.waterUnlocked
        };

        private static Player.UseDragonGrade? Of(Player wizard) =>
            wizard.skillsDict != null && wizard.skillsDict.TryGetValue("UseDragonGrade", out var arcana) ? arcana as Player.UseDragonGrade : null;

        internal static byte TakenBy(Player wizard)
        {
            int all = 0;
            if (Of(wizard) is Player.UseDragonGrade grade)
                for (int i = 0; i < Has.Length; i++)
                    if (Has[i](grade)) all |= 1 << i;
            return (byte)all;
        }

        internal static bool HasThem(Player wizard, byte dragons) => (dragons & ~TakenBy(wizard)) == 0 || Of(wizard) == null;

        internal static void Give(Player wizard, byte dragons)
        {
            if (!(Of(wizard) is Player.UseDragonGrade grade)) return;
            grade.fireUnlocked |= (dragons & 1) != 0;
            grade.airUnlocked |= (dragons & 1 << 1) != 0;
            grade.earthUnlocked |= (dragons & 1 << 2) != 0;
            grade.thunderUnlocked |= (dragons & 1 << 3) != 0;
            grade.waterUnlocked |= (dragons & 1 << 4) != 0;
        }
    }
}

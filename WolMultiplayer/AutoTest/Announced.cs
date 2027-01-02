#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The big texts across the screen, as they are really shown: read behind the mod's own correction.
    internal static class Announced
    {
        internal static readonly List<string> Texts = new List<string>();

        internal static void Apply()
        {
            Texts.Clear();
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(StageTitleUI), nameof(StageTitleUI.Announce)),
                postfix: new HarmonyMethod(typeof(Announced), nameof(Postfix)) { priority = Priority.Last });
        }

        private static void Postfix(string announceText, bool __runOriginal)
        {
            if (__runOriginal) Texts.Add(announceText);
        }

        /// <summary>How often a draw was announced since the scenario began.</summary>
        internal static int Draws => Texts.FindAll(text => text == TextManager.GetUIText("pvp-double")).Count;

        // Null when the last winner of a match was announced by the right name.
        internal static string? WrongWinner(int slot)
        {
            string won = " " + TextManager.GetUIText("pvp-winner"), wanted = PlayerNames.Of(slot) + won;
            string shown = Texts.FindLast(text => text.EndsWith(won)) ?? "nobody";
            return shown == wanted ? null : $"announced '{shown}', expected '{wanted}'";
        }
    }
}
#endif

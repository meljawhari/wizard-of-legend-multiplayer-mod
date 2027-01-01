#if DEBUG
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // Reports to the coverage checklist (tools/Catalog) in which modes of the game a run was, "mode.<id>", and which
    // of the game's options were not at their default, "option.<field>". The checklist counts what the host and a guest
    // both report in a run that passed. The names are those of the game's own code.
    internal static class ModeWatch
    {
        private const float LookEverySec = 1f;
        private static readonly FieldInfo RunMods = AccessTools.Field(typeof(RunModifier), "runMods");
        private static readonly FieldInfo Modifier = AccessTools.Field(typeof(RunModifier), "instance");
        private static readonly GameSettings Defaults = new GameSettings();
        private static float _next;

        internal static void Tick(float now)
        {
            if (now < _next) return;
            _next = now + LookEverySec;
            if (GameDataManager.gameSettings != null)
                foreach (FieldInfo option in typeof(GameSettings).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (option.FieldType.IsValueType && !Equals(option.GetValue(GameDataManager.gameSettings), option.GetValue(Defaults)))
                        CoverageProbe.Hit("option." + option.Name);

            if (LoadingScreen.loading) return;
            if (GameController.pvpOn)
            {
                CoverageProbe.Hit($"mode.PvpController+PvPMode.{PvpController.PvPMode.Round}");
                return;
            }
            if (GameController.tierCount + GameController.stageCount == 0) return; // no run
            // As RunHistoryEntry.Save tells them apart.
            GameMode mode = Level.isBossRushMode ? GameMode.Speed : GameController.loopCount > 0 ? GameMode.Endless : GameMode.Standard;
            CoverageProbe.Hit("mode.GameMode." + mode);
            if (Modifier.GetValue(null) is RunModifier modifier && RunMods.GetValue(modifier) is IDictionary mods)
                foreach (object mod in mods.Values) CoverageProbe.Hit("mode." + mod.GetType().Name);
        }
    }
}
#endif

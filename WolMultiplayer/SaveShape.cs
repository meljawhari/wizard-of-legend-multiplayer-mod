using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WolMultiplayer
{
    // The game's own save file has a loadout for each of its two players. With this mod it has room for four in memory, also without a
    // session: a new save is made by the game's highest number of players, which the mod raises, and a session widens the one that was read.
    // The file keeps the game's shape, whenever it is written, so that nothing of the mod stays in it when the mod is removed. The
    // entries behind the second are never anybody's: a session only writes the own loadout, which is entry 0 (SessionLoadout).
    [HarmonyPatch]
    internal static class SaveShape
    {
        internal const int GamePlayers = 2;


        // SaveToFile is generic and cannot be patched itself. These are all that write a GameData with it (PatchCheck looks for more).
        private static readonly string[] Writers = { nameof(GameDataManager.Save), nameof(GameDataManager.LoadChaosData), nameof(GameDataManager.ResetAllData) };

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            foreach (string writer in Writers)
                yield return AccessTools.Method(typeof(GameDataManager), writer) ?? throw new MissingMethodException("GameDataManager", writer);
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> InTheGamesShape(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            int found = 0;
            foreach (var instruction in code)
            {
                if (instruction.opcode == OpCodes.Call && WritesGameData(instruction.operand as MethodInfo))
                {
                    instruction.operand = AccessTools.Method(typeof(SaveShape), nameof(Write));
                    found++;
                }
                yield return instruction;
            }
            if (found == 0) throw new InvalidOperationException($"{original.Name} does not write the save");
        }

        private static bool WritesGameData(MethodInfo? called) =>
            called != null && called.Name == "SaveToFile" && called.IsGenericMethod && called.GetGenericArguments()[0] == typeof(GameData);

        private static void Write(GameData data, string file)
        {
            var inMemory = data?.playerData;
            if (inMemory == null || inMemory.Length <= GamePlayers) { GameDataManager.SaveToFile(data!, file); return; }
            data!.playerData = SlotEntries.First(inMemory, GamePlayers);
            try { GameDataManager.SaveToFile(data, file); }
            finally { data.playerData = inMemory; }
        }
    }
}

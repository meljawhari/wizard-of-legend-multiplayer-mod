using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The save file keeps the game's own shape, so that nothing of the mod stays in it (SaveShape.cs). The game writes it with a generic method, which cannot
    // be patched, so SaveShape names the methods that call it. One more, in another version of the game, would write four loadouts again.
    internal static class Saving
    {
        internal static List<string> Faults(Assembly mod, string managed)
        {
            var named = (string[])mod.GetType("WolMultiplayer.SaveShape", true).GetField("Writers", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var writers = game.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(WritesTheSave)).ToList();
                var faults = writers.Where(m => m.DeclaringType.Name != "GameDataManager" || !named.Contains(m.Name))
                    .Select(m => $"{m.DeclaringType.FullName}.{m.Name} writes the save too: add it to SaveShape.Writers").ToList();
                faults.AddRange(named.Where(name => !writers.Exists(m => m.Name == name)).Select(name => $"SaveShape.Writers: GameDataManager.{name} does not write the save"));
                Console.WriteLine($"{writers.Count} methods of the game write the save, all in the game's shape: {(faults.Count == 0 ? "yes" : "no")}");
                return faults;
            }
        }

        private static bool WritesTheSave(Instruction line) =>
            line.Operand is GenericInstanceMethod called && called.Name == "SaveToFile" && called.GenericArguments[0].FullName is string what && (what == "GameData" || what.StartsWith("!", StringComparison.Ordinal));
    }
}

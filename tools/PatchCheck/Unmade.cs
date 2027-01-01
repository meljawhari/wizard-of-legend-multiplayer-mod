using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The game has classes for arcana that it never makes, so no wizard can hold them. A scenario that names one can only fail: cast-back-rocks
    // asked for UseRockBarrage, waited in the queue for a run, and would have cast nothing. The same with relics: rebound gave a wizard ProjectileExplosionOnWall,
    // which LootManager does not know, and Inventory.AddItem says no without a word (2026-12-29_07-22-31). Read from the game's code.
    internal static class Unmade
    {
        internal static List<string> Faults(string dll, string managed)
        {
            var ids = new Dictionary<string, string>(); // class, name of the arcana
            var relics = new Dictionary<string, string>(); // the same for relics
            var texts = new HashSet<string>(); // of the game's code: the name of a relic can be the beginning of an arcana's too (WindSlash)
            var made = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    foreach (var step in method.Body.Instructions)
                    {
                        if (step.OpCode == OpCodes.Ldstr) texts.Add((string)step.Operand);
                        if (step.OpCode == OpCodes.Newobj) made.Add(((MethodReference)step.Operand).DeclaringType.FullName);
                        else if (step.OpCode == OpCodes.Stsfld && step.Operand is FieldReference field && field.Name == "staticID" && step.Previous?.Operand is string id
                            && (type.DeclaringType?.Name == "Player" || type.BaseType?.FullName == "Item")) (type.BaseType?.FullName == "Item" ? relics : ids)[type.FullName] = id;
                    }
            var unmade = new HashSet<string>(ids.Where(one => !made.Contains(one.Key)).Select(one => one.Value));
            unmade.ExceptWith(ids.Where(one => made.Contains(one.Key)).Select(one => one.Value));

            var unmadeRelics = relics.Where(one => !made.Contains(one.Key)).ToDictionary(one => one.Key, one => one.Value);
            var faults = new List<string>();
            if (relics.Count < 100 || !unmadeRelics.ContainsKey("ProjectileExplosionOnWall")) faults.Add("the relics that the game never makes were not found: tools/PatchCheck/Unmade.cs looks for the wrong thing");
            if (ids.Count < 100 || !unmade.Contains("UseRockBarrage")) faults.Add("the arcana that the game never makes were not found: tools/PatchCheck/Unmade.cs looks for the wrong thing");
            int looked = 0;
            var mod = Opened.Of(dll);
            foreach (var type in mod.GetTypes().Where(t => t.FullName.StartsWith("WolMultiplayer.AutoTest.")))
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.OpCode == OpCodes.Ldstr)
                        {
                            looked++;
                            if (unmadeRelics.ContainsValue((string)step.Operand) && texts.Count(text => text.StartsWith((string)step.Operand, System.StringComparison.Ordinal)) == 1) faults.Add($"{type.Name}.{method.Name} names {step.Operand}: the game never makes that relic, so no wizard can have it");
                            if (unmade.Contains((string)step.Operand)) faults.Add($"{type.Name}.{method.Name} names {step.Operand}: the game never makes that arcana, so no wizard can cast it");
                        }
                        else if (step.OpCode == OpCodes.Ldsfld && step.Operand is FieldReference named && named.Name == "staticID" && unmadeRelics.ContainsKey(named.DeclaringType.FullName))
                            faults.Add($"{type.Name}.{method.Name} names {named.DeclaringType.Name}: the game never makes that relic, so no wizard can have it");
            System.Console.WriteLine($"{unmade.Count} arcana and {unmadeRelics.Count} relics ({string.Join(", ", unmadeRelics.Values.ToArray())}) that the game never makes; none may stand in the {looked} texts of the scenarios");
            return faults;
        }
    }
}

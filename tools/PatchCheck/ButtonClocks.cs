using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Whether a swing was charged, or a second press came in time, each screen found out by its own clock: a guest's ice swords burst on its own screen and never on the host's
    // (playthrough-earth 2026-12-29_20-50-34, 857.9 s), and a Shock Nova struck once more on one of them. A choice of a player needs a button. So each method of a wizard, its
    // ghost, its arcana and its relics that looks at one, and each arcana that is held, has its line in coverage/button-clocks.tsv: how the screens agree.
    // Not found: whether what a line says is true; and a choice without a button (by the place of a wizard, or by dice: nearest.tsv, dice.tsv).
    internal static class ButtonClocks
    {
        private const string List = "coverage/button-clocks.tsv"; // method or type, kind, where or why
        private static readonly string[] Kinds = { "told", "nothing", "unused" };
        // They open, close or choose something, and none of it is a blow. Which of them act behind the own menu: Pressing.cs.
        private static readonly string[] NoArcana = { "Rewired", "UI", "Menu", "Window", "Dialog", "Npc", "NPC", "Merchant", "Item", "Loader", "GameController", "InputController", "InputMapHelper", "ChaosInputDevice", "MiniBossActivationCircle", "EventHandler", "HUD" };

        internal static List<string> Faults(string managed)
        {
            if (FindsFaults(managed) is string blind) return new List<string> { "PatchCheck does not notice " + blind }; // here and not in Check.cs: there two packages at once change the same line
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var types = game.GetTypes().ToList();
                var found = Found(types);
                // What only a relic makes that nobody can get is made by nobody.
                var relics = new HashSet<string>(types.Where(type => type.BaseType != null && type.BaseType.FullName == "Item").Select(type => type.FullName));
                relics.ExceptWith(types.SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                    .Where(step => step.OpCode.Code == Code.Newobj).Select(step => ((MethodReference)step.Operand).DeclaringType.FullName));
                var made = new HashSet<string>(types.Where(type => !relics.Contains(type.FullName)).SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions
                    .Select(step => step.Operand).OfType<MethodReference>().SelectMany(called => Creates(called)
                    .Where(name => name != method.DeclaringType.FullName))));
                Console.WriteLine($"{found.Count} looks of the game at a button, or arcana that are held: each says how the screens agree");
                return Compare(found, rows, name => IsMade(name, types, made), File.Exists);
            }
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, Func<string, bool> isMade, Func<string, bool> exists)
        {
            var faults = found.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one)
                .Select(one => $"{one} lets a player choose by a button, and {List} does not say how the screens agree on it").ToList();
            foreach (var row in rows)
            {
                string name = $"{List}: {row[0]}";
                if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 15) faults.Add($"{name} needs three columns: what, told, nothing or unused, and where or why");
                else if (!found.Contains(row[0])) faults.Add($"{name} is gone from the game's code or looks at no button: take the line out");
                else if (row[1] == "told" && !exists("WolMultiplayer/" + row[2].Split(new[] { ".cs" }, 2, StringSplitOptions.None)[0] + ".cs")) faults.Add($"{name} is told, so its reason begins with the file of the mod that does it");
                else if (row[1] == "unused" && isMade(row[0])) faults.Add($"{name} is no longer unused: the game creates it");
            }
            return faults;
        }

        internal static string? FindsFaults(string managed)
        {
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var found = Found(game.GetTypes().ToList());
                if (!found.Contains("Player+NegMeleeState::HandleHoldButton") || !found.Contains("Player+UseFrostBlock")) return "a swing that charges, or an arcana that is held";
            }
            var row = new List<string[]> { new[] { "A::B", "told", "Nowhere.cs: says nothing true" } };
            return Compare(new[] { "A::B", "A::C" }, row, _ => false, _ => false).Count == 2 ? null : "a choice by the own clock that nobody tells";
        }

        private static HashSet<string> Found(List<TypeDefinition> types)
        {
            var found = new HashSet<string>();
            foreach (var type in types)
            {
                string name = type.FullName.Replace('/', '+');
                if (NoArcana.Any(name.Contains)) continue;
                var asks = type.Methods.Where(method => method.HasBody && method.Body.Instructions.Any(step => step.Operand is MethodReference called
                    && called.DeclaringType.Name == "ChaosInputDevice" && called.Name.StartsWith("GetButton", StringComparison.Ordinal))).ToList();
                foreach (var method in asks) found.Add(name + "::" + method.Name);
                bool isHeld = type.Methods.Any(method => method.IsConstructor && method.HasBody && method.Body.Instructions.Any(step => step.OpCode.Code == Code.Stfld
                    && ((FieldReference)step.Operand).Name == "isHoldSkill" && step.Previous.OpCode.Code == Code.Ldc_I4_1));
                if (isHeld && asks.Count == 0) found.Add(name);
            }
            return found;
        }

        // new X(...), and AddComponent<X>() or whatever else names it as its type argument.
        private static IEnumerable<string> Creates(MethodReference called)
        {
            if (called.Name == ".ctor") yield return called.DeclaringType.FullName;
            if (called is GenericInstanceMethod generic) foreach (var one in generic.GenericArguments) yield return one.FullName;
        }

        // The arcana around a method: Player+X+<Y>c__Iterator0::MoveNext is of Player/X. Or one that is made of it.
        private static bool IsMade(string row, List<TypeDefinition> types, HashSet<string> made)
        {
            string name = row.Split(new[] { "::" }, StringSplitOptions.None)[0].Replace('+', '/');
            int inner = name.IndexOf("/<", StringComparison.Ordinal);
            if (inner >= 0) name = name.Substring(0, inner);
            return made.Contains(name) || types.Any(type => type.BaseType != null && type.BaseType.FullName == name && made.Contains(type.FullName));
        }
    }
}

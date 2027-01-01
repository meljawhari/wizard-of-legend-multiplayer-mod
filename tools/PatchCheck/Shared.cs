using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Relics that act on something the wizards share (shops, purse, drops, floor) each say in coverage/shared.tsv which step has two
    // wizards at it, one with the relic, and which has two wizards who carry it. Two faults came from relics that a shop looked at for only
    // one buyer. "none:" says why it cannot matter, "open:" what is missing; those are counted in every run.
    internal static class Shared
    {
        private const string List = "coverage/shared.tsv";
        private static readonly HashSet<string> Things = new HashSet<string> { "StoreItem", "ItemStoreItem", "SkillStoreItem", "HealStoreItem", "Wallet", "LootManager", "GameController" };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var scenarios = Directory.GetFiles("WolMultiplayer/AutoTest", "*.cs").Select(File.ReadAllText).ToArray();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var found = Found(game);
                var faults = Compare(found.Keys, rows, name => scenarios.Any(text => text.Contains($"[Scenario(\"{name}\"")));
                Console.WriteLine($"{found.Count} relics act on something shared; {rows.Sum(row => row.Skip(2).Count(cell => cell.StartsWith("open: ")))} steps with two wizards are still open");
                return faults;
            }
        }

        internal static List<string> Compare(ICollection<string> found, IList<string[]> rows, Func<string, bool> scenario)
        {
            var faults = found.Where(relic => rows.All(row => row[0] != relic)).OrderBy(relic => relic)
                .Select(relic => $"{relic} acts on something shared and is not in {List}: name the steps with two wizards, or why it cannot matter").ToList();
            foreach (var row in rows)
                if (!found.Contains(row[0])) faults.Add($"{List}: {row[0]} acts on nothing shared (any more)");
                else if (rows.Count(one => one[0] == row[0]) > 1) faults.Add($"{List}: {row[0]} is there twice");
                else if (row.Length != 4 || !Says(row[2], scenario) || !Says(row[3], scenario))
                    faults.Add($"{List}: {row[0]} needs, for two that press and for two that carry it, a scenario/step that is there, none: why, or open: what");
            return faults;
        }

        private static bool Says(string cell, Func<string, bool> scenario) =>
            cell.StartsWith("none: ") || cell.StartsWith("open: ") ? cell.Length >= 16 : cell.IndexOf('/') > 0 && scenario(cell.Substring(0, cell.IndexOf('/')));

        // What every wizard's copy of a relic adds to: a list of handlers or a number that all of them change.
        private static bool Stacks(string field) => field.EndsWith("EventHandlers") || field.EndsWith("Modifier") || field.EndsWith("Stat");

        private static Dictionary<string, HashSet<string>> Found(ModuleDefinition game)
        {
            var bases = game.GetTypes().ToDictionary(type => type.FullName, type => type.BaseType?.FullName);
            bool IsItem(string name) => name == "Item" || bases.TryGetValue(name, out var up) && up != null && IsItem(up);
            var found = new Dictionary<string, HashSet<string>>();
            foreach (var type in game.GetTypes())
            {
                var top = type;
                while (top.DeclaringType != null) top = top.DeclaringType;
                if (!IsItem(top.FullName)) continue;
                foreach (var step in type.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions))
                {
                    string? what = step.Operand is MethodReference called && called.DeclaringType.Name == "LootManager" && called.Name.StartsWith("Drop")
                            ? "LootManager." + called.Name
                        : step.Operand is FieldReference field && Things.Contains(field.DeclaringType.Name) && Stacks(field.Name)
                            ? field.DeclaringType.Name + "." + field.Name
                        : null;
                    if (what == null) continue;
                    if (!found.TryGetValue(top.Name, out var list)) found[top.Name] = list = new HashSet<string>();
                    list.Add(what);
                }
            }
            return found;
        }
    }
}

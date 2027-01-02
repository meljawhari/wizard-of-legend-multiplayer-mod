using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Two kinds of the same fault: something that a guest has otherwise than the host, and that nothing puts right.
    // Relics: every screen counts for itself what a relic collects. The first list, made by hand, lacked NoPlatinumDamageUp and GoldOnKillStreak. So every relic of the game that changes
    // something of its own while it is worn is in RelicMemory, or in coverage/relic-counts.tsv with the reason why it cannot stay wrong.
    // Messages: every one has a row in coverage/told.tsv that says what puts a guest right again. The purse was told only when the host's changed.
    internal static class Collecting
    {
        private const string List = "coverage/relic-counts.tsv", Told = "coverage/told.tsv";
        private static readonly string[] Kinds = { "derived", "look", "short", "host", "own", "told" };
        private static readonly string[] Ways = { "stream", "again", "led", "owner", "event", "session" };
        private static readonly string[] OnAndOff = { ".ctor", ".cctor", "Activate", "Deactivate" };

        internal static List<string> Faults(string dll, string managed)
        {
            var faults = new List<string>();
            var relics = Rows(List, Kinds, faults);
            var messages = Rows(Told, Ways, faults);
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var remembered = (mod.GetType("WolMultiplayer.RelicMemory")?.Methods.FirstOrDefault(m => m.Name == ".cctor") ?? throw new MissingMethodException("RelicMemory", ".cctor"))
                    .Body.Instructions.Where(step => step.OpCode == OpCodes.Ldtoken).Select(step => step.Operand).OfType<TypeReference>().Select(type => type.Name).ToList();
                // By the class in which it changes: a row for that one answers for all relics made from it.
                var changing = Relics.OfTheGame(game).SelectMany(relic => remembered.Contains(relic.Name) ? new[] { relic.Name } : Changes(relic)).Distinct().ToList();
                if (changing.Count < 40 || !changing.Contains("PaperDefense") || !changing.Contains("HalfGlass") || !changing.Contains("DamageUpWithKills"))
                    faults.Add($"{changing.Count} relics that collect something found: tools/PatchCheck/Collecting.cs looks for the wrong thing");
                faults.AddRange(changing.Where(name => !remembered.Contains(name) && !relics.ContainsKey(name) && name != "ArcanaBalancer")
                    .Select(name => $"{name} changes something of its own while it is worn: RelicMemory, or a row in {List} with the reason why no guest stays wrong"));
                faults.AddRange(relics.Keys.Where(name => !changing.Contains(name) || remembered.Contains(name)).Select(name => $"{List}: {name} is in RelicMemory, or collects nothing: take its row out"));

                var types = (mod.GetType("WolMultiplayer.Network.MsgType") ?? throw new TypeLoadException("MsgType")).Fields.Where(f => f.IsLiteral).Select(f => f.Name).ToList();
                if (types.Count < 50) faults.Add($"{types.Count} messages found: tools/PatchCheck/Collecting.cs looks for the wrong thing");
                faults.AddRange(types.Where(name => !messages.ContainsKey(name)).Select(name => $"message {name}: a row in {Told}, what puts a guest right again whose own copy went another way?"));
                bool tests = Builds.IsForTests(mod);
                foreach (var row in messages)
                {
                    bool isThere = types.Contains(row.Key);
                    string fault = Builds.OfPlayers(row.Value, tests, isThere) ?? (isThere ? "" : "is no message of the mod");
                    if (fault != "") faults.Add($"{Told}: {row.Key} {fault}");
                }
                Console.WriteLine($"{changing.Count} relics change something of their own while they are worn, {relics.Count} of them with a reason in {List}; {types.Count} messages, each with its answer in {Told}");
            }
            return faults;
        }

        /// <summary>The classes, its own or one it is made from, that write something in a method that is not only for putting on and taking off: a number, a mark, a text, a list, or the worth of one of its changes.</summary>
        internal static IEnumerable<string> Changes(TypeDefinition relic)
        {
            for (var type = relic; type != null && type.Name != "Item"; type = type.BaseType as TypeDefinition)
                foreach (var method in type.Methods.Where(m => m.HasBody && !OnAndOff.Contains(m.Name) && !m.Name.StartsWith("get_", StringComparison.Ordinal)))
                    foreach (var step in method.Body.Instructions)
                    {
                        if ((step.OpCode == OpCodes.Stfld || step.OpCode == OpCodes.Stsfld) && step.Operand is FieldReference field)
                        {
                            if (field.Name == "modValue") yield return type.Name;
                            else if (field.DeclaringType.Name == type.Name && field.Name != "itemHeld" && field.Name != "parentID" && IsPlain(field.FieldType)) yield return type.Name;
                        }
                        else if (step.OpCode == OpCodes.Callvirt && step.Operand is MethodReference call && (call.Name == "set_Item" || call.Name == "Add") && call.DeclaringType.Namespace == "System.Collections.Generic") yield return type.Name;
                    }
        }

        private static bool IsPlain(TypeReference type) => type.Name == "Int32" || type.Name == "Single" || type.Name == "Boolean" || type.Name == "String";

        /// <summary>Name and reason.</summary>
        internal static Dictionary<string, string> Rows(string list, string[] kinds, List<string> faults)
        {
            var reasons = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(list).Where(line => line != "" && line[0] != '#'))
            {
                string[] row = line.Split('\t');
                if (row.Length != 3 || !kinds.Contains(row[1]) || row[2].Trim() == "") faults.Add($"{list}: {row[0]} needs one of {string.Join(", ", kinds)}, and a reason");
                if (reasons.ContainsKey(row[0])) faults.Add($"{list}: {row[0]} is there twice");
                else reasons[row[0]] = row[row.Length - 1];
            }
            return reasons;
        }
    }
}

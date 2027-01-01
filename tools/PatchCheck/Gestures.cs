using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A sign over somebody (a shopkeeper's laugh, a no, a question mark) is shown by the game where the thing happens, and much of that happens on one screen only. The laugh at a purchase was
    // told with something else, the empty shelf, and was missing whenever the shelf was filled again at once. So every method of the game that shows one has a row in coverage/gestures.tsv
    // that says what shows it on the other screens.
    internal static class Gestures
    {
        private const string List = "coverage/gestures.tsv"; // class.method, how the other screens show it
        private static readonly string[] Shows = { "Npc.PlayEmote", "Npc.PlayDefaultEmote", "EmoteEmitter.Emit" };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            return Compare(Showing(game), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList());
        }

        // A coroutine goes by the name of the method that starts it.
        private static List<string> Showing(ModuleDefinition game) => game.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody
                && method.Body.Instructions.Any(step => (step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt) && step.Operand is MethodReference called
                    && Shows.Contains(called.DeclaringType.Name + "." + called.Name)))
            .Select(NameOf).Where(name => !Shows.Contains(name)).Distinct().ToList();

        private static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            int end = type.Name.IndexOf('>');
            if (type.Name[0] == '<' && end > 0) return type.DeclaringType.Name + "." + type.Name.Substring(1, end - 1);
            return (type.DeclaringType == null ? "" : type.DeclaringType.Name + "/") + type.Name + "." + method.Name;
        }

        internal static List<string> Compare(List<string> showing, List<string[]> rows)
        {
            if (showing.Count == 0) return new List<string> { "the game shows no sign over anybody: tools/PatchCheck/Gestures.cs looks for the wrong thing" };
            var faults = showing.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} shows a sign over somebody: say in {List} what shows it on the other screens").ToList();
            faults.AddRange(rows.Where(row => !showing.Contains(row[0])).Select(row => $"{List}: {row[0]} shows no sign"));
            faults.AddRange(rows.Where(row => row.Length != 2 || row[1].Trim().Length < 10).Select(row => $"{List}: {row[0]} needs an answer"));
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var showing = new List<string> { "Shop.Buy" };
            var row = new[] { "Shop.Buy", "told with the purchase" };
            if (Compare(showing, new List<string[]> { row }).Count != 0) return "that a row is enough for a sign";
            if (Compare(showing, new List<string[]>()).Count != 1) return "a sign over somebody that nobody has looked at";
            if (Compare(showing, new List<string[]> { new[] { "Shop.Buy", "" } }).Count != 1) return "a sign without an answer";
            return Compare(showing, new List<string[]> { row, new[] { "Shop.Gone", "it is no longer there" } }).Count == 1 ? null : "a row for a method that shows no sign";
        }
    }
}

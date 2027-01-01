using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // coverage/relics.txt is every relic that the game's list of loot makes. RelicSweepTests wants a moment for each of them, so a relic that is missing
    // here would be tried in relics-* without anybody asking whether it did anything.
    internal static class Relics
    {
        private const string List = "coverage/relics.txt";

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            return Compare(OfTheGame(game).Select(NameOf).ToList(), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').ToList());
        }

        internal static List<string> Compare(ICollection<string> game, ICollection<string> listed) =>
            (game.Count == 0 ? new[] { List + ": no relic was found in the game's list of loot" } : new string[0])
            .Concat(game.Except(listed).Select(relic => $"{List}: {relic} is missing; it also needs its moment in RelicSweepPlan"))
            .Concat(listed.Except(game).Select(relic => $"{List}: the game has no relic {relic}")).ToList();

        // What LootManager makes at the start, by the name that each class gives itself.
        internal static List<TypeDefinition> OfTheGame(ModuleDefinition game) =>
            game.GetType("LootManager").Methods.Single(method => method.Name == ".cctor").Body.Instructions
                .Where(step => step.OpCode == OpCodes.Newobj).Select(step => ((MethodReference)step.Operand).DeclaringType.Resolve())
                .Where(type => type != null && IsRelic(type)).Distinct().ToList();

        internal static IEnumerable<TypeDefinition> WithNested(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(WithNested));

        private static bool IsRelic(TypeDefinition type)
        {
            for (var above = type.BaseType; above != null; above = above.Resolve()?.BaseType)
                if (above.FullName == "Item") return true;
            return false;
        }

        internal static string NameOf(TypeDefinition type)
        {
            var start = type.Methods.FirstOrDefault(method => method.Name == ".cctor");
            var store = start?.Body.Instructions.FirstOrDefault(step => step.OpCode == OpCodes.Stsfld && ((FieldReference)step.Operand).Name == "staticID");
            return store?.Previous.Operand as string ?? type.Name;
        }
    }
}

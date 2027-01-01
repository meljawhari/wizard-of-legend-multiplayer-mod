using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A thing that is thrown and stops at what is in its way comes down elsewhere on each screen, unless ThrowLanding tells the guests where. It knows a thing by its number, and that comes
    // from a line in AttackDice.Table. Lines were made for what a run had shown; a flame lancer's ball was found by a guard in the game, which then failed every test with such an enemy
    // (THROWLINES). So every method of the game that throws something has its line there, or a row in coverage/throws.tsv with the reason.
    // Whether a thing stops short is in its prefab, which this does not read: handoff/tools/assets shows it, and the row says so.
    internal static class Throwing
    {
        private const string List = "coverage/throws.tsv";
        private static readonly string[] Kinds = { "free", "leap", "told", "numbered" };
        private static readonly string[] Starts = { "ThrowToTargetVector", "InitThrow" }, Settings = { "targetPosition", "useLineCastPosition" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var faults = new List<string>();
            var rows = Collecting.Rows(List, Kinds, faults);
            var table = (string[])(mod.GetType("WolMultiplayer.AttackDice", true).GetField("Table", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("AttackDice", "Table")).GetValue(null);
            var numbered = new HashSet<string>(table.SelectMany(line => line.Substring(line.IndexOf(':') + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(method => line.Substring(0, line.IndexOf(':')).Replace('/', '+') + "::" + method)));
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var throwers = game.Types.SelectMany(Relics.WithNested).SelectMany(type => type.Methods).Where(m => m.HasBody && !IsOwn(m) && m.Body.Instructions.Any(Throws))
                    .Select(m => m.DeclaringType.FullName.Replace('/', '+') + "::" + m.Name).Distinct().ToList();
                if (throwers.Count < 50 || !throwers.Contains("Player+UseThunderAnchor::ExecuteSkill")) faults.Add($"{throwers.Count} methods that throw found: tools/PatchCheck/Throwing.cs looks for the wrong thing");
                faults.AddRange(throwers.Where(name => !numbered.Contains(name) && !rows.ContainsKey(name))
                    .Select(name => $"{name} throws something: a line in AttackDice.Table, so that ThrowLanding can tell where it comes down, or a row in {List} with the reason"));
                faults.AddRange(rows.Keys.Where(name => !throwers.Contains(name)).Select(name => $"{List}: {name} throws nothing: take its row out"));
                faults.AddRange(rows.Keys.Where(numbered.Contains).Select(name => $"{List}: {name} is in AttackDice.Table: take its row out"));
                Console.WriteLine($"{throwers.Count} methods throw something: {throwers.Count(numbered.Contains)} with a number, {rows.Count} with a reason in {List}");
            }
            return faults;
        }

        // The throw itself: a class of things that are thrown, in the methods by which it is thrown.
        private static bool IsOwn(MethodDefinition method) => method.DeclaringType.Name == "ThrownItem" || Starts.Contains(method.Name) && IsThrown(method.DeclaringType);

        private static bool Throws(Instruction step) =>
            step.Operand is MethodReference called && Starts.Contains(called.Name) && IsThrown(called.DeclaringType as TypeDefinition)
            || step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && Settings.Contains(field.Name) && field.DeclaringType.Name == "ThrownItem";

        private static bool IsThrown(TypeDefinition? type)
        {
            for (; type != null; type = type.BaseType as TypeDefinition)
                if (type.Name == "ThrownItem") return true;
            return false;
        }
    }
}

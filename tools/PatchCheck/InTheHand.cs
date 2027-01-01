using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A shot that an arcana drops as it ends was counted when it was made. If the host's wizard drops one, its word of the blow must not say that there is one:
    // a fire ball flew on for a friend alone (moments-3 2026-12-29_11-49-36). So each arcana whose OnExit ends a shot is in HeldShots, or here with the reason.
    // And whether it drops one can depend on what ends the cast: a stun, or death as well. coverage/cast-ends.tsv says it for every method of a wizard's state that asks what comes
    // next, and for every arcana that drops a shot, and HeldShots.Asks for those it knows: an air spinner stays with a dead wizard (last-cast 2026-12-29_23-41-51).
    internal static class InTheHand
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "UseWhirlpool", "its water goes whenever the state ends (LateShots.DropsWater)" },
            { "WaterDash", "it is no shot of LateShots but a thing of RefusedThings: HeldShots.LeftAtTheEnd" },
        };

        private static readonly string[] Ends = { "ResetProjectile", "BaseResetOnly", "Destroy", "CancelProjectile" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var rows = (IEnumerable)(mod.GetType("WolMultiplayer.HeldShots", true)!.GetField("Droppers", All) ?? throw new MissingFieldException("HeldShots", "Droppers")).GetValue(null)!;
            var known = new HashSet<string>(rows.Cast<object>().Select(row => ((Type)row.GetType().GetProperty("Key")!.GetValue(row, null)!).Name));
            var asks = (IDictionary)(mod.GetType("WolMultiplayer.HeldShots", true)!.GetField("Asks", All) ?? throw new MissingFieldException("HeldShots", "Asks")).GetValue(null)!;
            var asked = asks.Keys.Cast<Type>().ToDictionary(type => type.Name, type => Joined((string[])asks[type]!));
            var inGame = new Dictionary<string, string>(); // method, what it asks for
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var state in game.GetType("Player").NestedTypes)
            {
                foreach (var method in state.Methods.Where(one => one.HasBody && one.Body.Instructions.Any(step => step.OpCode == OpCodes.Ldstr && States.Contains((string)step.Operand) || step.Operand is MethodReference called && called.Name == "get_nextStateName") && AsksWhatIsNext(one)))
                    inGame[state.Name + "." + method.Name] = Joined(method.Body.Instructions.Where(step => step.OpCode == OpCodes.Ldstr && States.Contains((string)step.Operand)).Select(step => (string)step.Operand)
                        .Concat(method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "get_defaultStateName") ? new[] { "default" } : new string[0]));
                var exit = state.Methods.FirstOrDefault(one => one.Name == "OnExit" && one.HasBody);
                if (exit == null) continue;
                var steps = exit.Body.Instructions;
                if (steps.Any(step => step.Operand is MethodReference called && Ends.Contains(called.Name)) && steps.Any(step => step.Operand is FieldReference field && IsShot(field.FieldType)))
                    found.Add(state.Name);
            }
            var faults = found.Where(one => !known.Contains(one) && !Left.ContainsKey(one))
                .Select(one => $"{one} drops a shot as it ends, and the host's word of a blow counts it: add it to HeldShots, or to tools/PatchCheck/InTheHand.cs with the reason").ToList();
            faults.AddRange(known.Concat(Left.Keys).Where(one => !found.Contains(one)).Select(one => $"{one} drops no shot as it ends: take it out of HeldShots or tools/PatchCheck/InTheHand.cs"));
            faults.AddRange(Left.Keys.Where(known.Contains).Select(one => $"{one} is in HeldShots and needs no reason"));
            foreach (string one in found) if (!inGame.ContainsKey(one + ".OnExit")) inGame[one + ".OnExit"] = "-";
            faults.AddRange(known.Concat(asked.Keys).Distinct().Select(one => new { one, there = inGame.TryGetValue(one + ".OnExit", out string names) && names != "-" ? names : "", here = asked.TryGetValue(one, out string said) ? said : "" })
                .Where(row => row.there != row.here).Select(row => $"{row.one}.OnExit asks for '{row.there}', and HeldShots.Asks says '{row.here}'"));
            faults.AddRange(Compare(inGame, File.Exists(List) ? File.ReadAllLines(List) : new string[0]));
            if (found.Count == 0) faults.Add("no arcana that drops a shot was found: tools/PatchCheck/InTheHand.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} arcana that drop a shot as they end: {found.Count(known.Contains)} told by the host, {found.Count(Left.ContainsKey)} with a reason");
            return faults;
        }

        private const string List = "coverage/cast-ends.tsv"; // State.method, what it asks for, what goes, what the mod does
        private static readonly string[] States = { "Hurt", "Dead" };

        private static string Joined(IEnumerable<string> names) => string.Join(" ", names.Distinct().OrderByDescending(name => name, StringComparer.Ordinal).ToArray());

        private static IEnumerable<string> Compare(Dictionary<string, string> inGame, string[] lines)
        {
            var rows = lines.Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            foreach (var row in rows.Where(row => row.Length != 4 || row.Any(field => field.Trim() == ""))) yield return $"{List}: {row[0]} needs four fields";
            foreach (var twice in rows.GroupBy(row => row[0]).Where(group => group.Count() > 1)) yield return $"{List}: {twice.Key} is there twice";
            foreach (var row in rows.Where(row => !inGame.ContainsKey(row[0]))) yield return $"{List}: {row[0]} neither asks what comes next nor drops a shot";
            foreach (var row in rows.Where(row => row.Length > 1 && inGame.TryGetValue(row[0], out string there) && there != row[1])) yield return $"{List}: {row[0]} asks for '{inGame[row[0]]}', not for '{row[1]}'";
            foreach (string one in inGame.Keys.Except(rows.Select(row => row[0])).OrderBy(name => name, StringComparer.Ordinal))
                yield return $"{one} asks for '{inGame[one]}' as a cast ends: what goes with a stun and what with a death? Say it in {List}";
        }

        // Two of the game's arcana look at the state itself and not at its name in the FSM: the arrows of Multi Shot flew on for a guest alone, and this did not see them.
        private static bool AsksWhatIsNext(MethodDefinition method) => method.Body.Instructions.Any(step =>
            step.Operand is MethodReference called && called.Name == "get_nextStateName" || step.Operand is FieldReference field && field.Name == "nextState" && field.DeclaringType.Name == "FSM");

        private static bool IsShot(TypeReference? type)
        {
            if (type is ArrayType many) type = many.ElementType;
            if (type is GenericInstanceType list && list.GenericArguments.Count == 1) type = list.GenericArguments[0]; // the arrows of Multi Shot
            for (; type != null; type = (type as TypeDefinition)?.BaseType) // those of the game itself
                if (type.Name == "Projectile") return true;
            return false;
        }
    }
}

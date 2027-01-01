using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The clocks of a wizard that go on after its cast: a long frame may not end them at another time than on the other screens (LostTimeSync). A relic's are found by the mod itself
    // if they are of the one kind that all relics use. Every other one is named in coverage/wizard-clocks.tsv, with who sees to it or why nobody needs to: the wizard's own, those
    // of a relic that are kept in another way, and those of an arcana that something outside of its running cast looks at (a coroutine, a listener). What only the
    // running cast looks at ends with it, and has the syncs of casts.
    internal static class WizardClocks
    {
        private const string List = "coverage/wizard-clocks.tsv"; // kind.clock, reason
        private static readonly string[] OfTheCast = { "OnEnter", "Update", "FixedUpdate", "LateUpdate", "OnExit", "ExecuteSkill", "ConcludeSkill",
            "HandleHoldButton", "HandlePostStopwatch", "StartAttack", "ExecuteAttack", "CreateHoldProjectile", "PlayChargeEffects", "SetHitTarget", "HandlePhaseOne", "StartDash", "OnLanding" };

        internal static List<string> Faults(string managed)
        {
            var faults = new List<string>();
            var rows = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(Path.Combine(Root(), List)).Where(line => line != "" && line[0] != '#'))
            {
                string[] row = line.Split('\t');
                if (row.Length != 2 || row[1].Trim() == "") faults.Add($"{List}: {row[0]} needs a reason");
                else rows[row[0]] = row[1];
            }
            var found = new HashSet<string>();
            int relics = 0, ofCasts = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                foreach (var type in game.GetTypes())
                {
                    var up = Up(type).Select(t => t.Name).ToList();
                    bool relic = up.Contains("Item"), arcana = up.Contains("SkillState") && (type.DeclaringType?.Name == "Player" || type.Name == "SkillState");
                    if (!relic && !arcana && type.Name != "Player" && type.Name != "Health" && type.Name != "Cooldown") continue;
                    foreach (var clock in type.Fields.Where(IsClock))
                        if (relic && clock.FieldType.Name == "ChaosQuickStopwatch") relics++; // LostTimeSync.ClocksOf
                        else if (arcana && !OutlivesTheCast(type, clock)) ofCasts++;
                        else found.Add(type.Name + "." + clock.Name);
                }
            }
            faults.AddRange(found.Where(name => !rows.ContainsKey(name)).Select(name => $"{name} is a clock of a wizard that goes on after its cast: let LostTimeSync move it, and say so or why not in {List}"));
            faults.AddRange(rows.Keys.Where(name => !found.Contains(name)).Select(name => $"{List}: {name} is no such clock: take its row out"));
            if (relics < 20 || ofCasts < 40 || found.Count < 6) faults.Add($"{relics} clocks of relics, {ofCasts} of casts and {found.Count} others found: tools/PatchCheck/WizardClocks.cs looks for the wrong thing");
            Console.WriteLine($"{relics} clocks of relics, {ofCasts} that end with their cast, {found.Count} others of a wizard in {List}");
            return faults;
        }

        private static bool IsClock(FieldDefinition field) => !field.IsStatic && (field.FieldType.Name == "ChaosQuickStopwatch"
            || field.FieldType.Name == "Int32" && (field.Name.EndsWith("topwatchID", StringComparison.Ordinal) || field.Name.EndsWith("imerID", StringComparison.Ordinal)));

        private static bool OutlivesTheCast(TypeDefinition type, FieldDefinition clock)
        {
            var own = new HashSet<MethodDefinition>(type.Methods.Where(m => m.HasBody && (m.IsConstructor || OfTheCast.Contains(m.Name))));
            for (var next = new Queue<MethodDefinition>(own); next.Count > 0;)
                foreach (var step in next.Dequeue().Body.Instructions)
                    if (step.OpCode != OpCodes.Ldftn && step.Operand is MethodReference called && called.DeclaringType.FullName == type.FullName && called.Resolve() is MethodDefinition method
                        && method.HasBody && own.Add(method)) next.Enqueue(method);
            return type.Methods.Concat(type.NestedTypes.SelectMany(t => t.Methods)).Any(m => m.HasBody && !own.Contains(m)
                && m.Body.Instructions.Any(step => step.Operand is FieldReference field && field.Name == clock.Name && field.DeclaringType.FullName == type.FullName));
        }

        private static string Root()
        {
            for (string? up = AppDomain.CurrentDomain.BaseDirectory; up != null; up = Path.GetDirectoryName(up))
                if (File.Exists(Path.Combine(up, List))) return up;
            throw new FileNotFoundException(List);
        }

        private static IEnumerable<TypeDefinition> Up(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType as TypeDefinition) yield return up;
        }
    }
}

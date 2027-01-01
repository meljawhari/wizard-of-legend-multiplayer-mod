using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What does an arcana still know of its cast before? A cast that the host's wizard never made leaves that on one screen only, and somebody who joins has none of it: the rock of
    // Earth Enhance flew the way of a strike that never was, 21 units from the host's (O543). The search before this one was done by eye and missed it, a leap of Flame Punch and the end of
    // Shock Whip. So the game is asked: which fields of an arcana's state does a cast read before it has set them? Each has its line in coverage/kept-from-before.tsv.
    // Not found: lists and objects that live on, what an arcana keeps outside its own state (the wizard, a relic, a static field), and whether what a line says is true.
    internal static class KeptFromBefore
    {
        private const string List = "coverage/kept-from-before.tsv";
        private static readonly string[] Kinds = { "kept", "told", "set", "look" };
        private static readonly string[] Chosen = { "InitializeSkill", "SetSkillData", "InitChargeSkillSettings", "SetSkillLevel", "SetAnimTimes", "SetEmpowered" }; // go by which arcana it is, not by its casts

        internal static List<string> Faults(string managed)
        {
            if (Compare(new[] { "A.b", "A.c" }, new List<string[]> { new[] { "A.b", "kept", "Nowhere.cs: says nothing true" } }, _ => false).Count != 2)
                return new List<string> { "PatchCheck does not notice a field that an arcana keeps and that has no line" };
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var found = Of(Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")));
            Console.WriteLine($"{found.Count} fields that an arcana reads before the cast has set them: each says what of the cast before is in it");
            foreach (string known in new[] { "ProjectileChargeAttackState.calcChargeTime", "SkillState.inputVector", "UseShockWhip.targetHit", "UseFireBombard.posArc" })
                if (!found.Contains(known)) return new List<string> { "PatchCheck does not find that an arcana keeps " + known };
            return Compare(found, rows, File.Exists);
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, Func<string, bool> exists)
        {
            var faults = found.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} is read by a cast before it has set it, and {List} does not say what of the cast before is in it").ToList();
            foreach (var row in rows)
            {
                string name = $"{List}: {row[0]}";
                if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 15) faults.Add($"{name} needs three columns: a field, one of {string.Join(", ", Kinds)}, and why");
                else if (!found.Contains(row[0])) faults.Add($"{name} is gone from the game's code or set before it is read: take the line out");
                else if ((row[1] == "kept" || row[1] == "told") && !exists("WolMultiplayer/" + row[2].Split(':')[0])) faults.Add($"{name} is {row[1]}, so its reason begins with the file of the mod that does it");
            }
            return faults;
        }

        private static HashSet<string> Of(ModuleDefinition game)
        {
            var skill = game.GetType("Player/SkillState");
            var found = new HashSet<string>();
            foreach (var one in game.GetType("Player").NestedTypes.Where(type => !type.IsAbstract && !type.Name.Contains("Unused")))
            {
                var line = Line(one);
                if (!line.Contains(skill)) continue;
                var fields = line.SelectMany(type => type.Methods).Where(method => method.HasBody && !method.IsConstructor && !method.IsStatic && !Chosen.Contains(method.Name))
                    .SelectMany(method => method.Body.Instructions).Where(step => step.OpCode == OpCodes.Stfld).Select(step => Behind((FieldReference)step.Operand))
                    .Where(field => field != null && line.Contains(field.DeclaringType) && field.FieldType.IsValueType && !field.Name.EndsWith("StopwatchID") && !field.Name.EndsWith("TimerID"))
                    .Distinct().ToList();
                if (fields.Count > 64) throw new InvalidOperationException($"{one.Name} has {fields.Count} fields: Reading holds 64");
                // A signature or an enhanced cast sets some fields that a plain one never reads: each sort of cast goes by itself.
                foreach (bool signature in new[] { false, true })
                    foreach (bool enhanced in new[] { false, true })
                    {
                        var reading = new Reading(line, fields, signature, enhanced);
                        ulong set = reading.Through(Named(line, "OnEnter"), 0);
                        foreach (string acts in new[] { "ExecuteSkill", "ExecuteAttack" }) set |= reading.Through(Named(line, acts), set);
                        foreach (string next in new[] { "Update", "FixedUpdate", "LateUpdate", "OnExit" }) reading.Through(Named(line, next), set);
                        for (int i = 0; i < fields.Count; i++)
                            if ((reading.Read & 1ul << i) != 0) found.Add(fields[i].DeclaringType.Name + "." + fields[i].Name);
                    }
            }
            return found;
        }

        // Looking one up takes long, and the same ones are asked for again and again.
        private static readonly Dictionary<FieldReference, FieldDefinition> KnownFields = new Dictionary<FieldReference, FieldDefinition>();
        private static readonly Dictionary<MethodReference, MethodDefinition> KnownMethods = new Dictionary<MethodReference, MethodDefinition>();

        private static FieldDefinition Behind(FieldReference field) => KnownFields.TryGetValue(field, out var known) ? known : KnownFields[field] = IsOfTheGame(field) ? field.Resolve() : null;

        private static MethodDefinition Behind(MethodReference method) => KnownMethods.TryGetValue(method, out var known) ? known : KnownMethods[method] = IsOfTheGame(method) ? method.Resolve() : null;

        // Unity's own and .NET's are of no interest, and their files are not looked for.
        private static bool IsOfTheGame(MemberReference member) => !(member.DeclaringType.GetElementType().Scope is AssemblyNameReference);

        private static List<TypeDefinition> Line(TypeDefinition type)
        {
            var line = new List<TypeDefinition>();
            for (var each = type; each != null && each.BaseType != null && each.Name != "State`1"; each = each.BaseType.Resolve()) line.Add(each);
            return line;
        }

        private static MethodDefinition Named(List<TypeDefinition> line, string name, int takes = 0) =>
            line.SelectMany(type => type.Methods).FirstOrDefault(method => method.Name == name && method.Parameters.Count == takes && method.HasBody);

        // One sort of cast of one arcana. A set of fields is a number with one bit for each.
        private sealed class Reading
        {
            internal ulong Read; // before the cast has set it
            private readonly List<TypeDefinition> _line;
            private readonly List<FieldDefinition> _fields;
            private readonly bool _signature, _enhanced;
            private readonly Dictionary<MethodDefinition, Dictionary<ulong, ulong>> _known = new Dictionary<MethodDefinition, Dictionary<ulong, ulong>>();
            private readonly HashSet<MethodDefinition> _open = new HashSet<MethodDefinition>();

            internal Reading(List<TypeDefinition> line, List<FieldDefinition> fields, bool signature, bool enhanced)
            {
                _line = line;
                _fields = fields;
                _signature = signature;
                _enhanced = enhanced;
            }

            // Which fields are set for certain at the end of this method, if those of at are at its beginning.
            internal ulong Through(MethodDefinition method, ulong at)
            {
                if (method == null || !method.HasBody) return at;
                if (!_known.TryGetValue(method, out var known)) _known[method] = known = new Dictionary<ulong, ulong>();
                if (known.TryGetValue(at, out ulong all)) return all;
                if (!_open.Add(method)) return at;
                var before = new Dictionary<Instruction, ulong>();
                var work = new Queue<Instruction>();
                ulong end = ulong.MaxValue;
                void Go(Instruction to, ulong with)
                {
                    if (to == null) return;
                    if (before.TryGetValue(to, out ulong was))
                    {
                        if ((was & with) == was) return;
                        with &= was;
                    }
                    before[to] = with;
                    work.Enqueue(to);
                }
                Go(method.Body.Instructions[0], at);
                while (work.Count > 0)
                {
                    var step = work.Dequeue();
                    ulong now = before[step];
                    var code = step.OpCode;
                    if (code == OpCodes.Ldfld || code == OpCodes.Ldflda) Read |= Bit(step) & ~now;
                    else if (code == OpCodes.Stfld) now |= Bit(step);
                    else if (code == OpCodes.Call || code == OpCodes.Callvirt)
                    {
                        var called = Behind((MethodReference)step.Operand);
                        if (called != null && !called.IsStatic && _line.Contains(called.DeclaringType))
                        {
                            if (code == OpCodes.Callvirt && called.IsVirtual) called = Named(_line, called.Name, called.Parameters.Count) ?? called;
                            now = Through(called, now);
                        }
                    }
                    if (code == OpCodes.Ret) end &= now;
                    if (code == OpCodes.Ret || code == OpCodes.Throw) continue;
                    bool ifSo = code == OpCodes.Brtrue || code == OpCodes.Brtrue_S, ifNot = code == OpCodes.Brfalse || code == OpCodes.Brfalse_S;
                    bool? asked = ifSo || ifNot ? Asked(step.Previous) : (bool?)null;
                    if (step.Operand is Instruction one && (asked == null || asked == ifSo)) Go(one, now);
                    if (step.Operand is Instruction[] many) foreach (var each in many) Go(each, now);
                    if (code != OpCodes.Br && code != OpCodes.Br_S && code != OpCodes.Leave && code != OpCodes.Leave_S && (asked == null || asked != ifSo)) Go(step.Next, now);
                }
                _open.Remove(method);
                return known[at] = end == ulong.MaxValue ? at : end;
            }

            private ulong Bit(Instruction step)
            {
                int i = _fields.IndexOf(Behind((FieldReference)step.Operand));
                return i < 0 ? 0 : 1ul << i;
            }

            private bool? Asked(Instruction step) =>
                step?.Operand is FieldReference field && step.OpCode == OpCodes.Ldfld && field.Name == "isUltimate" ? _signature
                : step?.Operand is MethodReference method && method.Name == "get_IsEmpowered" ? _enhanced : (bool?)null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What moves or turns by a fixed share in every picture goes another way on a screen with 144 pictures a second than on one with 60: the Sonic Booms, which their wizard steers by a fifth of
    // its aim in each picture (spells-air 13-43-23, 182.7 s). So every method that a picture reaches, and that makes a direction, a place or a turn out of itself without
    // asking a clock, has a row in coverage/by-frame.tsv that says why the screens agree all the same. In the mod: each Lerp, Slerp or MoveTowards whose share is a fixed number.
    // Not found: a plain number that grows by the picture (a speed, a size); one that is changed through a method of another object; one that asks a clock for something else in the same sum.
    internal static class ByFrame
    {
        private const string List = "coverage/by-frame.tsv"; // class::method, kind, why
        private static readonly string[] Kinds = { "once", "clock", "looks", "handled" }, Frames = { "Update", "LateUpdate", "MoveNext" },
            Vectors = { "UnityEngine.Vector2", "UnityEngine.Vector3", "UnityEngine.Quaternion" }, Shares = { "Lerp", "LerpUnclamped", "Slerp", "SlerpUnclamped", "LerpAngle", "MoveTowards", "RotateTowards", "MoveTowardsAngle" },
            // What runs once for each thing or state.
            Begins = { "OnEnter", "OnExit", "Start", "Init", "Awake", "Create", "Spawn", "Reset", "OnLevel", "Generate" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            using (var mod = ModuleDefinition.ReadModule(dll))
            {
                var found = Stepped(game).Concat(FixedShares(mod)).Distinct().ToList();
                Console.WriteLine($"{found.Count} methods make a direction, a place or a turn out of itself without asking a clock");
                return Compare(found, rows);
            }
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows)
        {
            var faults = found.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} moves or turns something by a fixed share, and {List} does not say why every screen ends at the same").ToList();
            foreach (var row in rows)
            {
                if (!found.Contains(row[0])) faults.Add($"{List}: {row[0]} does no such thing");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Kinds)}, and why");
            }
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            return faults;
        }

        private static IEnumerable<string> Stepped(ModuleDefinition game) => ReachedByAPicture(game)
            .Where(method => !method.IsConstructor && !method.DeclaringType.FullName.StartsWith("Rewired", StringComparison.Ordinal) && !Begins.Any(begin => method.Name.StartsWith(begin, StringComparison.Ordinal))
                && method.Body.Instructions.Any(OutOfItself)).Select(NameOf).Distinct();

        private static IEnumerable<string> FixedShares(ModuleDefinition mod) => mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody
            && method.Body.Instructions.Any(step => step.Operand is MethodReference called && Shares.Contains(called.Name) && called.DeclaringType.Namespace == "UnityEngine" && step.Previous?.OpCode.Code == Code.Ldc_R4))
            .Select(method => "mod " + NameOf(method)).Distinct();

        private static string NameOf(MethodDefinition method) => method.DeclaringType.FullName.Replace('/', '+') + "::" + method.Name;

        // Through the methods that they call, overridden ones too.
        private static HashSet<MethodDefinition> ReachedByAPicture(ModuleDefinition game)
        {
            var overridden = new Dictionary<string, List<MethodDefinition>>();
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods.Where(method => method.IsVirtual && method.HasBody))
                    for (var up = Up(type); up != null; up = Up(up))
                        foreach (var first in up.Methods.Where(one => one.IsVirtual && one.Name == method.Name && one.Parameters.Count == method.Parameters.Count))
                        {
                            if (!overridden.TryGetValue(first.FullName, out var all)) overridden[first.FullName] = all = new List<MethodDefinition>();
                            all.Add(method);
                        }
            var next = new Queue<MethodDefinition>(game.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody && Frames.Contains(method.Name)));
            var reached = new HashSet<MethodDefinition>(next);
            while (next.Count > 0)
                foreach (var step in next.Dequeue().Body.Instructions)
                {
                    if (!(step.Operand is MethodReference called) || step.OpCode.FlowControl != FlowControl.Call || called.DeclaringType.GetElementType().Scope != game) continue;
                    var one = called.Resolve();
                    if (one == null) continue;
                    var all = overridden.TryGetValue(one.FullName, out var others) ? others.Concat(new[] { one }) : new[] { one };
                    foreach (var method in all) if (method.HasBody && method.Name != "FixedUpdate" && reached.Add(method)) next.Enqueue(method);
                }
            return reached;
        }

        private static TypeDefinition? Up(TypeDefinition type) => type.BaseType != null && type.BaseType.GetElementType().Scope == type.Module ? type.BaseType.Resolve() : null;

        // This step writes a direction, a place or a turn that is made of the same one and of something else, and no clock is asked for it.
        private static bool OutOfItself(Instruction step)
        {
            if (!(step.Operand is MemberReference target)) return false;
            Func<Instruction, bool> itself;
            if (step.OpCode.Code == Code.Stfld && target is FieldReference field && Vectors.Contains(field.FieldType.FullName))
                itself = one => (one.OpCode.Code == Code.Ldfld || one.OpCode.Code == Code.Ldflda) && ((FieldReference)one.Operand).FullName == field.FullName;
            else if (target is MethodReference called && (called.Name == "Rotate" || called.Name == "Translate" || called.Name == "RotateAround") && called.DeclaringType.Name == "Transform")
                return !MadeOf(step, 0).Any(AsksAClock);
            else if (target is MethodReference set && (set.Name == "set_rotation" || set.Name == "set_localRotation" || set.Name == "set_eulerAngles" || set.Name == "set_localEulerAngles"))
                itself = one => one.Operand is MethodReference get && get.Name == "g" + set.Name.Substring(1);
            else return false;
            var made = MadeOf(step, 0);
            return made.Any(itself) && made.Any(Reckons) && !made.Any(AsksAClock);
        }

        private static bool Reckons(Instruction step) => step.OpCode.Code == Code.Add || step.OpCode.Code == Code.Sub || step.OpCode.Code == Code.Mul || step.OpCode.Code == Code.Div || step.Operand is MethodReference called
            && (called.Name == "op_Addition" || called.Name == "op_Subtraction" || called.Name == "op_Multiply" || called.Name == "op_Division" || Shares.Contains(called.Name));

        private static bool AsksAClock(Instruction step) => step.Operand is MethodReference called && (called.DeclaringType.Name == "Time" || called.DeclaringType.Name == "ChaosStopwatch" || called.Name == "get_TimePercentage");

        // The steps that make the last value that this one takes, through local variables too.
        private static List<Instruction> MadeOf(Instruction at, int deep)
        {
            var made = new List<Instruction>();
            int missing = 1;
            for (var step = at.Previous; step != null && missing > 0; step = step.Previous)
            {
                if (step.OpCode.FlowControl != FlowControl.Next && step.OpCode.FlowControl != FlowControl.Call) break;
                missing += WaitClocks.Takes(step) - WaitClocks.Leaves(step);
                made.Add(step);
            }
            if (deep < 4)
                foreach (var read in made.Where(step => LocalOf(step, "ldloc") >= 0).ToList())
                    for (var step = read.Previous; step != null; step = step.Previous)
                        if (LocalOf(step, "stloc") == LocalOf(read, "ldloc")) { made.AddRange(MadeOf(step, deep + 1)); break; }
            return made;
        }

        private static int LocalOf(Instruction step, string way)
        {
            string name = step.OpCode.Name;
            if (!name.StartsWith(way, StringComparison.Ordinal)) return -1;
            return step.Operand is VariableDefinition local ? local.Index : name[name.Length - 1] - '0';
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var good = new List<string[]> { new[] { "Boom::Turn", "handled", "steered by the time in the mod" } };
            if (Compare(new[] { "Boom::Turn" }, good).Count != 0) return "that a turn with its row is right";
            if (Compare(new[] { "Boom::Turn", "Arc::Turn" }, good).Count != 1) return "a turn by the picture without a row";
            return Compare(new string[0], good).Count == 1 ? null : "a row for a method that turns nothing"; // so the rows of the list prove that the reading of the game finds them
        }
    }
}

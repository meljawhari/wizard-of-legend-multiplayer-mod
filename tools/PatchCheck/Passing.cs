using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // On a guest a body may pass through another one, or a difference from the host's place is let be, because the host moves or pushes the creature. Such an exception is easily
    // too wide: the creature's own legs, dash or lunge use it too. Wizards walked on into the pillars of the earth boss and through a boss that had landed on them, where the host's
    // were held up, and were put back three times a second. So every method that switches bodies off or drops a comparison has a line in coverage/passes.tsv.
    // Not found: a correction that is left out by an if (OwnActionPrediction.Correct and WizardCopies.Hear say there why), and what is switched through reflection.
    internal static class Passing
    {
        private const string List = "coverage/passes.tsv"; // Class.method, what, kind, why
        private static readonly string[] Kinds = { "stopped", "none", "alike", "nobody" };

        internal static List<string> Faults(string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var mod = Opened.Of(dll); return Compare(Found(mod), rows, Builds.IsForTests(mod));
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, bool tests)
        {
            var faults = found.Where(one => rows.All(row => row.Length < 2 || row[0] + " " + row[1] != one))
                .Select(one => $"{one}: may a creature's own way use this too? {List} does not say").ToList();
            foreach (var row in rows)
            {
                if (row.Length != 4 || !Kinds.Contains(row[2]) || row[3].Trim().Length < 10)
                {
                    faults.Add($"{List}: {row[0]} needs what, one of {string.Join(", ", Kinds)}, and why");
                    continue;
                }
                string one = row[0] + " " + row[1];
                if (Builds.OfPlayers(row[3], tests, found.Contains(one)) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {one} {fault}");
                }
                else if (!found.Contains(one)) faults.Add($"{List}: {one} is there no more");
            }
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Passing).Assembly.Location);
            {
                string found = string.Join(", ", Found(own).Where(one => one.StartsWith("PassingSample.", StringComparison.Ordinal)).ToArray());
                const string wanted = "PassingSample.Forgets Clear, PassingSample.Hidden enabled, PassingSample.Off enabled, PassingSample.Pass IgnoreCollision, PassingSample.Rest simulated";
                if (found != wanted) return $"every way to pass: found {found} instead of {wanted}";
            }
            var row = new[] { "A.B", "enabled", "alike", "the same on every screen" };
            if (Compare(new[] { "A.B enabled" }, new List<string[]> { row }, true).Count != 0) return "that a body with its row is right";
            if (Compare(new[] { "A.B enabled", "A.C layer" }, new List<string[]> { row }, true).Count != 1) return "a body that passes without a row";
            return Compare(new string[0], new List<string[]> { row }, true).Count == 1 ? null : "a row for which there is nothing";
        }

        internal static List<string> Found(ModuleDefinition mod)
        {
            var found = new HashSet<string>();
            foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called && What(step, called, method) is string what) found.Add(NameOf(method) + " " + what);
            return found.OrderBy(one => one, StringComparer.Ordinal).ToList();
        }

        private static string? What(Instruction step, MethodReference called, MethodDefinition method)
        {
            switch (called.DeclaringType.Name + "." + called.Name)
            {
                case "Physics2D.IgnoreCollision":
                case "Physics2D.IgnoreLayerCollision":
                case "Entity.ToggleFloorContact":
                case "Enemy.ToggleFloorContact":
                case "TrainingDummy.ToggleFloorContact": return called.Name;
                case "GameObject.set_layer": return "layer";
                case "Collider2D.set_isTrigger": return "isTrigger";
                case "Rigidbody2D.set_simulated":
                case "Rigidbody2D.set_isKinematic":
                case "Rigidbody2D.set_bodyType": return called.Name.Substring(4);
                case "Behaviour.set_enabled": return IsOfABody(step, method) ? "enabled" : null;
                case "PositionHistory.Reacted": return called.Name;
                case "PositionHistory.Clear":
                case "CopyPath.Clear": return called.Name;
                default: return null;
            }
        }

        // The body is loaded a few steps before the call, the value after it.
        private static bool IsOfABody(Instruction call, MethodDefinition method)
        {
            var step = call.Previous;
            for (int i = 0; i < 6 && step != null; i++, step = step.Previous)
            {
                if (i > 0 && step.OpCode.FlowControl == FlowControl.Call && ((MethodReference)step.Operand).ReturnType.FullName == "System.Void") return false;
                string? made = step.Operand is FieldReference field ? field.FieldType.Name
                    : step.Operand is MethodReference called ? MadeBy(called)
                    : step.Operand is VariableDefinition local ? local.VariableType.Name
                    : step.Operand is TypeReference type ? type.Name
                    : Local(step, method);
                if (made != null && made.TrimEnd('&', '[', ']').EndsWith("Collider2D", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // Also through a delegate of Harmony's for a private field (FieldRef<Owner, Body>.Invoke).
        private static string MadeBy(MethodReference called)
        {
            var type = called.ReturnType is ByReferenceType by ? by.ElementType : called.ReturnType;
            if (!(type is GenericParameter open)) return type.Name;
            var given = open.Type == GenericParameterType.Method ? (called as GenericInstanceMethod)?.GenericArguments : (called.DeclaringType as GenericInstanceType)?.GenericArguments;
            return given != null && open.Position < given.Count ? given[open.Position].Name : type.Name;
        }

        private static string? Local(Instruction step, MethodDefinition method)
        {
            int at = step.OpCode.Name.StartsWith("ldloc.", StringComparison.Ordinal) && step.Operand == null ? step.OpCode.Name[6] - '0' : -1;
            return at >= 0 && at < method.Body.Variables.Count ? method.Body.Variables[at].VariableType.Name : step.Operand is ParameterDefinition given ? given.ParameterType.Name
                : step.OpCode.Name.StartsWith("ldarg.", StringComparison.Ordinal) && step.Operand == null && step.OpCode.Name[6] - '0' - (method.HasThis ? 1 : 0) is int arg
                  && arg >= 0 && arg < method.Parameters.Count ? method.Parameters[arg].ParameterType.Name : null;
        }

        // What a lambda or an iterator does counts for the method that holds it.
        private static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            string name = method.Name;
            if (name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') > 1) name = name.Substring(1, name.IndexOf('>') - 1);
            while (type.Name.StartsWith("<", StringComparison.Ordinal) && type.DeclaringType != null)
            {
                if (type.Name.IndexOf('>') > 1) name = type.Name.Substring(1, type.Name.IndexOf('>') - 1);
                type = type.DeclaringType;
            }
            return type.Name + "." + name;
        }

        private sealed class Collider2D : Behaviour { }
        private class Behaviour { internal bool enabled { get; set; } }
        private sealed class Rigidbody2D { internal bool simulated { get; set; } }
        private static class Physics2D { internal static void IgnoreCollision(object one, object other, bool pass) => GC.KeepAlive(pass ? one : other); }
        private sealed class CopyPath { internal void Clear() => GC.KeepAlive(this); }

        private static class PassingSample // never runs
        {
            internal static void Off(Collider2D edge, bool on) => edge.enabled = on;
            internal static void Hidden(Func<object, Collider2D> edge) => edge(edge).enabled = false;
            internal static void Look(Behaviour picture) => picture.enabled = false; // no body
            internal static void Pass(Collider2D one) => Physics2D.IgnoreCollision(one, one, true);
            internal static void Rest(Rigidbody2D body) => body.simulated = false;
            internal static Action Forgets(CopyPath path) => () => path.Clear();
        }
    }
}

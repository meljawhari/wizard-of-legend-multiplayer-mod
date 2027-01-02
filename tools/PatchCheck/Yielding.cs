using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What the script of a test yields must be something that its driver knows. The driver of a session with a link (SoakBot.TickScript) knows a Step (Wait, Within, Until), another
    // script and null, and ends the test at anything else: ground-aims yielded a WaitForFixedUpdate, which only Unity's own coroutines know (2026-12-30_06-19-28). The others take
    // seconds (float) too, and go on in the next frame, without a word, after anything that they do not know: a whole number, for example.
    internal static class Yielding
    {
        private const string Session = "SoakSession", Tests = "WolMultiplayer.AutoTest", Current = "<>2__current", Seconds = "System.Single", Anything = "System.Object";

        // Scripts, as Class.Method, that go to another driver than their class has, with the reason.
        private static readonly Dictionary<string, string> Others = new Dictionary<string, string>
        {
            ["Eye.Start"] = "GameplayClips.cs: a coroutine of a component of the camera, driven by Unity itself, which knows the end of a picture; no script of a test",
        };

        internal static List<string> Faults(string dll)
        {
            var mod = Opened.Of(dll);
            {
                if (!Builds.IsForTests(mod)) return new List<string>();
                var faults = new List<string>();
                var used = new HashSet<string>();
                int scripts = 0;
                foreach (var script in mod.GetTypes().Where(IsScript))
                {
                    scripts++;
                    var owner = OwnerOf(script);
                    string name = owner.Name + "." + script.Name.Substring(1, script.Name.IndexOf('>') - 1);
                    var wrong = script.Methods.Where(one => one.Name == "MoveNext" && one.HasBody).SelectMany(Yielded).Distinct().Where(what => !Knows(what, IsLinked(owner))).ToList();
                    if (wrong.Count == 0) continue;
                    if (Others.ContainsKey(name)) used.Add(name);
                    else faults.Add($"{name} yields {string.Join(", ", wrong.ToArray())}, which its driver does not know: use Wait, Within or Until (tools/PatchCheck/Yielding.cs)");
                }
                Console.WriteLine($"{scripts} scripts of tests yield only what their driver knows, {Others.Count} have another driver");
                if (scripts < 500) faults.Add($"only {scripts} scripts of tests found (tools/PatchCheck/Yielding.cs)");
                faults.AddRange(Others.Keys.Where(one => !used.Contains(one)).Select(one => $"{one} yields nothing unknown: take it off the list in tools/PatchCheck/Yielding.cs"));
                return faults;
            }
        }

        private static bool IsScript(TypeDefinition type) => type.Name.StartsWith("<") && type.DeclaringType != null && type.FullName.StartsWith(Tests)
            && type.Fields.Any(field => field.Name == Current && field.FieldType.FullName == Anything);

        // Not a class that the compiler made for a lambda.
        private static TypeDefinition OwnerOf(TypeDefinition type)
        {
            while (type.Name.StartsWith("<") && type.DeclaringType != null) type = type.DeclaringType;
            return type;
        }

        private static bool IsLinked(TypeDefinition? type)
        {
            for (; type != null; type = type.BaseType as TypeDefinition)
                if (type.Name == Session) return true;
            return false;
        }

        private static IEnumerable<string> Yielded(MethodDefinition move) => move.Body.Instructions
            .Where(step => step.OpCode.Code == Code.Stfld && ((FieldReference)step.Operand).Name == Current).SelectMany(step => At(move, step, 0));

        // The kinds of what lies on the stack before this step, also by the other way of a condition.
        private static IEnumerable<string> At(MethodDefinition method, Instruction step, int depth) =>
            new[] { step.Previous }.Concat(method.Body.Instructions.Where(one => one.OpCode.FlowControl == FlowControl.Branch && one.Operand == step).Select(one => one.Previous))
                .Where(one => one != null && one.OpCode.FlowControl != FlowControl.Branch).SelectMany(one => KindsOf(method, one, depth));

        private static IEnumerable<string> KindsOf(MethodDefinition method, Instruction made, int depth)
        {
            switch (made.OpCode.Code)
            {
                case Code.Ldnull: return new[] { "null" };
                case Code.Box: case Code.Castclass: return new[] { ((TypeReference)made.Operand).FullName };
                case Code.Newobj: return new[] { ((MethodReference)made.Operand).DeclaringType.FullName };
                case Code.Ldfld: case Code.Ldsfld: return new[] { Named(((FieldReference)made.Operand).FieldType, (FieldReference)made.Operand) };
                case Code.Call: case Code.Callvirt:
                    var called = (MethodReference)made.Operand;
                    // Wait and the like say no more than "object": what they give back is looked at.
                    if (called.ReturnType.FullName == Anything && depth < 5 && called is MethodDefinition own && own.HasBody)
                        return own.Body.Instructions.Where(one => one.OpCode.Code == Code.Ret).SelectMany(one => At(own, one, depth + 1));
                    return new[] { Named(called.ReturnType, called) };
                default: return new[] { Anything }; // a variable: a script that hands on what another one yields
            }
        }

        // What a list or a pair gives out is only "its first kind" there: which one that is, the list says.
        private static string Named(TypeReference type, MemberReference of) =>
            (type is GenericParameter one && one.Type == GenericParameterType.Type && of.DeclaringType is GenericInstanceType list ? list.GenericArguments[one.Position] : type).FullName;

        private static bool Knows(string what, bool linked) => what == "null" || what == Anything || what.StartsWith("System.Collections.") && what.Contains("IEnumerator")
            || (linked ? what.EndsWith("." + Session + "/Step") || what.EndsWith(".Step") : what == Seconds);

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            if (Knows("UnityEngine.WaitForFixedUpdate", true) || Knows("UnityEngine.WaitForSeconds", false)) return "a wait that only Unity knows";
            if (Knows(Seconds, true) || Knows("System.Int32", false)) return "a number that the driver does not take for seconds";
            return Knows("null", true) && Knows("System.Collections.IEnumerator", true) && Knows(Seconds, false) ? null : "what a driver knows";
        }
    }
}

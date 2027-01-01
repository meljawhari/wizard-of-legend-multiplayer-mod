using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // AttackBeats counts the clocks of an attack, and a guest's copy goes on until it has as many beats as the host's had. A clock that the attack no longer looks at once it has touched
    // somebody stands from then on, and the touch does not come after as many beats on every screen: a copy that is one behind can never make it up, and waits all of 0.3 s after the
    // host's death (the dust of a rolling blob, playthrough-hard 2026-12-30_14-26-02, 970.4 s). So each such clock must be left out in AttackBeats.LayoutOf, or be here with the reason.
    // Found so: a method that an attack names as its handler of a touch sets flags. What Update and FixedUpdate look at, and not with those flags set, stands.
    internal static class Touched
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "ThunderRogue/ThunderRogueTeleStrikeState::delayStopwatchID", "the wind-up: the rogue sets off only when it is over, and touches nobody before that" },
        };

        private const int Deepest = 6;

        internal static List<string> Faults(string dll, string managed)
        {
            var types = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetTypes().ToDictionary(t => t.FullName);
            var faults = new List<string>();
            var layout = Opened.Of(dll).GetTypes().First(t => t.Name == "AttackBeats").Methods.FirstOrDefault(m => m.Name == "LayoutOf");
            var names = layout == null ? new HashSet<string>() : new HashSet<string>(layout.Body.Instructions.Select(i => i.Operand as string).Where(s => s != null)!);
            if (layout == null) faults.Add("AttackBeats.LayoutOf is not there: tools/PatchCheck/Touched.cs goes by the clocks that it leaves out");
            var found = new HashSet<string>();
            foreach (var type in types.Values)
            {
                var line = Line(type, types);
                if (!line.Any(t => t.FullName == "Enemy/SkillState")) continue;
                var handlers = new HashSet<string>(line.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                    .Where(i => i.OpCode.Code == Code.Ldftn && i.Next?.Operand is MethodReference made && made.DeclaringType.Name.EndsWith("CollisionEventHandler", StringComparison.Ordinal))
                    .Select(i => ((MethodReference)i.Operand).Name));
                foreach (string name in handlers)
                {
                    var handler = Newest(line, name);
                    if (handler == null) continue;
                    var begun = Clocks(line, handler, null, onlyBegun: true);
                    // The Tele Strike's throws the clock of its way away, by putting -1 there: one more number, and one beat more if it had run out already. One that is only stopped (a cyclops's
                    // laser, the last boss's ball) has run out with that, and what it still had is counted then, so it comes to the same on every screen.
                    foreach (var i in handler.Body.Instructions.Where(i => i.Operand is FieldReference field && IsClock(field) && IsThrownAway(i)))
                        found.Add($"{type.FullName}::{((FieldReference)i.Operand).Name}");
                    // All that it sets, together.
                    var sets = new Dictionary<string, bool>();
                    foreach (var set in handler.Body.Instructions.Where(i => i.OpCode.Code == Code.Stfld && ((FieldReference)i.Operand).FieldType.FullName == "System.Boolean"
                                 && (i.Previous.OpCode.Code == Code.Ldc_I4_0 || i.Previous.OpCode.Code == Code.Ldc_I4_1)))
                        sets[((FieldReference)set.Operand).Name] = set.Previous.OpCode.Code == Code.Ldc_I4_1;
                    if (sets.Count == 0) continue;
                    var any = new HashSet<string>();
                    var after = new HashSet<string>();
                    foreach (string root in new[] { "Update", "FixedUpdate" })
                        if (Newest(line, root) is MethodDefinition runs)
                        {
                            any.UnionWith(Clocks(line, runs, null));
                            after.UnionWith(Clocks(line, runs, sets));
                        }
                    foreach (string clock in any.Where(c => !after.Contains(c) && !begun.Contains(c))) found.Add($"{type.FullName}::{clock}");
                }
            }
            bool LeftOut(string one) => names.Contains(one.Substring(one.LastIndexOf(':') + 1)) && names.Count > 0 && Kinds(layout!).Contains(one.Substring(0, one.IndexOf(':')));
            faults.AddRange(found.Where(one => !LeftOut(one) && !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} stands once the attack has touched somebody, and AttackBeats counts it: leave it out in AttackBeats.LayoutOf, or put it into tools/PatchCheck/Touched.cs with the reason"));
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one) || LeftOut(one)).Select(one => $"{one} goes on after a touch, or is left out by AttackBeats: take it off the list in tools/PatchCheck/Touched.cs"));
            foreach (string known in new[] { "BlobRoller/BlobRollState::dustTimer", "ThunderRogue/ThunderRogueTeleStrikeState::moveStopwatchID" })
                if (!found.Contains(known)) faults.Add($"{known} was not found: tools/PatchCheck/Touched.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} clocks of enemies' attacks stand after a touch: {found.Count(LeftOut)} do not count, {found.Count(Left.ContainsKey)} left with a reason");
            return faults;
        }

        private static HashSet<string> Kinds(MethodDefinition layout) =>
            new HashSet<string>(layout.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldtoken && i.Operand is TypeReference).Select(i => ((TypeReference)i.Operand).FullName));

        private static List<TypeDefinition> Line(TypeDefinition type, Dictionary<string, TypeDefinition> types)
        {
            var line = new List<TypeDefinition>();
            for (TypeDefinition? t = type; t != null; t = t.BaseType != null && types.TryGetValue(t.BaseType.GetElementType().FullName, out var up) ? up : null) line.Add(t);
            return line;
        }

        private static MethodDefinition? Newest(List<TypeDefinition> line, string name, TypeReference? from = null) =>
            line.SkipWhile(t => from != null && t.FullName != from.GetElementType().FullName).SelectMany(t => t.Methods).FirstOrDefault(m => m.Name == name && m.HasBody);

        private static bool IsClock(FieldReference field) => field.FieldType.Name == "ChaosQuickStopwatch"
            || field.FieldType.FullName == "System.Int32" && (field.Name.EndsWith("StopwatchID", StringComparison.Ordinal) || field.Name.EndsWith("TimerID", StringComparison.Ordinal));

        private static bool IsThrownAway(Instruction i) => i.OpCode.Code == Code.Stfld && (i.Previous.OpCode.Code == Code.Ldc_I4_M1 || i.Previous.OpCode.Code == Code.Ldc_I4_0);

        // The clocks that the method and what it calls of its own look at or begin, if the flags have these values.
        private static HashSet<string> Clocks(List<TypeDefinition> line, MethodDefinition start, Dictionary<string, bool>? sets, bool onlyBegun = false)
        {
            var clocks = new HashSet<string>();
            var done = new HashSet<MethodDefinition>();
            void Run(MethodDefinition method, int depth)
            {
                if (depth > Deepest || !done.Add(method)) return;
                var open = new Stack<Instruction>();
                var seen = new HashSet<Instruction>();
                open.Push(method.Body.Instructions[0]);
                while (open.Count > 0)
                {
                    var i = open.Pop();
                    if (i == null || !seen.Add(i)) continue;
                    if (i.Operand is FieldReference field && IsClock(field) && (!onlyBegun || i.OpCode.Code == Code.Stfld && !IsThrownAway(i) || (i.Next?.Next?.Operand as MethodReference)?.Name == "set_IsRunning")) clocks.Add(field.Name);
                    // Only what it calls on itself: a method of the state's own line.
                    if ((i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt) && i.Operand is MethodReference called && line.Any(t => t.FullName == called.DeclaringType.GetElementType().FullName))
                    {
                        var next = i.OpCode.Code == Code.Callvirt ? Newest(line, called.Name) : Newest(line, called.Name, called.DeclaringType);
                        if (next != null) Run(next, depth + 1);
                    }
                    bool value = false, asks = sets != null && i.Previous?.OpCode.Code == Code.Ldfld && sets.TryGetValue(((FieldReference)i.Previous.Operand).Name, out value);
                    bool jumpsIfSet = i.OpCode.Code == Code.Brtrue || i.OpCode.Code == Code.Brtrue_S, jumpsIfNot = i.OpCode.Code == Code.Brfalse || i.OpCode.Code == Code.Brfalse_S;
                    if (asks && (jumpsIfSet || jumpsIfNot))
                    {
                        open.Push(jumpsIfSet == value ? (Instruction)i.Operand : i.Next);
                        continue;
                    }
                    if (i.Operand is Instruction to) open.Push(to);
                    if (i.Operand is Instruction[] many) foreach (var one in many) open.Push(one);
                    if (i.OpCode.FlowControl != FlowControl.Branch && i.OpCode.FlowControl != FlowControl.Return && i.OpCode.FlowControl != FlowControl.Throw && i.Next != null) open.Push(i.Next);
                }
            }
            Run(start, 0);
            return clocks;
        }
    }
}

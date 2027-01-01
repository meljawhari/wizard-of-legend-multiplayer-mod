using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Is one of two outcomes taken by how late a word came? A guest took two touches of a missile for one because the host's word came a round trip after its own; the word has pictures of both
    // games in it, so that was right at 60 a second and wrong at 120 (O811). A copy struck because the news of the fall came one picture later (O810). So each method that decides by such a time
    // is a row of coverage/word-times.tsv, which says why both screens agree all the same.
    //   came    it asks how long ago something was that was written down as a word came
    //   since   it runs as a word comes, and asks how long ago something was
    //   trip    it asks for the round trip
    // Not found: a time that was put away in a list or given to a constructor, one that is handed on through a second method, and what waits for a word without looking at a clock (O810 was one).
    internal static class WhenItCame
    {
        private const string List = "coverage/word-times.tsv";

        private static readonly HashSet<string> Clocks = new HashSet<string>
        {
            "Time.get_time", "Time.get_unscaledTime", "Time.get_realtimeSinceStartup", "Time.get_fixedTime", "Stopwatch.GetTimestamp", "NetManager.NowMs", "NetManager.get_NowMs", "Environment.get_TickCount"
        };

        // What is known of a value: it has the clock in it, the round trip, and the fields that it was made of.
        private sealed class Known
        {
            internal bool Clock, Trip;
            internal HashSet<string> Fields = new HashSet<string>();

            internal static Known Of(IEnumerable<Known> parts)
            {
                var all = new Known();
                foreach (var part in parts)
                {
                    all.Clock |= part.Clock;
                    all.Trip |= part.Trip;
                    all.Fields.UnionWith(part.Fields);
                }
                return all;
            }
        }

        private sealed class Read
        {
            internal readonly HashSet<string> Asked = new HashSet<string>(); // fields that were compared with the clock
            internal readonly HashSet<string> Written = new HashSet<string>(); // fields that the clock was written to
            internal bool Trip;
        }

        private static readonly string[] Hows = { "old", "wait", "far", "one", "same" };

        internal static List<string> Faults(string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            if (!SeesItself()) return new List<string> { "PatchCheck no longer sees which method asks how late something is (WhenItCame.cs)" };
            var mod = Opened.Of(dll);
            var found = Found(mod);
            Console.WriteLine($"{found.Count} methods ask how late a word came, or for the round trip, before they decide");
            return Compare(found, File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList(), Builds.IsForTests(mod));
        }

        internal static List<string> Compare(IDictionary<string, string> found, List<string[]> rows, bool tests)
        {
            var known = new HashSet<string>(rows.Select(row => row[0] + " " + row.ElementAtOrDefault(1)));
            var faults = found.Where(one => !known.Contains(one.Key)).Select(one => $"{one.Key} decides by how late a word is ({(one.Value == "" ? "the round trip" : one.Value)}), and {List} does not say why the screens "
                + "agree. Never tell by it whether two things are one: let the word say it").ToList();
            foreach (string[] row in rows)
            {
                string name = $"{List}: {row[0]} {row.ElementAtOrDefault(1)}";
                if (row.Length != 4 || !Hows.Contains(row[2]) || row[3].Trim().Length < 12)
                {
                    faults.Add($"{name} needs four columns: kind, method, how ({string.Join("; ", Hows)}), why");
                    continue;
                }
                string why = row[3];
                bool isThere = found.ContainsKey(row[0] + " " + row[1]);
                if (Builds.ComesWith(ref why) != null && !isThere) continue;
                if (Builds.OfPlayers(why, tests, isThere) is string fault)
                {
                    if (fault != "") faults.Add($"{name} {fault}");
                }
                else if (!isThere) faults.Add($"{name} is not there any more, or no longer asks for it");
            }
            return faults;
        }

        // For the self-test: Decides asks how old something is, Moves only goes on by it.
        private static class LateSample
        {
            private static long _at;
            private static void Writes() => _at = System.Diagnostics.Stopwatch.GetTimestamp();
            private static int Decides(int one, int other)
            {
                long since = System.Diagnostics.Stopwatch.GetTimestamp() - _at;
                return since > 5 ? one : other;
            }
            private static long Moves(long way) => way * (System.Diagnostics.Stopwatch.GetTimestamp() - _at);
        }

        private static bool SeesItself()
        {
            var own = Opened.Of(typeof(WhenItCame).Assembly.Location).GetTypes().First(type => type.Name == nameof(LateSample)
                && type.DeclaringType.Name == nameof(WhenItCame)).Methods.Where(method => method.HasBody).ToDictionary(method => method.Name, Through);
            return own["Decides"].Asked.SequenceEqual(new[] { "LateSample._at" }) && own["Writes"].Written.SequenceEqual(new[] { "LateSample._at" }) && own["Moves"].Asked.Count == 0;
        }

        internal static SortedDictionary<string, string> Found(ModuleDefinition mod)
        {
            var reads = new Dictionary<MethodDefinition, Read>();
            foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods.Where(method => method.HasBody)) reads[method] = Through(method);
            var atWord = AtWord(mod);
            var came = new HashSet<string>(reads.Where(one => atWord.Contains(one.Key)).SelectMany(one => one.Value.Written));
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var one in reads)
            {
                string name = Searching.NameOf(one.Key);
                var old = one.Value.Asked.Where(came.Contains).ToArray();
                if (one.Value.Trip) found["trip " + name] = "";
                if (old.Length > 0) found["came " + name] = string.Join(" ", old);
                else if (one.Value.Asked.Count > 0 && atWord.Contains(one.Key)) found["since " + name] = string.Join(" ", one.Value.Asked.ToArray());
            }
            return found;
        }

        // The methods that run as a word comes: those that are given to NetManager.Handle, the one that hands the words out, and all of the mod that they call.
        private static HashSet<MethodDefinition> AtWord(ModuleDefinition mod)
        {
            var reached = new HashSet<MethodDefinition>();
            var next = new Queue<MethodDefinition>();
            void Go(object to)
            {
                if ((to as MethodReference)?.Resolve() is MethodDefinition method && method.Module == mod && method.HasBody && reached.Add(method)) next.Enqueue(method);
            }
            foreach (var method in mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                var code = method.Body.Instructions;
                if (code.Any(step => step.Operand is FieldReference field && field.Name == "_handlers") && code.Any(step => step.Operand is MethodReference called && called.Name == "Invoke")) Go(method);
                for (int i = 0; i < code.Count; i++)
                    if (code[i].Operand is MethodReference called && called.Name == "Handle" && called.DeclaringType.Name == "NetManager")
                        for (int k = i - 1; k >= 0 && k > i - 14; k--)
                            if (code[k].OpCode == OpCodes.Ldftn)
                            {
                                Go(code[k].Operand);
                                break;
                            }
            }
            while (next.Count > 0)
                foreach (var step in next.Dequeue().Body.Instructions)
                    if (step.Operand is MethodReference called && IsOfMod(called, mod)) Go(called);
            return reached;
        }

        private static bool IsOfMod(MethodReference called, ModuleDefinition mod) => called.DeclaringType.GetElementType().Scope == mod;

        // One look at the method from top to bottom, with what each value on the stack and in a local was made of.
        private static Read Through(MethodDefinition method)
        {
            var read = new Read();
            var stack = new List<Known>();
            var locals = new Dictionary<int, Known>();
            var held = new Dictionary<Instruction, List<Known>>(); // on the stack where a jump goes to
            Known Pop()
            {
                if (stack.Count == 0) return new Known();
                var top = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                return top;
            }
            void Ask(Known what)
            {
                if (what.Clock) read.Asked.UnionWith(what.Fields);
                read.Trip |= what.Trip;
            }
            bool fallsThrough = true;
            foreach (var step in method.Body.Instructions)
            {
                if (held.TryGetValue(step, out var was) && (!fallsThrough || was.Count == stack.Count))
                    stack = fallsThrough ? stack.Select((one, i) => Known.Of(new[] { one, was[i] })).ToList() : was.ToList();
                else if (!fallsThrough) stack.Clear();
                fallsThrough = true;
                var code = step.OpCode;
                if (step.Operand is MethodReference called && code.FlowControl == FlowControl.Call)
                {
                    int takes = called.Parameters.Count + (called.HasThis && code != OpCodes.Newobj ? 1 : 0);
                    var given = new List<Known>();
                    for (int i = 0; i < takes; i++) given.Add(Pop());
                    if (called.ReturnType.MetadataType == MetadataType.Void && code != OpCodes.Newobj) continue;
                    string name = called.DeclaringType.Name + "." + called.Name;
                    var made = Known.Of(given);
                    if (called.ReturnType.MetadataType == MetadataType.Boolean)
                    {
                        Ask(made);
                        made = new Known();
                    }
                    made.Clock |= Clocks.Contains(name);
                    made.Trip |= name == "NetManager.get_LastRttMs" || name.StartsWith("HostsWord.get_PatienceSec");
                    stack.Add(made);
                    continue;
                }
                var taken = new List<Known>();
                for (int i = Takes(step); i > 0; i--) taken.Add(Pop());
                if (step.Operand is Instruction to)
                {
                    if (code.FlowControl == FlowControl.Cond_Branch) foreach (var one in new[] { Known.Of(taken) }) Ask(one);
                    if (!held.ContainsKey(to)) held[to] = stack.ToList();
                    fallsThrough = code.FlowControl != FlowControl.Branch;
                    continue;
                }
                if (code.FlowControl == FlowControl.Return || code.FlowControl == FlowControl.Throw)
                {
                    fallsThrough = false;
                    continue;
                }
                if (code == OpCodes.Ceq || code == OpCodes.Cgt || code == OpCodes.Cgt_Un || code == OpCodes.Clt || code == OpCodes.Clt_Un)
                {
                    Ask(Known.Of(taken));
                    stack.Add(new Known());
                    continue;
                }
                if (step.Operand is FieldReference field)
                {
                    string name = field.DeclaringType.Name + "." + field.Name;
                    if (code == OpCodes.Stfld || code == OpCodes.Stsfld)
                    {
                        if (taken[0].Clock) read.Written.Add(name);
                    }
                    else stack.Add(new Known { Fields = IsNumber(field.FieldType) ? new HashSet<string> { name } : new HashSet<string>(), Trip = false });
                    continue;
                }
                int local = LocalOf(step);
                if (local >= 0)
                {
                    if (code.Name.StartsWith("stloc")) locals[local] = taken[0];
                    else stack.Add(locals.TryGetValue(local, out var there) ? there : new Known());
                    continue;
                }
                if (step.Operand is ParameterDefinition || code.Name.StartsWith("ldarg"))
                {
                    if (Puts(step) > 0) stack.Add(new Known { Clock = ParameterOf(method, step)?.Name == "now" });
                    continue;
                }
                var all = Known.Of(taken);
                for (int i = Puts(step); i > 0; i--) stack.Add(all);
            }
            return read;
        }

        private static bool IsNumber(TypeReference type) => type.MetadataType == MetadataType.Single || type.MetadataType == MetadataType.Double || type.MetadataType == MetadataType.Int64;

        private static ParameterDefinition ParameterOf(MethodDefinition method, Instruction step)
        {
            if (step.Operand is ParameterDefinition named) return named;
            if (!int.TryParse(step.OpCode.Name.Substring(step.OpCode.Name.Length - 1), out int at)) return null;
            if (method.HasThis) at--;
            return at >= 0 && at < method.Parameters.Count ? method.Parameters[at] : null;
        }

        private static int LocalOf(Instruction step)
        {
            if (step.Operand is VariableDefinition named) return named.Index;
            string name = step.OpCode.Name;
            return (name.StartsWith("ldloc.") || name.StartsWith("stloc.")) && int.TryParse(name.Substring(6), out int at) ? at : -1;
        }

        private static int Takes(Instruction step)
        {
            switch (step.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1:
                case StackBehaviour.Popi:
                case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1:
                case StackBehaviour.Popi_pop1:
                case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1:
                case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi:
                case StackBehaviour.Popref_popi_popi:
                case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8:
                case StackBehaviour.Popref_popi_popref: return 3;
                default: return 0;
            }
        }

        private static int Puts(Instruction step)
        {
            switch (step.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0:
                case StackBehaviour.Varpush: return 0;
                case StackBehaviour.Push1_push1: return 2;
                default: return 1;
            }
        }
    }
}

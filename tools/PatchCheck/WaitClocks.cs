using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // By which clock does a wait count? A death or a signature slows the time of the game down for 0.88 s, to a hundredth at first. A wait by the time of the game then
    // lasts up to 0.88 s longer: the own wizard, 1.8 units from the host's, was led there only 0.8 s after a dash that a blow had cut (O288). A wait by the real time runs
    // out while what it waits for has hardly moved, if that is something the other game does: it is slowed down too. Neither clock is right for all.
    // So each wait of coverage/patience.tsv has a row in coverage/wait-clocks.tsv: its clock, and why that does no harm in slow motion. The clock is compared with the ones
    // that the class reads, or is given by those who call it.
    // Not found: a wait whose class reads both clocks and that has the wrong one of them in its row; one that is given its time through two classes.
    internal static class WaitClocks
    {
        private const string List = "coverage/wait-clocks.tsv", Waits = "coverage/patience.tsv", Short = "coverage/short-times.tsv"; // kind, name, clock, why[, standstill]
        private static readonly string[] Clocks = { "game", "real", "none" };

        // A game that stands still uses up a wait by the real time in one frame, and what was waited for had no chance to come (O464). Longer waits have a part left after a stutter.
        internal const double ShortSec = 0.5;
        private const string PaidBack = "paid back";

        internal static List<string> Faults(Assembly mod, string dll)
        {
            if (!File.Exists(List) || !File.Exists(Waits)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var module = Opened.Of(dll);
            var waits = RowsOf(Waits);
            var faults = Compare(waits.Select(row => row[0] + " " + row.ElementAtOrDefault(1)).ToList(), RowsOf(List), Read(module));
            var lengths = waits.Where(row => row.Length > 2).ToDictionary(row => row[0] + " " + row[1], row => Patient.LengthOf(mod, row[2]));
            faults.AddRange(Standstills(RowsOf(List), wait => lengths.TryGetValue(wait, out double sec) ? sec : 0, PayingBack(module)));
            if (!File.Exists(Short)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + Short };
            var known = new HashSet<string>(waits.SelectMany(row => row.Skip(1).Take(2)));
            var classes = new HashSet<string>(waits.Where(row => row[0] == "length").Select(row => row[1].Split('.')[0]));
            faults.AddRange(Forgotten(Patient.Constants(mod).Where(one => classes.Contains(one.Key.Split('.')[0]) && one.Key.EndsWith("Sec") && one.Value <= ShortSec && !known.Contains(one.Key)).Select(one => one.Key).ToList(),
                RowsOf(Short), Builds.IsForTests(module)));
            return faults;
        }

        internal static List<string> Forgotten(ICollection<string> found, List<string[]> rows, bool tests)
        {
            var faults = found.Where(name => !rows.Any(row => row[0] == name)).Select(name => $"{name}: a wait? Then it needs a row in {Waits}. If not, say so in {Short}").ToList();
            faults.AddRange(rows.Where(row => row.Length != 2 || row[1].Trim().Length < 5).Select(row => $"{Short}: {row[0]} needs its reason"));
            if (tests) faults.AddRange(rows.Where(row => !found.Contains(row[0])).Select(row => $"{Short}: {row[0]} is not there any more, or is a wait in {Waits}"));
            return faults;
        }

        /// <param name="paying">The classes whose code, or whose callers', gives a wait back what a long frame took.</param>
        internal static List<string> Standstills(List<string[]> rows, Func<string, double> lengthOf, ICollection<string> paying)
        {
            var faults = new List<string>();
            foreach (var row in rows.Where(row => row.Length >= 4 && row[2] == "real"))
            {
                string wait = row[0] + " " + row[1], name = $"{List}: {wait}", said = (row.ElementAtOrDefault(4) ?? "").Trim();
                double sec = lengthOf(wait);
                if (sec <= 0 || sec > ShortSec) continue;
                if (said.Length < 5) faults.Add($"{name} is {sec} s by the real time, and a game that stood still uses that up in one frame: say \"{PaidBack}\" in a fifth column (PlayedTime.Waited), or why it does no harm");
                else if (said == PaidBack && !paying.Contains(row[1].Split('.')[0])) faults.Add($"{name} says \"{PaidBack}\", and neither it nor who calls it asks PlayedTime");
            }
            return faults;
        }

        // By the method: whoever asks PlayedTime there, and all that it calls there.
        private static HashSet<string> PayingBack(ModuleDefinition module)
        {
            var paying = new HashSet<string>();
            foreach (var type in module.GetTypes().Where(type => !Growing.ForTests(type) && type.Name != "PlayedTime"))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    var called = method.Body.Instructions.Select(step => step.Operand as MethodReference).Where(to => to != null).ToList();
                    if (!called.Any(to => to.DeclaringType.Name == "PlayedTime" && to.Name == "Waited" || to.Name == "get_PlayedNow")) continue;
                    foreach (var one in called.Select(to => to.DeclaringType).Concat(new TypeReference[] { type }))
                    {
                        var outer = one;
                        while (outer.DeclaringType != null) outer = outer.DeclaringType;
                        paying.Add(outer.Name);
                    }
                }
            return paying;
        }

        private static List<string[]> RowsOf(string file) => File.ReadAllLines(file).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();

        /// <param name="read">By class: the clocks that it reads or is given.</param>
        internal static List<string> Compare(ICollection<string> waits, List<string[]> rows, IDictionary<string, HashSet<string>> read)
        {
            var known = new HashSet<string>(rows.Select(row => row[0] + " " + row.ElementAtOrDefault(1)));
            var faults = waits.Where(wait => !known.Contains(wait)).Select(wait => $"{wait}: say in {List} whether it counts by the time of the game or by the real time, and why that does no harm in slow motion").ToList();
            foreach (var row in rows)
            {
                string name = $"{List}: {row[0]} {row.ElementAtOrDefault(1)}", why = row.ElementAtOrDefault(3) ?? "";
                string? package = Builds.ComesWith(ref why);
                if (row.Length != 4 && row.Length != 5 || !Clocks.Contains(row[2]) || why.Trim().Length < 5) faults.Add($"{name} needs four columns: kind, name, clock ({string.Join(", ", Clocks)}), why that does no harm in slow motion");
                else if (!waits.Contains(row[0] + " " + row[1]))
                {
                    if (package == null) faults.Add($"{name} is not in {Waits} any more");
                }
                else if (row[2] != "none" && read.TryGetValue(row[1].Split('.')[0], out var clocks) && clocks.Count > 0 && !clocks.Contains(row[2]))
                    faults.Add($"{name} says \"{row[2]}\", and the code goes by \"{string.Join(", ", clocks.ToArray())}\"");
            }
            return faults;
        }

        internal static Dictionary<string, HashSet<string>> Read(ModuleDefinition module)
        {
            var read = new Dictionary<string, HashSet<string>>();
            void Add(TypeReference type, string? clock)
            {
                if (clock == null) return;
                while (type.DeclaringType != null) type = type.DeclaringType;
                if (!read.TryGetValue(type.Name, out var all)) read[type.Name] = all = new HashSet<string>();
                all.Add(clock);
            }
            foreach (var type in module.GetTypes().Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called)
                        {
                            Add(type, ClockOf(called));
                            if (called.DeclaringType.Scope == type.Scope && called.HasParameters)
                                foreach (var given in GivenTo(step, called)) Add(called.DeclaringType, given);
                        }
            return read;
        }

        private static string? ClockOf(MethodReference called) => called.DeclaringType.FullName != "UnityEngine.Time" ? null
            : called.Name == "get_time" || called.Name == "get_deltaTime" || called.Name == "get_fixedTime" ? "game"
            : called.Name == "get_unscaledTime" || called.Name == "get_realtimeSinceStartup" || called.Name == "get_unscaledDeltaTime" ? "real" : null;

        // The steps that make what the call is given, up to the first that branches.
        private static IEnumerable<string> GivenTo(Instruction call, MethodReference called)
        {
            int missing = called.Parameters.Count;
            for (var step = call.Previous; step != null && missing > 0; step = step.Previous)
            {
                if (step.OpCode.FlowControl != FlowControl.Next && step.OpCode.FlowControl != FlowControl.Call) yield break;
                if (step.Operand is MethodReference made && ClockOf(made) is string clock) yield return clock;
                missing += Takes(step) - Leaves(step);
            }
        }

        internal static int Leaves(Instruction step)
        {
            if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call) return step.OpCode.Code == Code.Newobj || called.ReturnType.FullName != "System.Void" ? 1 : 0;
            switch (step.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                default: return 1;
            }
        }

        internal static int Takes(Instruction step)
        {
            if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call)
                return called.Parameters.Count + (called.HasThis && step.OpCode.Code != Code.Newobj ? 1 : 0);
            switch (step.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                default: return 3;
            }
        }
    }
}

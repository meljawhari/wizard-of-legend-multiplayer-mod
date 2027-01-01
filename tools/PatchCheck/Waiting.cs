using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // A wait that nothing ends leaves a player standing there for good (ISSUES 86, 114, 164, 289, 290, 307). So each wait of the mod is in
    // coverage/waits.tsv, with the constant that ends it, or with "-" and what ends it for certain. A wait is here:
    //   step   a prefix that can hold back what the game does again and again (Update, or a step of a coroutine)
    //   flag   a method that writes one of the game's own flags by which an arcana or an attack goes on or stays (Flags), unless it only sets it: what is written may be "not yet", for good
    //          (spells-water 2026-12-30_06-33-00: HoldTells wrote "not let go" for as long as a word stood)
    //   loop   a coroutine of the mod
    //   block  a method that stops its thread
    //   note   a static field whose name says that something waits in it. EarlyNews and the like have their limit built in
    // What only tests wait for is marked "Debug only: " (Builds.cs).
    // A wait with a constant, or for something of the host, also says what happens if that comes late, twice or never ("one frame" if it
    // cannot), and with a constant which test plays "late", or why none does (NoAnswer).
    // Not found: a wait in the fields of an object, or one with another kind of name.
    internal static class Waiting
    {
        private const string List = "coverage/waits.tsv"; // kind, name, constant or -, words
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static readonly string[] Again = { "Update", "FixedUpdate", "LateUpdate", "MoveNext" };
        private static readonly string[] Blocks = { "Thread.Sleep", "Thread.Join", "WaitHandle.WaitOne", "Monitor.Wait" };
        private static readonly string[] Flags = { "holdReleased", "skillExecuted", "attackExecuted", "atkCompleted", "attackCompleted", "exitState" };
        private static readonly string[] Limited = { "EarlyNews`1", "HeldForId`1", "LaterList`1", "RepeatedNews", "HitNews", "HeldHits" };
        private static readonly Regex Waits = new Regex("^_?(wait|pending|asked|asking|held|owed|awaits|awaiting|news|late|hold|early|toCreate|unfinished)|(Wait|Pending|Asked|Held|Owed|News|Late|Hold|Early|Waiting|Holds|Waits)s?$");

        internal static List<string> Faults(Assembly mod, string dll, Harmony harmony)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = new Dictionary<string, string[]>();
            foreach (string line in File.ReadAllLines(List).Where(line => line != "" && line[0] != '#'))
            {
                string[] row = line.Split('\t');
                rows[row[0] + " " + row[1]] = row;
            }
            var faults = Compare(Found(mod, dll, harmony), rows, limit => LimitOf(mod, limit), Builds.IsForTests(mod));
            var scenarios = Directory.GetFiles("WolMultiplayer/AutoTest", "*.cs");
            faults.AddRange(rows.Select(row => NoAnswer(row.Value, test => Exists(test, scenarios)) is string fault ? $"{List}: {row.Key} {fault}" : null).Where(fault => fault != null)!);
            return faults;
        }

        /// <summary>Null: the row answers what it has to.</summary>
        internal static string? NoAnswer(string[] row, Func<string, bool> exists)
        {
            if (row.Length < 4 || row[3].StartsWith("never:") || row[3].StartsWith("no wait:") || row[3].StartsWith("Debug only")) return null;
            if (row[2] == "-" && !row[3].Contains("the host's")) return null;
            if (row.Length < 5 || row[4] != "one frame" && !(row[4].Contains("late=") && row[4].Contains("twice=") && row[4].Contains("never=")))
                return "needs what happens if it comes late, twice and never (late=...; twice=...; never=..., or one frame)";
            if (row[2] == "-" || row[4] == "one frame") return null;
            if (row.Length < 6) return "needs the test that plays it late, or none: why";
            if (row[5].StartsWith("none: ")) return row[5].Length >= 20 ? null : "needs a reason why no test plays it late";
            return exists(row[5]) ? null : "names a test that is not there: " + row[5];
        }

        // "XTests.Method" of the unit tests, or "scenario: name" of the game's.
        private static bool Exists(string test, string[] scenarios)
        {
            if (test.StartsWith("scenario: ")) return scenarios.Any(file => File.ReadAllText(file).Contains($"[Scenario(\"{test.Substring(10)}\""));
            string[] parts = test.Split('.');
            string path = $"WolMultiplayer.Tests/tests/{parts[0]}.cs";
            return parts.Length == 2 && File.Exists(path) && File.ReadAllText(path).Contains($" {parts[1]}()");
        }

        internal static List<string> Compare(ICollection<string> found, IDictionary<string, string[]> rows, Func<string, double> limitOf, bool tests)
        {
            var faults = found.Where(wait => !rows.ContainsKey(wait)).Select(wait => $"{wait} waits, and {List} does not say until when").ToList();
            foreach (var row in rows)
                if (row.Value.Length >= 4 && Builds.OfPlayers(row.Value[3], tests, found.Contains(row.Key)) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {row.Key} {fault}");
                }
                else if (!found.Contains(row.Key)) faults.Add($"{List}: {row.Key} is not there any more");
                else if (row.Value.Length < 4 || row.Value[3].Trim().Length < 10) faults.Add($"{List}: {row.Key} needs its limit or -, and what happens then");
                else if (row.Value[2] != "-" && !(limitOf(row.Value[2]) > 0)) faults.Add($"{List}: {row.Key}: there is no limit {row.Value[2]}");
            return faults;
        }

        private static HashSet<string> Found(Assembly mod, string dll, Harmony harmony)
        {
            var found = new HashSet<string>();
            foreach (var method in harmony.GetPatchedMethods().Where(method => Again.Contains(method.Name)))
                foreach (var prefix in Harmony.GetPatchInfo(method).Prefixes.Where(one => one.PatchMethod.ReturnType == typeof(bool)))
                    found.Add($"step {prefix.PatchMethod.DeclaringType.Name}.{prefix.PatchMethod.Name}");

            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
            {
                string space = type.Namespace ?? "";
                if (space.Contains("AutoTest") || space.Contains("Diagnostics")) continue;
                foreach (var field in type.GetFields(All).Where(field => field.IsStatic && !field.IsLiteral && Waits.IsMatch(field.Name) && !field.Name.EndsWith("Since") && KeepsSomething(field.FieldType)))
                    found.Add($"note {type.Name}.{field.Name}");
            }
            var module = Opened.Of(dll);
            foreach (var type in module.GetTypes().Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    if (method.Name == "MoveNext" && type.Interfaces.Any(one => one.InterfaceType.FullName == "System.Collections.IEnumerator")
                        && !type.Interfaces.Any(one => one.InterfaceType.FullName == "System.Collections.IEnumerable")) found.Add("loop " + Searching.NameOf(method));
                    if (method.Body.Instructions.Any(step => step.OpCode == Mono.Cecil.Cil.OpCodes.Stfld && step.Operand is FieldReference flag && Flags.Contains(flag.Name)
                        && flag.DeclaringType.Scope.Name.StartsWith("Assembly-CSharp") && step.Previous.OpCode != Mono.Cecil.Cil.OpCodes.Ldc_I4_1)) found.Add("flag " + Searching.NameOf(method));
                    if (method.Body.Instructions.Any(step => step.Operand is MethodReference called && Blocks.Contains(called.DeclaringType.Name + "." + called.Name)))
                        found.Add("block " + Searching.NameOf(method));
                }
            return found;
        }

        // A number or a time is itself a limit, and what finds a member of the game waits for nothing.
        private static bool KeepsSomething(Type type) =>
            (type == typeof(bool) || !type.IsPrimitive && !type.IsEnum && type != typeof(float[])) && !typeof(MemberInfo).IsAssignableFrom(type) && !typeof(Delegate).IsAssignableFrom(type)
            && !Limited.Contains(type.Name);

        private static double LimitOf(Assembly mod, string name)
        {
            int dot = name.IndexOf('.');
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
                if (dot > 0 && type.Name == name.Substring(0, dot) && type.GetField(name.Substring(dot + 1), All) is FieldInfo field && field.IsLiteral)
                    return Convert.ToDouble(field.GetRawConstantValue());
            return 0;
        }
    }
}

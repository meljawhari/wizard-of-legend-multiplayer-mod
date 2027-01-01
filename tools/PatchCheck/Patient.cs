using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // How long is a wait, and why so long? A guest's Wind Falcons waited 0.15 s and the round trip for the host's word. Their player's game had stuttered at the press, so
    // they were 0.16 s ahead, gave up just before the word came, and turned beside the host's (helpers-1 2026-12-29_19-34-44). Knights, archers, volleys and steps had
    // the same 0.15 s. So each length of a wait is a row of coverage/patience.tsv:
    //   length  a constant whose name says that something waits so long
    //   trip    a method that reckons with the round trip, by itself or through HostsWord
    // What waits for the word about its own player's doing has to outlast a stutter at the press and two pictures, or says "shorter: " and why that does no harm.
    // By which clock it counts: wait-clocks.tsv (WaitClocks.cs).
    // waits.tsv asks something else: what ends a wait, and what if the word is late, twice or never.
    // Not found: a length in a constant with another kind of name that does not reckon with the round trip, or a bare number in the code.
    internal static class Patient
    {
        private const string List = "coverage/patience.tsv"; // kind, name, constant, whose, meanwhile, after, why
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private const double Stutter = 0.16, Pictures = 2 / 60.0, Trip = 0.1; // seconds
        private static readonly Regex Lengths = new Regex("(Wait|Waits|Hold|Patience|Late|Later|Longest|Doubt|Answer)(Limit)?Sec$|^LongestAgo$", RegexOptions.IgnoreCase);
        private static readonly string[] Reckons = { "NetManager.get_LastRttMs", "HostsWord.get_PatienceSec", "HostsWord.IsAwaited" };
        private static readonly string[] Whose = { "own", "own, no trip", "player", "copy", "early", "other" };

        internal static List<string> Faults(Assembly mod, string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            return Compare(Found(mod, dll), rows, name => LengthOf(mod, name), Builds.IsForTests(mod));
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, Func<string, double> lengthOf, bool tests)
        {
            var known = new HashSet<string>(rows.Select(row => row[0] + " " + row.ElementAtOrDefault(1)));
            var faults = found.Where(one => !known.Contains(one)).OrderBy(one => one).Select(one => $"{one} is the length of a wait, and {List} does not say why it is so long").ToList();
            foreach (string[] row in rows)
            {
                string name = $"{List}: {row[0]} {row.ElementAtOrDefault(1)}";
                if (row.Length != 7 || !Whose.Contains(row[3]) || row.Skip(4).Any(cell => cell.Trim().Length < 5))
                {
                    faults.Add($"{name} needs seven columns: kind, name, constant, whose ({string.Join("; ", Whose)}), what is seen meanwhile, what happens after it, why so long");
                    continue;
                }
                string why = row[6];
                if (Builds.ComesWith(ref why) != null && !found.Contains(row[0] + " " + row[1])) continue;
                if (Builds.OfPlayers(why, tests, found.Contains(row[0] + " " + row[1])) is string fault)
                {
                    if (fault != "") faults.Add($"{name} {fault}");
                    continue;
                }
                // One with another kind of name is a wait because somebody has said so here (short-times.tsv asks for that).
                bool isThere = found.Contains(row[0] + " " + row[1]) || row[0] == "length" && row[1] == row[2] && lengthOf(row[2]) > 0;
                if (!isThere) faults.Add($"{name} is not there any more");
                else if (row[2] == "-" ? row[0] == "length" || LeastOf(row[3]) > 0 : !(lengthOf(row[2]) > 0)) faults.Add($"{name}: there is no length {row[2]}");
                else if (row[2] != "-" && lengthOf(row[2]) < LeastOf(row[3]) && !why.StartsWith("shorter: ", StringComparison.Ordinal))
                    faults.Add($"{name}: {lengthOf(row[2])} s do not outlast a stutter of {Stutter} s at the press. Take AwaitWord.Patience, or say \"shorter: \" and why that does no harm");
            }
            return faults;
        }

        // The round trip comes on top of the length, but for "no trip".
        private static double LeastOf(string whose) =>
            whose == "own" || whose == "player" ? Stutter + Pictures : whose == "own, no trip" ? Stutter + Pictures + Trip : 0;

        private static bool IsOfTests(string space) => space.Contains("AutoTest") || space.Contains("Diagnostics");

        private static HashSet<string> Found(Assembly mod, string dll)
        {
            var found = new HashSet<string>();
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
                if (!IsOfTests(type.Namespace ?? ""))
                    foreach (var field in type.GetFields(All).Where(field => field.IsLiteral && field.FieldType == typeof(float) && Lengths.IsMatch(field.Name))) found.Add($"length {type.Name}.{field.Name}");
            var module = Opened.Of(dll);
            foreach (var type in module.GetTypes().Where(type => !Growing.ForTests(type) && type.Name != "NetManager" && type.Name != "InputRelayStats"))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                    if (method.Body.Instructions.Any(step => step.Operand is MethodReference called && Reckons.Contains(called.DeclaringType.Name + "." + called.Name)))
                        found.Add("trip " + Searching.NameOf(method));
            return found;
        }

        /// <summary>Every constant with a fraction, by class and name.</summary>
        internal static Dictionary<string, double> Constants(Assembly mod)
        {
            var all = new Dictionary<string, double>();
            foreach (var type in AccessTools.GetTypesFromAssembly(mod).Where(type => !IsOfTests(type.Namespace ?? "")))
                foreach (var field in type.GetFields(All).Where(field => field.IsLiteral && field.FieldType == typeof(float))) all[type.Name + "." + field.Name] = Convert.ToDouble(field.GetRawConstantValue());
            return all;
        }

        internal static double LengthOf(Assembly mod, string name)
        {
            int dot = name.IndexOf('.');
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
                if (dot > 0 && type.Name == name.Substring(0, dot) && type.GetField(name.Substring(dot + 1), All) is FieldInfo field && field.IsLiteral)
                    return Convert.ToDouble(field.GetRawConstantValue());
            return 0;
        }
    }
}

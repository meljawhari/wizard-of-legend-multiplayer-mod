using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WolMultiplayer.PatchMarks
{
    // The marks of all runs together, and what is missing among them.
    internal static class Idle
    {
        internal const string Answers = "coverage/never-did.tsv"; // method, reason

        internal static int Print(string runs, string since)
        {
            string lists = Path.Combine(Path.Combine(runs, "build"), "marks");
            var names = Directory.Exists(lists) ? Directory.GetFiles(lists, "*.txt").ToDictionary(Path.GetFileNameWithoutExtension, file => File.ReadAllText(file).Split('\n')) : new Dictionary<string, string[]>();
            var reached = new HashSet<string>();
            string? newest = null;
            int games = 0, unknown = 0;
            var answers = File.Exists(Answers) ? File.ReadAllLines(Answers).Where(row => row != "" && row[0] != '#').ToDictionary(row => row.Split('\t')[0], row => row) : new Dictionary<string, string>();
            var did = answers.Keys.ToDictionary(one => one, one => new List<string>()); // the tests in which one with a reason did what it is for, each time
            foreach (string run in Directory.GetDirectories(runs).OrderBy(When, StringComparer.Ordinal))
            {
                if (string.CompareOrdinal(When(run), since) < 0) continue;
                foreach (string kept in Directory.GetDirectories(run, "recordings_*"))
                {
                    string file = Path.Combine(kept, "patch-marks.txt");
                    if (!File.Exists(file)) continue;
                    string[] line = File.ReadAllText(file).Split('\t');
                    string id = line[0].Split(' ')[0];
                    if (!names.TryGetValue(id, out var places)) { unknown++; continue; }
                    byte[] marks = Convert.FromBase64String(line[1]);
                    Take(places, marks, reached);
                    foreach (string one in Busy(places, marks, answers)) did[one].Add(Scenario(run));
                    newest = id;
                    games++;
                }
            }
            if (unknown > 0) Console.WriteLine($"{unknown} games left out: the list of their build is not in {lists}");
            if (newest == null) { Console.WriteLine("no run with marks"); return 2; }
            var idle = Find(names[newest], reached);
            foreach (var kind in idle.Where(one => !answers.ContainsKey(one.Key)).GroupBy(one => one.Value).OrderBy(kind => kind.Key))
            {
                Console.WriteLine($"\n{kind.Key} ({kind.Count()}):");
                foreach (var one in kind.OrderBy(one => one.Key)) Console.WriteLine("  " + one.Key);
            }
            foreach (string old in answers.Keys.Where(one => idle.All(found => found.Key != one))) Console.WriteLine($"{Answers}: {old} {Judge(names[newest].Any(place => Method(place) == old), did[old], games)}");
            Console.WriteLine($"\n{games} games, {names[newest].Select(Method).Distinct().Count()} patches, {idle.Count} with something that never happened, {idle.Count(one => answers.ContainsKey(one.Key))} of them with a reason");
            foreach (var untested in Untested(idle, answers)) Console.WriteLine($"  no test makes it: {untested}");
            return Unexplained(idle, answers).Count == 0 ? 0 : 1;
        }

        private const string NoTest = "no test: "; // begins the reason of what can happen, though no test makes it

        /// <summary>What stops the gate: nobody said why it is right that these never did anything.</summary>
        internal static List<string> Unexplained(List<KeyValuePair<string, string>> idle, Dictionary<string, string> answers) =>
            idle.Select(one => one.Key).Where(one => !answers.TryGetValue(one, out string row) || row.Split('\t').Skip(1).All(reason => reason.Trim() == "")).ToList();

        internal static List<string> Untested(List<KeyValuePair<string, string>> idle, Dictionary<string, string> answers) =>
            idle.Where(one => answers.TryGetValue(one.Key, out string row) && row.Contains("\t" + NoTest)).Select(one => answers[one.Key].Replace("\t" + NoTest, ": ")).ToList();

        /// <summary>
        /// Those with a reason that did in this one game what they are for. A row that luck has reached must stay: SessionLoadout.SavePrefix did in 1 game of 2794, and without its row
        /// a final round without that luck stops at the gate (30 Dec, four of the five rows that the gate said to take off).
        /// </summary>
        internal static IEnumerable<string> Busy(string[] places, byte[] marks, Dictionary<string, string> answers)
        {
            var own = new HashSet<string>();
            var some = places.Select(one => answers.ContainsKey(Method(one)) ? one : "").ToArray();
            Take(some, marks, own);
            some = some.Where(one => one != "").ToArray();
            var idle = Find(some, own).Select(one => one.Key).ToList();
            return some.Select(Method).Distinct().Where(one => !idle.Contains(one));
        }

        internal static string Judge(bool isThere, List<string> tests, int games) => !isThere ? "is gone: take it off"
            : $"does something now, all of it in {tests.Count} of {games} games ({(tests.Count == 0 ? "never in one" : string.Join(", ", tests.Distinct().Take(5).ToArray()))}): take it off only if a test makes it every time";

        // 2026-12-30_19-21-06_L1_late-join-replay, and late-join-replay_2026-12-30_19-21-06_L1.
        private static string Scenario(string run) => System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(run), @"_?\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d(_L\d+)?_?", "");

        // scenario_2026-12-28_11-13-44_L1: from the date on.
        private static string When(string run)
        {
            string name = Path.GetFileName(run);
            var at = System.Text.RegularExpressions.Regex.Match(name, @"\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d");
            return at.Success ? at.Value : "";
        }

        private static string Method(string place) => place.Split('|')[0];
        private static string Kind(string place) => place.Split('|')[2];

        // Without the line: a change above it must not count as another place.
        private static string Key(string place) => Method(place) + "|" + Kind(place);

        internal static void Take(string[] places, byte[] did, HashSet<string> reached)
        {
            for (int i = 0; i < places.Length && i < did.Length; i++)
                if (did[i] != 0 && places[i] != "") reached.Add(Key(places[i]));
        }

        internal static List<KeyValuePair<string, string>> Find(string[] places, HashSet<string> reached)
        {
            var found = new List<KeyValuePair<string, string>>();
            foreach (var method in places.GroupBy(Method))
            {
                bool Never(string kind) => method.Any(one => Kind(one).Split('.')[0] == kind) && method.Where(one => Kind(one).Split('.')[0] == kind).All(one => !reached.Contains(Key(one)));
                void Add(string what) => found.Add(new KeyValuePair<string, string>(method.Key, what));
                if (Never("ran")) Add("1 never called");
                else if (Never("sets")) Add("2 called, and never changed the result");
                else if (Never("false")) Add("3 called, and never said false (a prefix: never held the game's method back)");
                else if (Never("acts") && method.All(one => Kind(one) != "acts-always" && Kind(one).Split('.')[0] != "sets")) Add("4 called, and never came past its conditions");
                else if (Never("true")) Add("5 called, and never said true (a prefix: the game's method never ran)");
            }
            return found;
        }
    }
}

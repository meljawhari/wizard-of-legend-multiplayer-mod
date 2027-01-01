using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // A list of the mod that knows things by a plain number: can an old entry be taken for a new thing with the same number? What enemies make has numbers that come from one byte, which counts the
    // enemy's states, and after 256 of them they are the same again. Three lists kept such numbers until the next floor (O730: ArrowBalls, BoltTouches, ThrowLanding). So each list whose key is
    // a number and that keeps no time beside it has a row in coverage/ageless.tsv: what the number is, and why an old one does no harm. RecentWords and EarlyNews keep the time.
    internal static class Ageless
    {
        private const string List = "coverage/ageless.tsv"; // Class.field, what the number is, why an old one does no harm
        private static readonly string[] Kinds = { "seed", "press", "id", "unity", "slot", "place", "value" };
        private static readonly string[] Safe = { "taken out", "does no harm" };
        private static readonly string[] Numbers = { "System.Byte", "System.SByte", "System.Int16", "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64" };

        internal static List<string> Faults(string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var faults = new List<string>();
            var mod = Opened.Of(dll);
            bool tests = Builds.IsForTests(mod);
            var found = new Dictionary<string, FieldDefinition>();
            foreach (var type in mod.GetTypes().Where(t => !Growing.ForTests(t) && t.Name.IndexOf('<') < 0))
                foreach (var field in type.Fields.Where(f => f.Name.IndexOf('<') < 0 && IsByNumber(f.FieldType) && !KeepsTheTime(f.FieldType)))
                    found[type.Name + "." + field.Name] = field;

            var rows = File.ReadAllLines(List).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in rows.Where(r => r.Length != 3 || !Kinds.Contains(r[1]) || r[2].Length < 10)) faults.Add($"{List}: {row[0]} needs three parts: the list, what its number is ({string.Join(", ", Kinds)}), and why an old one does no harm");
            faults.AddRange(rows.GroupBy(r => r[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            var known = new HashSet<string>(rows.Select(r => r[0]));
            foreach (string name in found.Keys.Where(n => !known.Contains(n)))
                faults.Add($"{name} knows things by a number and does not say when that is over. If the number comes from an attack (AttackDice.SeedOf), it comes round after 256 states: take RecentWords. Else say in {List} what the number is");
            // Players' builds do not have all of them.
            if (tests) faults.AddRange(known.Where(n => !found.ContainsKey(n)).Select(n => $"{List}: {n} is no such list any more"));
            foreach (var row in rows.Where(r => r.Length == 3 && r[1] == "seed" && !Safe.Any(s => r[2].StartsWith(s, StringComparison.Ordinal))))
                faults.Add($"{row[0]} keeps numbers that come round after 256 states of an enemy, without the time: take RecentWords, or begin its reason with \"taken out\" (say what takes each one out at once) or \"does no harm\" (say what an old one can do at most)");
            if (found.Count < 40) faults.Add($"only {found.Count} lists by number found: Ageless.cs does not see them any more");
            return faults;
        }

        private static bool IsByNumber(TypeReference type) =>
            type is GenericInstanceType generic && generic.Namespace.StartsWith("System.Collections", StringComparison.Ordinal) && Numbers.Contains(generic.GenericArguments[0].FullName);

        private static readonly string[] Times = { "At", "Until", "Since", "Sec", "Ms", "Time", "When", "Last" };

        // A float beside each number, or something of the mod with a time in it.
        private static bool KeepsTheTime(TypeReference type)
        {
            var parts = ((GenericInstanceType)type).GenericArguments;
            if (parts.Count < 2) return false;
            if (parts[1].FullName == "System.Single") return true;
            return parts[1].GetElementType() is TypeDefinition its && its.Fields.Any(f => Times.Any(t => f.Name.EndsWith(t, StringComparison.Ordinal)));
        }
    }
}

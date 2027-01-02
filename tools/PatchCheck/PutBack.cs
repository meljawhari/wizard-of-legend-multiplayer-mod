using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The spell sweep puts its targets back before each cast, 10 units in one frame, and a guest sees that up to 0.1 s later. Whatever an arcana left in the air and then picks or follows somebody goes
    // for him at the old place on one screen and at the new one on the other. That was found for one kind at a time (Volt Splinter, Magnetic Sphere, homing missiles). So each kind of the game that
    // looks for somebody by itself, as HelperPlaces.cs finds them, has a row in coverage/put-back.tsv: the sweep waits for it (SpellSweepPlan.Lasts names it), or why it need not.
    internal static class PutBack
    {
        private const string List = "put-back.tsv", Plan = "SpellSweepPlan.cs", Waits = "waits", Need = "need not";

        internal static List<string> Faults(string dll, string managed)
        {
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            if (root == null) return new List<string> { "no folder named coverage above " + dll };
            string file = Path.Combine(Path.Combine(root, "coverage"), List), plan = Path.Combine(Path.Combine(Path.Combine(root, "WolMultiplayer"), "AutoTest"), Plan);
            if (!File.Exists(file) || !File.Exists(plan)) return new List<string> { $"coverage/{List} or {Plan} is gone" };
            var kinds = HelperPlaces.Hunters(managed);
            if (!kinds.Contains("HomingMissile") || !kinds.Contains("FlameSeeker")) return new List<string> { "tools/PatchCheck/PutBack.cs does not find homing missiles or seekers in the game: it looks for the wrong thing" };
            return Compare(kinds, File.ReadAllLines(file), File.ReadAllText(plan));
        }

        /// <summary>null, or what this check would overlook.</summary>
        internal static string? FindsFaults()
        {
            List<string> Of(string row, string plan = "{ \"UseOrb\", \"Orb\" }") => Compare(new[] { "Orb" }, new[] { "# Orb", row }, plan);
            if (Of("Orb\twaits\tpicks anew").Count != 0 || Of("Orb\tneed not\tstands still").Count != 0) return "that one that hunts has its row in put-back.tsv";
            if (Of("").Count != 1) return "one that hunts without a row in put-back.tsv";
            if (Of("Orb\twaits\tpicks anew", "").Count != 1) return "one that the sweep is said to wait for, and its plan does not name it";
            if (Of("Orb\tneed not\t").Count != 1 || Of("Orb\tperhaps\tx").Count != 1) return "a row in put-back.tsv without an answer or a reason";
            return Compare(new string[0], new[] { "Orb\tneed not\tx" }, "").Count == 1 ? null : "a row in put-back.tsv for a kind that does not hunt";
        }

        private static List<string> Compare(ICollection<string> kinds, IEnumerable<string> lines, string plan)
        {
            var faults = new List<string>();
            var rows = lines.Where(line => line.Trim() != "" && !line.StartsWith("#")).Select(line => line.Split('\t')).ToList();
            foreach (string kind in kinds.Where(kind => rows.All(row => row[0] != kind)))
                faults.Add($"coverage/{List}: {kind} looks for somebody by itself, and nothing says whether the spell sweep waits for it before it puts the targets back");
            foreach (var row in rows)
            {
                if (!kinds.Contains(row[0])) faults.Add($"coverage/{List}: {row[0]} is no kind of the game that looks for somebody");
                else if (row.Length != 3 || row[1] != Waits && row[1] != Need || row[2].Trim() == "") faults.Add($"coverage/{List}: {row[0]} needs \"{Waits}\" or \"{Need}\", and a reason");
                else if (row[1] == Waits && !plan.Contains("\"" + row[0] + "\"")) faults.Add($"coverage/{List}: {row[0]} is said to be waited for, and {Plan} does not name it");
            }
            foreach (var twice in rows.GroupBy(row => row[0]).Where(group => group.Count() > 1)) faults.Add($"coverage/{List}: {twice.Key} has {twice.Count()} rows");
            return faults;
        }
    }
}

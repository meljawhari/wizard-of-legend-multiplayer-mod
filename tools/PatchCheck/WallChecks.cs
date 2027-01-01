using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Rings and volleys that leave out a place where a wall stands: each screen looks for itself, and at a wall one has a thing more (BoulderRing, WallGaps). Every method of the game
    // that asks whether a place is free is in coverage/wall-checks.tsv with what comes of it. How far the way is free is another question: coverage/aims.tsv.
    internal static class WallChecks
    {
        private const string List = "coverage/wall-checks.tsv"; // method, answer, where or why
        private static readonly string[] Answers = { "handled", "same", "harmless" };
        private static readonly string[] Asks = { "Globals.CheckCircle", "Globals.CheckLine", "Physics2D.OverlapPoint", "Physics2D.OverlapPointNonAlloc" };

        internal static List<string> Faults(string managed)
        {
            var faults = new List<string>();
            var rows = new HashSet<string>();
            string root = Root();
            foreach (string line in File.ReadAllLines(Path.Combine(root, List)).Where(line => line != "" && line[0] != '#'))
            {
                string[] row = line.Split('\t');
                if (row.Length != 3 || Array.IndexOf(Answers, row[1]) < 0 || row[2].Trim() == "") faults.Add($"{List}: {row[0]} needs an answer and a reason");
                else if (row[1] == "handled" && !File.Exists(Path.Combine(Path.Combine(root, "WolMultiplayer"), row[2].Split(':', ',')[0]))) faults.Add($"{List}: {row[0]}: there is no file {row[2].Split(':', ',')[0]}");
                if (!rows.Add(row[0])) faults.Add($"{List}: {row[0]} is there twice");
            }
            var found = new HashSet<string>();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
                foreach (var type in game.GetTypes().Where(type => type.FullName != "Globals"))
                    foreach (var method in type.Methods.Where(m => m.HasBody && m.Body.Instructions.Any(step =>
                        step.Operand is MethodReference called && Array.IndexOf(Asks, called.DeclaringType.Name + "." + called.Name) >= 0)))
                        found.Add(type.FullName.Replace('/', '+') + "::" + method.Name);
            faults.AddRange(found.Where(name => !rows.Contains(name)).Select(name => $"{name} asks whether a place is free of walls: what does it leave out? Say so in {List}, and let the host decide if it strikes"));
            faults.AddRange(rows.Where(name => !found.Contains(name)).Select(name => $"{List}: {name} asks no such thing: take its row out"));
            if (found.Count < 30) faults.Add($"only {found.Count} methods ask for walls: tools/PatchCheck/WallChecks.cs looks for them in the wrong way");
            Console.WriteLine($"{found.Count} methods of the game ask whether a place is free of walls, in {List}");
            return faults;
        }

        private static string Root()
        {
            for (string? up = AppDomain.CurrentDomain.BaseDirectory; up != null; up = Path.GetDirectoryName(up))
                if (File.Exists(Path.Combine(up, List))) return up;
            throw new FileNotFoundException(List);
        }
    }
}

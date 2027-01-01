using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // A death says how long the host's attack ran, and the copy goes on until then and a frame longer, for what the attack had let off (EnemyStateSync.AttackComesFirst). An enemy's own attacks say
    // whether anything had come of them. All others count as begun from their first moment (NoteAttack): a relic's familiar that died as it wound up drew the line of a charge that never came,
    // on the guests alone (moments-random 2026-12-30_06-09-53, 150.0 s). So each attack of the game outside those classes has a row in coverage/begun.tsv.
    internal static class Begun
    {
        private const string List = "coverage/begun.tsv"; // class, kind, why
        private static readonly string[] Kinds = { "says", "counts", "open", "no" }, Exact = { "Enemy/SkillState", "Enemy/AttackState", "Boss/BossSkillState" };

        internal static List<string> Faults(string managed)
        {
            if (FindsFaults() is string blind) return new List<string> { "PatchCheck does not notice " + blind }; // here and not in Check.cs: there two packages at once change the same line
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var attacks = game.GetTypes().Where(type => type.IsNested && type.Name.Contains("Attack") && type.Name.EndsWith("State", StringComparison.Ordinal) && !type.FullName.StartsWith("Player/", StringComparison.Ordinal))
                    .Where(type => !Chain(type).Any(Exact.Contains)).Select(type => type.FullName).ToList();
                return Compare(attacks, rows);
            }
        }

        private static IEnumerable<string> Chain(TypeDefinition type)
        {
            for (var one = type; one != null; one = one.BaseType != null && one.BaseType.Scope == type.Module ? one.BaseType.Resolve() : null) yield return one.FullName;
        }

        internal static List<string> Compare(ICollection<string> attacks, List<string[]> rows)
        {
            var faults = attacks.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} counts as begun from its first moment, and {List} does not say how a guest learns whether anything had come of it").ToList();
            foreach (var row in rows)
                if (!attacks.Contains(row[0])) faults.Add($"{List}: {row[0]} is no such attack");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Kinds)}, and why");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var attacks = new[] { "Familiar/AttackState" };
            var good = new List<string[]> { new[] { "Familiar/AttackState", "says", "whether it was wound up" } };
            if (Compare(attacks, good).Count != 0) return "that an attack with its row is right";
            if (Compare(attacks, new List<string[]>()).Count != 1) return "an attack without a row";
            if (Compare(attacks, new List<string[]> { new[] { "Familiar/AttackState", "says" } }).Count != 1) return "a row without a reason";
            return Compare(new string[0], good).Count == 1 ? null : "a row for what is no attack";
        }
    }
}

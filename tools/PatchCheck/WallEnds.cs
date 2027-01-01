using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A shot that meets a wall shows a spark or a burst and sounds, and with a relic it explodes there. Each screen shows that when its own copy meets the wall. Where the host's
    // word ends or turns the copy, or its own touch had ended it before, the copy never meets that wall, and the guest saw nothing (water shot, boomerangs, Shock Spear).
    // So every shot of the game has a row in coverage/walls.tsv. One that turns at a wall or counts it, and one that ReboundSync leads, must go by the host's word.
    // Not found: a shot that another part of the mod begins to lead. Its row then says "itself", and the reason there is no longer right.
    internal static class WallEnds
    {
        private const string List = "coverage/walls.tsv"; // class, kind, why
        private static readonly string[] Kinds = { "word", "itself", "nothing" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var led = Led(mod);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var shots = Shots(game);
                foreach (var one in led) if (shots.ContainsKey(one)) shots[one] = true;
                Console.WriteLine($"{shots.Count} kinds of shots: {shots.Values.Count(turns => turns)} turn at a wall, count it or are led by ReboundSync");
                return Compare(shots, rows);
            }
        }

        private static IEnumerable<string> Led(Assembly mod)
        {
            var type = mod.GetType("WolMultiplayer.ReboundSync", true);
            foreach (string name in new[] { "Boomerangs", "Chains" })
            {
                var field = type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.Name, name);
                foreach (var one in (Type[])field.GetValue(null)) yield return one.Name;
            }
        }

        /// <summary>Every class of shots, and whether its own code turns it at the end of its flight or counts what it met.</summary>
        internal static Dictionary<string, bool> Shots(ModuleDefinition game)
        {
            var shots = new Dictionary<string, bool>();
            foreach (var type in game.GetTypes())
                if (IsShot(type))
                    shots[type.Name] = type.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                        .Any(step => step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && (field.Name == "ricochetCounter" || field.Name == "boomerangReturning"));
            return shots;
        }

        private static bool IsShot(TypeDefinition type)
        {
            for (var up = type.BaseType; up != null; up = up.Resolve()?.BaseType)
            {
                if (up.Name == "Projectile") return true;
                if (up.Scope != type.Scope && up.Scope is AssemblyNameReference) return false; // Unity's
            }
            return false;
        }

        internal static List<string> Compare(IDictionary<string, bool> shots, List<string[]> rows)
        {
            var faults = shots.Keys.Where(shot => rows.All(row => row[0] != shot)).OrderBy(shot => shot, StringComparer.Ordinal)
                .Select(shot => $"{shot} is a shot, and {List} does not say who shows its spark, burst and sound at a wall on a guest").ToList();
            foreach (var row in rows)
            {
                if (!shots.TryGetValue(row[0], out bool turns)) faults.Add($"{List}: {row[0]} is no shot of the game");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs word, itself or nothing, and why");
                else if (turns && row[1] == "itself") faults.Add($"{List}: {row[0]} is turned or ended by the host's word, so its copy may never meet that wall: the word has to say so");
            }
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var shots = new Dictionary<string, bool> { { "Bolt", false }, { "Boomerang", true } };
            var good = new List<string[]> { new[] { "Bolt", "itself", "its copy meets the wall" }, new[] { "Boomerang", "word", "the word of the turn says so" } };
            if (Compare(shots, good).Count != 0) return "that shots with their rows are right";
            if (Compare(shots, good.Take(1).ToList()).Count != 1) return "a shot without a row at walls";
            if (Compare(shots, new List<string[]> { good[0], new[] { "Boomerang", "itself", "its copy meets the wall" } }).Count != 1) return "a shot that is led and said to meet its wall itself";
            return Compare(new Dictionary<string, bool> { { "Boomerang", true } }, good).Count == 1 ? null : "a row for a shot that is none";
        }
    }
}

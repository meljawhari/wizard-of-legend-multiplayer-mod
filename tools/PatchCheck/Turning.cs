using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Which way a shot flies is written down after two looks at it. What it meets in between turns it on one screen before the looks and on the other between them, and the comparison
    // said "went on turning on the guest" of shots that flew alike: found six times, for one kind of shot each time. So every method of the game's shots that gives a shot another way is
    // one that TurnRecorder.Turning hooks, or has a row in coverage/turning.tsv that says why the two looks are right without it.
    // A shot that is let go and turns by itself later does both in one long frame, before the first look (small Chaos Balls, moments-3 2027-01-01_21-45-25): "given once, before the first look" is no answer
    // for a class that also has a row for turning by itself.
    internal static class Turning
    {
        private const string GivenOnce = "given once, before the first look", ByItself = "by itself, in every frame or step";
        private const string List = "coverage/turning.tsv"; // class.method, why

        internal static List<string> Faults(Assembly mod, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var field = mod.GetType("WolMultiplayer.Diagnostics.TurnRecorder", true).GetField("Turning", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException("TurnRecorder", "Turning");
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            return Compare(Turners(game), (string[])field.GetValue(null), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList());
        }

        private static List<string> Turners(ModuleDefinition game) => game.GetTypes().Where(IsShot).SelectMany(type => type.Methods).Where(method => method.HasBody && !method.IsConstructor
                && method.Body.Instructions.Any(step => step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && field.Name == "moveVector" && field.DeclaringType.Name == "Projectile"))
            .Select(method => method.DeclaringType.Name + "." + method.Name).Distinct().ToList();

        private static bool IsShot(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType?.Resolve())
            {
                if (up.Name == "Projectile") return true;
                if (up.BaseType == null || up.BaseType.Scope != up.Scope && up.BaseType.Scope is AssemblyNameReference) return false; // Unity's
            }
            return false;
        }

        internal static List<string> Compare(List<string> turners, string[] hooked, List<string[]> rows)
        {
            bool Hooked(string one) => hooked.Contains(one.Substring(one.IndexOf('.') + 1));
            if (turners.Count == 0) return new List<string> { "no shot of the game is turned: tools/PatchCheck/Turning.cs looks for the wrong thing" };
            var faults = turners.Where(one => !Hooked(one) && rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} gives a shot another way: add its name to TurnRecorder.Turning, or a row with the reason to {List}").ToList();
            faults.AddRange(rows.Where(row => !turners.Contains(row[0]) || Hooked(row[0])).Select(row => $"{List}: {row[0]} turns no shot, or is hooked"));
            faults.AddRange(rows.Where(row => row.Length != 2 || row[1].Trim().Length < 10).Select(row => $"{List}: {row[0]} needs a reason"));
            faults.AddRange(rows.Where(row => row.Length == 2 && row[1].Contains(GivenOnce) && rows.Any(other => other.Length == 2 && other[1].Contains(ByItself) && ClassOf(other[0]) == ClassOf(row[0])))
                .Select(row => $"{List}: {row[0]} lets go a shot that turns by itself later, and a long frame holds both: hook it (TurnRecorder.SentOff), or say why its way is seen before"));
            return faults;
        }

        private static string ClassOf(string method) => method.Substring(0, method.IndexOf('.'));

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var turners = new List<string> { "Bolt.OnTargetHit", "Bolt.FixedUpdate" };
            var hooked = new[] { "OnTargetHit" };
            var row = new[] { "Bolt.FixedUpdate", "it homes in each step" };
            if (Compare(turners, hooked, new List<string[]> { row }).Count != 0) return "that a hook and a row are enough";
            if (Compare(turners, new string[0], new List<string[]> { row }).Count != 1) return "a method that turns a shot and is not hooked";
            if (Compare(turners, hooked, new List<string[]>()).Count != 1) return "a shot that turns by itself without a reason";
            var letGo = new List<string> { "Bolt.Free", "Bolt.FixedUpdate" };
            string[] free = { "Bolt.Free", "the way: " + GivenOnce }, turns = { "Bolt.FixedUpdate", "homes " + ByItself }, others = { "Dart.FixedUpdate", "homes " + ByItself };
            if (Compare(letGo, hooked, new List<string[]> { free, turns }).Count != 1) return "a shot that is let go and turns by itself later";
            if (Compare(new List<string> { "Bolt.Free", "Dart.FixedUpdate" }, hooked, new List<string[]> { free, others }).Count != 0) return "that another shot turns by itself";
            return Compare(turners, hooked, new List<string[]> { row, new[] { "Bolt.Gone", "it is no longer there" } }).Count == 1 ? null : "a row for a method that turns nothing";
        }
    }
}

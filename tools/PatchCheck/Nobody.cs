using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // coverage/nearest.tsv names the game's code that picks whoever is near. "It goes for whom the host's goes for" was the answer for Electric Aura, Tele Strike, the signature of Ice
    // Wave, Vine Pull Dash, Grasping Earth and the arrow that goes on, and at the edge of the reach one screen struck at somebody and the other at nobody. So each row that the mod
    // handles also says by which method of the mod the host's "nobody" gets to a guest, or why no word is needed:
    //   ...; nobody: Class.Method      the method is there, and something calls it or patches with it
    //   ...; nobody: no word, <why>
    // Whether that method does it right a person has to read; this only sees that the question was answered and the answer is still there.
    internal static class Nobody
    {
        private const string List = "nearest.tsv", Mark = "; nobody: ", NoWord = "no word, ";

        internal static List<string> Faults(string dll)
        {
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            if (root == null) return new List<string> { "no folder named coverage above " + dll };
            var mod = Opened.Of(dll);
            var rows = File.ReadAllLines(Path.Combine(Path.Combine(root, "coverage"), List));
            var faults = Faults(rows, mod);
            Console.WriteLine($"{rows.Count(IsHandled)} choices of whoever is near: {rows.Count(row => IsHandled(row) && row.Contains(Mark) && !row.Contains(Mark + NoWord))} name what carries the host's \"nobody\"");
            return faults;
        }

        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Nobody).Assembly.Location);
            string Row(string end) => "A::B\thandled\tC.cs: at whom" + end;
            int Of(params string[] rows) => Faults(rows, own).Count;
            return Of(Row("")) != 1 ? "a choice that does not say what becomes of nobody"
                : Of(Row(Mark + "Nobody.Gone")) != 1 ? "a method for nobody that is not there"
                : Of(Row(Mark + "Nobody.NeverCalled")) != 1 ? "a method for nobody that nothing calls"
                : Of(Row(Mark + NoWord)) != 1 ? "a choice without a word and without a reason"
                : Of(new string[0]) != 1 ? "an empty list of choices"
                : Of(Row(Mark + "Nobody.IsHandled"), Row(Mark + NoWord + "it asks nobody"), "A::B\tharmless\twalls") != 0 ? "that a list of choices is right" : null;
        }

        private static void NeverCalled() { } // for FindsFaults

        private static bool IsHandled(string row) => !row.StartsWith("#", StringComparison.Ordinal) && row.Split('\t') is { Length: 3 } parts && parts[1] == "handled";

        private static List<string> Faults(string[] rows, ModuleDefinition mod)
        {
            var faults = new List<string>();
            var handled = rows.Where(IsHandled).ToList();
            if (handled.Count == 0) faults.Add($"no row of coverage/{List} is handled: tools/PatchCheck/Nobody.cs looks for nothing");
            foreach (string row in handled)
            {
                string name = row.Split('\t')[0];
                int at = row.IndexOf(Mark, StringComparison.Ordinal);
                if (at < 0)
                {
                    faults.Add($"coverage/{List}: {name}: and if the host's finds nobody in reach, or only a guest's does? End the row with \"{Mark}Class.Method\", the mod's method by which a guest hears of it, or \"{Mark}{NoWord}why\"");
                    continue;
                }
                string answer = row.Substring(at + Mark.Length);
                if (answer.StartsWith(NoWord, StringComparison.Ordinal))
                {
                    if (answer.Trim().Length <= NoWord.Length) faults.Add($"coverage/{List}: {name}: why is no word needed?");
                    continue;
                }
                string[] parts = answer.Split('.');
                var methods = parts.Length != 2 ? new List<MethodDefinition>()
                    : mod.GetTypes().Where(type => type.Name == parts[0]).SelectMany(type => type.Methods).Where(method => method.Name == parts[1]).ToList();
                if (methods.Count == 0) faults.Add($"coverage/{List}: {name}: the mod has no method {answer}");
                else if (!methods.Any(method => IsUsed(method, mod))) faults.Add($"coverage/{List}: {name}: nothing calls {answer} and no patch names it");
            }
            return faults;
        }

        // Called, or named for a patch by a method of its own class.
        private static bool IsUsed(MethodDefinition method, ModuleDefinition mod) =>
            mod.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody && one != method).Any(one => one.Body.Instructions.Any(step =>
                step.Operand is MethodReference called && called.Name == method.Name && called.DeclaringType.FullName == method.DeclaringType.FullName
                || step.Operand is string text && text == method.Name && one.DeclaringType.FullName.StartsWith(method.DeclaringType.FullName, StringComparison.Ordinal)));
    }
}

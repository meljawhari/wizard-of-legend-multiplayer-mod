using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.SameProgram
{
    internal static class TestRunner
    {
        private static int _passed, _failed;

        private static void Check(string what, bool right, IEnumerable<string> said = null)
        {
            if (right) { _passed++; return; }
            _failed++;
            Console.WriteLine("FAIL  " + what + (said == null ? "" : "\n      " + string.Join("\n      ", said)));
        }

        private static int Main()
        {
            string Said(string key) => typeof(TestRunner).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(d => d.Key == key).Value;
            string Folder(string name) => Path.Combine(Said("Samples"), name, "bin", Said("Built"));
            (int, List<string>) Compare(string before, string after, bool blind)
            {
                var said = new List<string>();
                int exit = Comparison.Run(Path.Combine(Folder(before), "Sample" + before + ".dll"), Path.Combine(Folder(after), "Sample" + after + ".dll"), new[] { Folder("Game"), Path.GetDirectoryName(typeof(object).Assembly.Location) }, blind, null, null, said.Add);
                return (exit, said);
            }
            bool Names(List<string> said, string kind, string method) => said.Any(l => l.StartsWith(kind, StringComparison.Ordinal) && l.Contains(method));

            // the same mod, converted. Init is empty after it on purpose: it must be named, and nothing else
            var (_, right) = Compare("Before", "After", true);
            var otherwise = right.Where(l => l.StartsWith("OTHER", StringComparison.Ordinal)).ToList();
            Check("only Init is otherwise after the conversion", otherwise.Count == 1 && otherwise[0].Contains("Mod::Init("), right);
            Check("its static part, which only made lookups, is counted as such", right.Any(l => l.Contains(" 0 gone,") && l.EndsWith(", 1 static parts gone that only made lookups.", StringComparison.Ordinal)), right);
            Check("no wrong member is missed", right.Any(l => l.StartsWith("Counter-proof:", StringComparison.Ordinal) && l.EndsWith(", 0 not seen.", StringComparison.Ordinal) && !l.Contains(" 0 wrong")), right);
            Check("everything is understood", !right.Any(l => l.StartsWith("NOT UNDERSTOOD", StringComparison.Ordinal)), right);
            Check("the static part that Later sets off loads something", Names(right, "STATIC PART SET OFF NOW, it loads something (Loot..cctor):", "Mod::Later("), right);
            Check("the one that Static sets off loads nothing", Names(right, "STATIC PART SET OFF NOW:", "Mod::Static("), right);
            Check("no lookup is left", right.Any(l => l.EndsWith("0, 0, 0 after.", StringComparison.Ordinal)), right);

            var (exit, wrong) = Compare("Before", "Wrong", false);
            Check("a mod with faults is refused", exit == 1);
            foreach (string name in new[] { "Reads", "Writes", "Adds", "PartOfStructure", "WritesPart", "Order", "ByFieldInfo", "SetByFieldInfo", "Hides", "Calls", "CallsAndGives", "Either", "<Lambda>", "Static", "Later", "ByHelper", "FilledLater", "OfALookup", "Kept" })
                Check($"the fault in {name} is named", wrong.Any(l => l.StartsWith("OTHER", StringComparison.Ordinal) && l.Split('\n')[0].Contains("::" + name)), wrong);
            Check("what was not touched is not named", !wrong.Any(l => l.Contains("Untouched")));
            Check("a static part that loads something as the mod starts is named", Names(wrong, "STATIC PART SET OFF NOW, it loads something (Loot..cctor), AS THE MOD STARTS:", "Mod::Init("), wrong);

            var (same, _) = Compare("After", "After", false);
            Check("a mod is the same as itself", same == 0);
            Console.WriteLine($"{_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }
    }
}

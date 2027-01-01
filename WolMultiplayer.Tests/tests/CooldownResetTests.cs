using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // A scenario gives wizards their cooldowns back, on each screen by itself. If one screen does it while a wizard casts there, that wizard has a charge more
    // than on the others and casts once more. swing-turn-versus 2026-12-28_16-00-33: it went by the button of the screen's own player, and a guest showed three
    // Shock Dragons of the host's two. So the method that does it asks whether the wizard is free.
    internal static class CooldownResetTests
    {
        private static readonly Regex Asks = new Regex(@"\b(?:IsFree|AllFree|Ready|HasAxe|IsCalm)\b");

        // File and method, and why it need not ask.
        private static readonly Dictionary<string, string> Fine = new Dictionary<string, string>
        {
            ["RefusedAfterStand.cs: SecondBegins"] = "once, with the order to cast; the guest's own wizard presses only after it has done this itself",
            ["LastShotsProof.cs: TryHeard"] = "an enemy's, not a wizard's: the host's super rogue while it hides and does nothing else",
            ["SwingTurnProof.cs: DragonBegins"] = "before the game takes a charge for this very cast, so none is under way; only for a dragon straight out of a swirl",
        };

        private static readonly Regex Head = new Regex(@"^ {8}\S.*?(\w+)\([^;]*\)$");

        // The methods of this code that give cooldowns back without asking. all: how many give them back.
        private static List<string> Careless(string code, out int all)
        {
            var found = new List<string>();
            all = 0;
            string method = "?";
            bool asked = false;
            foreach (string line in code.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                Match head = Head.Match(line);
                if (head.Success)
                {
                    method = head.Groups[1].Value;
                    asked = false;
                    continue;
                }
                if (Asks.IsMatch(line)) asked = true;
                if (!line.Contains(".ResetCooldowns(")) continue;
                all++;
                if (!asked) found.Add(method);
            }
            return found;
        }

        [Test]
        private static void NoScenarioGivesACooldownBackInTheMiddleOfACast()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var found = new List<string>();
            int all = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                found.AddRange(Careless(File.ReadAllText(file), out int here).Select(method => Path.GetFileName(file) + ": " + method));
                all += here;
            }
            T.Check(all > 10, $"{all} places looked at");
            T.Equal("", string.Join("; ", found.Where(one => !Fine.ContainsKey(one))), "ask IsFree for that wizard first, or say in Fine why not");
            T.Equal("", string.Join("; ", Fine.Keys.Where(one => !found.Contains(one))), "in Fine, but no longer in the tests");
        }

        [Test]
        private static void ACarelessResetIsFound()
        {
            string Method(string condition) => "        private void Obey(string[] order)\n        {\n            " + condition + "Wizard(slot).cooldownManager.ResetCooldowns();\n        }\n";
            T.Equal("Obey", string.Join(",", Careless(Method("if (!_down) "), out _)), "as in the failed run");
            T.Equal("", string.Join(",", Careless(Method("if (IsFree(Wizard(slot))) "), out _)), "as it is now");
            T.Equal("Obey", string.Join(",", Careless(Method("if (IsFree(Own)) ") + Method(""), out int all)), "the method before it asked");
            T.Equal(2, all, "both seen");
        }
    }
}

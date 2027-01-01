// The tests of the game say what they looked for when it is not there: AutoTest/NamedOnes.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class NamedOnesTests
    {
        private static string Said(Action what)
        {
            try { what(); }
            catch (NotThereException e) { return e.Message; }
            return "nothing";
        }

        [Test]
        private static void WhatIsMissingIsNamed()
        {
            int[] none = new int[0], some = { 1, 2, 3, 4 };
            T.Equal("not there: a lamp (the list is empty)", Said(() => none.First("a lamp")), "an empty list");
            T.Equal("not there: a lamp (none of 4)", Said(() => some.First(n => n > 4, "a lamp")), "none is right");
            T.Equal("not there: a lamp (none of 4)", Said(() => some.Last(n => n > 4, "a lamp")), "none is right, the last");
            T.Equal("not there: a lamp (the list is empty)", Said(() => none.Last("a lamp")), "an empty list, the last");
            T.Equal("not there: a lamp (none of 4)", Said(() => some.Only(n => n > 4, "a lamp")), "none is right, the only");
            T.Equal("there is not one but 2: a lamp", Said(() => some.Only(n => n > 2, "a lamp")), "two");
            T.Equal(1, some.First("a lamp"), "the first");
            T.Equal(3, some.First(n => n > 2, "a lamp"), "the first right one");
            T.Equal(4, some.Last("a lamp"), "the last");
            T.Equal(2, some.Last(n => n < 3, "a lamp"), "the last right one");
            T.Equal(4, some.Only(n => n > 3, "a lamp"), "the only one");
        }

        // A shot that a test makes and only labels (AttackDice.Give) is found by no word of the host's: the step is red whatever the mod does, or green for a wrong reason
        // (shots-meet 2026-12-29_04-15-39, shurikens-apart 2026-12-30_16-16-24). It needs Renumber. Give is right for what is no shot, and where nobody asks for the end.
        private static readonly Dictionary<string, (int Count, string Why)> Labelled = new Dictionary<string, (int, string)>
        {
            ["LightningRestProof.cs"] = (1, "an arcana"),
            ["MissileCloudProof.cs"] = (1, "an arcana"),
            ["NumberedShots.cs"] = (10, "asked is what they make, and that has its number from theirs; where they end nobody asks"),
            ["ReachEdgeProof.cs"] = (1, "an arcana"),
            ["ShotsApartProof.cs"] = (1, "an arcana"),
            ["ShotsMeetProof.cs"] = (2, "the other shot of a clash, gone in the same frame; and the ball of wind, whose word looks in ArrowBalls' own list"),
        };

        [Test]
        private static void AShotOfATestCanBeFoundByTheHostsWord()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var found = new Dictionary<string, int>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                int uses = Regex.Matches(File.ReadAllText(file), @"\bAttackDice\.Give\(").Count;
                if (uses > 0) found[Path.GetFileName(file)] = uses;
            }
            T.Equal(string.Join("; ", Labelled.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => $"{l.Key} {l.Value.Count}")),
                string.Join("; ", found.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key} {f.Value}")),
                "AttackDice.Give in the tests of the game. A shot whose end the step asks for needs Renumber; anything else is entered in Labelled, with the reason");
        }

        [Test]
        private static void EveryOneThatATestLooksForIsNamed()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string folder = Path.Combine(root, "WolMultiplayer", "AutoTest");
            var unnamed = new List<string>();
            int uses = 0;
            foreach (string file in Directory.GetFiles(folder, "*.cs"))
            {
                string code = File.ReadAllText(file);
                uses += Uses(code).Count;
                unnamed.AddRange(Unnamed(code).Select(line => Path.GetFileName(file) + ":" + line));
            }
            T.Check(uses > 30, $"it looks at the right files: {uses} uses");
            T.Check(unnamed.Count == 0, "say what is looked for: First(which, \"what\"), Last(which, \"what\"), Only(which, \"what\") instead of Single: " + string.Join(", ", unnamed));
            T.Equal("1", string.Join(",", Unnamed("list.First()")), "none");
            T.Equal("2", string.Join(",", Unnamed("\nlist.First(a => a.Name == \"b\")")), "a text in the question is no name");
            T.Equal("1", string.Join(",", Unnamed("list.Single(a => a, \"a lamp\")")), "Single");
            T.Equal("", string.Join(",", Unnamed("list.First(a => F(a, 1), \"a lamp \" + id)")), "a name");
        }

        private static List<Match> Uses(string code) => Regex.Matches(code, @"\.(First|Last|Single)\(").ToList();

        // The lines of those without a text as the last argument.
        private static IEnumerable<string> Unnamed(string code)
        {
            foreach (var use in Uses(code))
            {
                string last = LastArgument(code, use.Index + use.Length);
                if (use.Groups[1].Value == "Single" || !Regex.IsMatch(last, "^\\s*\\$?\"")) yield return (code.Take(use.Index).Count(c => c == '\n') + 1).ToString();
            }
        }

        private static string LastArgument(string code, int at)
        {
            int depth = 1, from = at;
            char quote = '\0';
            for (; at < code.Length; at++)
            {
                char c = code[at];
                if (quote != '\0')
                {
                    if (c == '\\') at++;
                    else if (c == quote) quote = '\0';
                }
                else if (c is '"' or '\'') quote = c;
                else if (c is '(' or '[' or '{') depth++;
                else if (c is ')' or ']' or '}')
                {
                    if (--depth == 0) break;
                }
                else if (c == ',' && depth == 1) from = at + 1;
            }
            return code.Substring(from, Math.Min(at, code.Length) - from);
        }
    }
}

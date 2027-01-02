// How the mod's sources write a name of the game: "Play", or nameof(ParticleEffect.Play) since the mod names the game's private members directly. A test that reads the
// sources and knows only the quotes finds nothing any more once a line is written the other way. If it looks for what must be there it turns red; if it looks for a fault it stays green for ever.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class NameInSource
    {
        /// <summary>A pattern for this name of the game (by itself any name), in quotes or as nameof with its type before it.</summary>
        internal static string Said(string name = @"\w+") => @"(?:""" + name + @"""|nameof\(\s*(?:\w+\.)+" + name + @"\s*\))";

        [Test]
        private static void BothWaysAreTheSameName()
        {
            bool Is(string code) => Regex.IsMatch(code, "^" + Said("Play") + "$");
            foreach (string good in new[] { "\"Play\"", "nameof(ParticleEffect.Play)", "nameof(Player.SkillState.Play)" }) T.Check(Is(good), good);
            foreach (string other in new[] { "\"Plays\"", "\"Replay\"", "nameof(ParticleEffect.Plays)", "nameof(ParticleEffect.Replay)", "nameof(Play)", "Play" }) T.Check(!Is(other), other);
            T.Check(Regex.IsMatch("nameof(Arrow.ResetProjectile)", "^" + Said() + "$"), "any name");
        }

        // In the pattern of a test: a name in quotes behind typeof(...), or as the last thing handed over before the hooks; or a holder that AccessTools makes.
        private static readonly Regex[] OnlyQuotes =
        {
            new Regex(@"typeof\\\((?:[^""\n]|"" \+ \w+ \+ @?"")*?\\\),(?:\\s\*| )\(?(?:""""|\\"")"),
            new Regex(@"(?:""""|\\"")[A-Z]\w*(?:""""|\\"")\\?\),(?:\\s\*| )\(?(?:prefix|postfix|finalizer)"),
            new Regex(@"""FieldRef<\w"),
        };

        private static IEnumerable<string> KnowsOnlyTheQuotes(string code) =>
            OnlyQuotes.SelectMany(way => way.Matches(Regex.Replace(code, @"(?m)^\s*//.*$", ""))).Select(m => m.Value);

        // Each with why a name in quotes alone is right there.
        private static readonly Dictionary<string, string> Fine = new Dictionary<string, string>
        {
        };

        [Test]
        private static void NoTestKnowsOnlyTheQuotes()
        {
            foreach (string bad in new[]
            {
                "@\"Hook\\(typeof\\((\\w+)\\), \"\"\\w+\"\", postfix\"", "@\"\"\"ResetProjectile\"\"\\),\\s*prefix: \"", "text.Contains(\"\\\"TransitionToNextState\\\"), prefix\")",
                "@\"FieldRef<ThrownItem, Vector2> (\\w+)\"",
            }) T.Equal(1, KnowsOnlyTheQuotes(bad).Count(), bad);
            T.Equal(0, KnowsOnlyTheQuotes("@\"Hook\\(typeof\\((\\w+)\\), \" + NameInSource.Said() + @\", postfix\"").Count(), "both ways");

            string root = InteractionTests.Root();
            var files = Directory.GetFiles(Path.Combine(root, "WolMultiplayer.Tests"), "*.cs", SearchOption.AllDirectories)
                .Concat(new[] { "Catalog", "SyncCompare", "UnitCoverage", "PatchMarks" }.SelectMany(tool => Directory.GetFiles(Path.Combine(root, "tools", tool), "*.cs", SearchOption.AllDirectories)))
                .Select(file => (Path: file, Name: Path.GetRelativePath(root, file).Replace('\\', '/')))
                .Where(file => !Regex.IsMatch(file.Name, "/(bin|obj)/") && !file.Name.EndsWith("/NameInSource.cs")).ToList();
            T.Check(files.Count > 400 && files.Any(file => file.Name == "tools/Catalog/Dice.cs"), "the tests are there: " + files.Count);
            var found = files.SelectMany(file => KnowsOnlyTheQuotes(File.ReadAllText(file.Path)).Select(what => file.Name + ": " + what)).ToList();
            T.Equal("", string.Join("\n", found.Except(Fine.Keys)), "finds nothing where the name is written as nameof, or the member itself: use NameInSource.Said, or say in Fine why");
            T.Equal("", string.Join("\n", Fine.Keys.Except(found)), "no longer there");
        }
    }
}

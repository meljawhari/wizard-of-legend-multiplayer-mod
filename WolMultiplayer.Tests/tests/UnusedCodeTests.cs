// A method that lost its last caller stays behind unseen: ArcanaMeets.CopyWaits, 30 December, when its test got a list of its own. The compiler warns of private ones only.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class UnusedCodeTests
    {
        private static readonly Regex Method = new Regex(@"^[ \t]*(\[[^\n]*\][ \t]*\n?[ \t]*)?(?:internal|public) static (?!(?:class|readonly|event|explicit|implicit)\b)[^\n=;(]*?\b(\w+)(?:<\w+>)?\(", RegexOptions.Multiline);

        // Names of methods that stand nowhere but where they are written. One with Harmony's mark is called by it.
        private static string[] Unnamed(IEnumerable<string> mod, IEnumerable<string> others)
        {
            var bare = mod.Select(Bare).ToList();
            var written = new Dictionary<string, int>();
            foreach (Match one in bare.SelectMany(text => Method.Matches(text).Cast<Match>()).Where(one => !one.Groups[1].Value.Contains("Harmony")))
                written[one.Groups[2].Value] = written.TryGetValue(one.Groups[2].Value, out int times) ? times + 1 : 1;
            var named = new Dictionary<string, int>();
            foreach (Match word in bare.Concat(others.Select(Bare)).SelectMany(text => Regex.Matches(text, @"\w+").Cast<Match>()))
                named[word.Value] = named.TryGetValue(word.Value, out int times) ? times + 1 : 1;
            return written.Where(one => named[one.Key] <= one.Value).Select(one => one.Key).OrderBy(one => one, System.StringComparer.Ordinal).ToArray();
        }

        private static string Bare(string text) => Regex.Replace(text.Replace("\r", ""), "//[^\n]*", "");

        [Test]
        private static void NoMethodOfTheModHasLostItsLastCaller()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            IEnumerable<string> Files(string folder) => Directory.GetFiles(Path.Combine(root!, folder), "*.cs", SearchOption.AllDirectories).Where(file => !Regex.IsMatch(file, @"[\\/](obj|bin)[\\/]"));
            var all = Files("WolMultiplayer").ToLookup(file => file.Contains("AutoTest"), File.ReadAllText);
            T.Equal("", string.Join(", ", Unnamed(all[false], all[true].Concat(Files("WolMultiplayer.Tests").Concat(Files("tools")).Select(File.ReadAllText)))), "nobody calls these any more: take them out");
        }

        [Test]
        private static void OneWithoutACallerIsFound()
        {
            const string code = "        internal static bool Left(int a) => a > 0; // Left\n        internal static void Used() { }\n        [HarmonyPostfix]\n        internal static void Marked() { }\n";
            T.Equal("Left", string.Join(", ", Unnamed(new[] { code }, new[] { "Used();" })), "only the one that nobody names");
        }
    }
}

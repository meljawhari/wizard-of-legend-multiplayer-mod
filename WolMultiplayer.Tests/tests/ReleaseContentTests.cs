// What players get has no test code in it. The sources are always looked at; the built Release too, where it is newer than they are.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ReleaseContentTests
    {
        private static readonly Regex ForTests = new Regex(@"^\s*///?.*\bfor (the )?tests?:", RegexOptions.IgnoreCase);

        /// <summary>The lines outside "#if DEBUG" that hold code, with their numbers.</summary>
        internal static IEnumerable<KeyValuePair<int, string>> InRelease(IEnumerable<string> lines)
        {
            var open = new Stack<bool>(); // of each #if: whether Release has what is in it
            int number = 0;
            foreach (string line in lines)
            {
                number++;
                string word = line.Trim('\uFEFF', ' ', '\t');
                if (word.StartsWith("#if")) open.Push(Regex.Replace(word, @"\s*//.*", "") != "#if DEBUG");
                else if (word.StartsWith("#el")) open.Push(!open.Pop());
                else if (word.StartsWith("#endif")) open.Pop();
                else if (word != "" && open.All(has => has)) yield return new KeyValuePair<int, string>(number, line);
            }
        }

        private static string Wrong(string[] lines)
        {
            bool isTest = lines.Any(l => Regex.IsMatch(l, @"^\s*namespace WolMultiplayer\.AutoTest\b"));
            return string.Join(", ", InRelease(lines).Where(l => isTest || ForTests.IsMatch(l.Value)).Select(l => l.Key).Take(5));
        }

        private static string[] Sources(string root) => Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin|SrsStub)[\\/]")).ToArray();

        [Test]
        private static void TestCodeIsOnlyInDebug()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var files = Sources(root);
            T.Check(files.Count(f => File.ReadAllText(f).Contains("namespace WolMultiplayer.AutoTest")) > 100, "the tests are there");
            foreach (string file in files) T.Equal("", Wrong(File.ReadAllLines(file)), Path.GetFileName(file) + ", lines that Release has");
        }

        [Test]
        private static void TestCodeInReleaseIsFound()
        {
            T.Equal("1, 2", Wrong(new[] { "namespace WolMultiplayer.AutoTest", "{" }), "as in EnemyLivesRules");
            T.Equal("", Wrong(new[] { "\uFEFF#if DEBUG", "namespace WolMultiplayer.AutoTest", "#endif" }), "right");
            T.Equal("4", Wrong(new[] { "#if DEBUG", "namespace WolMultiplayer.AutoTest", "#else", "class A", "#endif" }), "the other half");
            T.Equal("2", Wrong(new[] { "namespace WolMultiplayer", "    /// <summary>Guest, for the tests: a counter.</summary>", "    int A;" }), "a counter");
            T.Equal("", Wrong(new[] { "namespace WolMultiplayer", "#if DEBUG", "/// <summary>For the tests: a counter.</summary>", "#endif" }), "a counter of Debug");
        }

        // scripts/make-release.ps1 asks the same, but only on the day of a release.
        [Test]
        private static void TheVersionIsTheSameEverywhere()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string project = Path.Combine(root, "WolMultiplayer"), code = File.ReadAllText(Path.Combine(project, "Plugin.cs"));
            string version = Regex.Match(File.ReadAllText(Path.Combine(project, "WolMultiplayer.csproj")), "<Version>(.*?)</Version>").Groups[1].Value;
            T.Check(Regex.IsMatch(version, @"^\d+\.\d+\.\d+$"), "X.Y.Z: " + version);
            T.Equal(version, Regex.Match(code, "const string Version = \"(.*?)\"").Groups[1].Value, "Plugin.cs");
        }

        // The mod says nothing when a picture is missing, and shows a dot instead.
        [Test]
        private static void EveryPictureThatTheModAsksForGoesIntoTheRelease()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var asked = Sources(root).SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"([\\w/]+\\.png)\"")).Select(m => m.Groups[1].Value).Distinct().OrderBy(n => n).ToList();
            var there = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "Assets", "WolHud")).Select(f => Path.GetFileName(f)!).OrderBy(n => n).ToList();
            T.Equal(string.Join(", ", there), string.Join(", ", asked.Where(n => !n.Contains('/'))), "the files of Assets/WolHud and what the code asks for");
            T.Check(there.Count > 0 && there.All(n => Regex.IsMatch(n, @"^wifi_\w+\.png$")), "all have a name that scripts/make-release.ps1 takes");
        }

        [Test]
        private static void TheBuiltReleaseHasNoTests()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string built = Path.Combine(root, "WolMultiplayer", "bin", "Release", "net35", "WolMultiplayer.dll");
            if (!File.Exists(built) || Sources(root).Any(f => File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(built)))
            {
                T.Skip("no Release build of these sources");
                return;
            }
            using (var file = new PEReader(File.OpenRead(built)))
            {
                var data = file.GetMetadataReader();
                var types = data.TypeDefinitions.Select(data.GetTypeDefinition)
                    .Select(t => data.GetString(t.Namespace) + "." + data.GetString(t.Name)).ToList();
                T.Check(types.Contains("WolMultiplayer.Plugin"), "it is the mod");
                T.Equal("", string.Join(", ", types.Where(t => t.StartsWith("WolMultiplayer.AutoTest"))), "types of tests");
            }
        }
    }
}

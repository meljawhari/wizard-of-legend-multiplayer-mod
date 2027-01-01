// A test that reads the source finds it from its own place on the disk. From the folder it is started in it reads whatever lies there: started in another folder,
// NoEndOfARefusedShotWaitsForTheHost judged the old code of that repository (31 December). It was red by chance; it could as well have been green.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.PatchCheck;

namespace WolMultiplayer.Tests
{
    internal static class OwnSourceTests
    {
        private static readonly Regex Elsewhere = new Regex(@"\bGetCurrentDirectory\b|\bEnvironment\s*\.\s*CurrentDirectory\b|\bCallerFilePath\b");

        // What is read by a path that begins with a name in quotes, or with a constant that is one.
        private static readonly Regex Read = new Regex(
            @"\b(?:File|Directory)\s*\.\s*(?:Read\w*|Open\w*|Exists|Enumerate\w*|Get(?:Files|Directories|FileSystemEntries))\(\s*(?:Path\.Combine\(\s*)?(?:@?""(?<path>[^""]*)""|(?<name>\w+)\s*[,)])|" +
            @"\bnew\s+(?:DirectoryInfo|FileInfo|StreamReader)\(\s*(?:Path\.Combine\(\s*)?(?:@?""(?<path>[^""]*)""|(?<name>\w+)\s*[,)])");

        private static readonly Regex Constant = new Regex(@"\b(?:const|static\s+readonly)\s+string\s+(?<name>\w+)\s*=\s*@?""(?<path>[^""]*)""");

        private static string[] Faults(string code)
        {
            code = Regex.Replace(code, @"^\s*//.*$", "", RegexOptions.Multiline);
            var constants = Constant.Matches(code).GroupBy(m => m.Groups["name"].Value).ToDictionary(g => g.Key, g => g.First().Groups["path"].Value);
            var read = Read.Matches(code).Where(m => (m.Groups["path"].Success ? m.Groups["path"].Value : constants.GetValueOrDefault(m.Groups["name"].Value)) is string path && !Path.IsPathRooted(path));
            return Elsewhere.Matches(code).Concat(read).Select(m => m.Value).ToArray();
        }

        [Test]
        private static void NoTestLooksForTheSourceInTheFolderItIsStartedIn()
        {
            string root = InteractionTests.Root();
            var files = new[] { "WolMultiplayer.Tests", "tools" }.SelectMany(top => Directory.GetFiles(Path.Combine(root, top), "*.cs", SearchOption.AllDirectories))
                .Select(file => (Path: file, Name: Path.GetRelativePath(root, file).Replace('\\', '/')))
                .Where(file => !Regex.IsMatch(file.Name, "/(bin|obj)/") && Regex.IsMatch(file.Name, "^WolMultiplayer.Tests/|/tests/", RegexOptions.IgnoreCase) && !file.Name.EndsWith("/OwnSourceTests.cs")).ToList();
            T.Check(files.Count > 100 && files.Any(file => file.Name.StartsWith("tools/")), "the tests are there: " + files.Count);
            var faults = files.SelectMany(file => Faults(File.ReadAllText(file.Path)).Select(fault => file.Name + ": " + fault)).ToList();
            T.Check(faults.Count == 0, "read from the folder of the test itself (InteractionTests.Root): " + string.Join("; ", faults));
        }

        [Test]
        private static void EachWayOfLookingElsewhereIsFound()
        {
            foreach (string bad in new[]
            {
                "string? root = Directory.GetCurrentDirectory();", "var root = Environment.CurrentDirectory;", "string Folder([CallerFilePath] string here = \"\")",
                "Directory.GetFiles(\"WolMultiplayer/AutoTest\", \"*.cs\")", "File.ReadAllLines(Path.Combine(\"coverage\", \"dice.tsv\"))",
                "const string List = \"coverage/dice.tsv\"; void A() { File.ReadAllText(List); }", "new DirectoryInfo(\"scripts\")",
            }) T.Equal(1, Faults(bad).Length, bad);
            foreach (string good in new[]
            {
                "File.ReadAllText(Path.Combine(InteractionTests.Root(), \"coverage/dice.tsv\"))", "// not Directory.GetCurrentDirectory()", "File.ReadAllText(file)", "File.Exists(@\"C:\\Windows\\win.ini\")",
            }) T.Equal(0, Faults(good).Length, good);
        }

        [Test]
        private static void PatchCheckReadsTheListsOfTheRepositoryItWasBuiltIn()
        {
            string root = InteractionTests.Root(), built = Path.Combine(root, "tools", "PatchCheck", "bin", "Debug", "net35") + Path.DirectorySeparatorChar;
            T.Check(OwnFolder.Fault(built, root) == null && OwnFolder.Fault(built, root + "/") == null && OwnFolder.Fault(built, root.ToLowerInvariant()) == null, "its own");
            string other = Path.GetTempPath();
            T.Check(OwnFolder.Fault(built, other)?.Contains("start it in its own repository") == true, "another one");
            T.Check(OwnFolder.Fault(built, Path.Combine(root, "tools")) != null, "a folder of its own that has no lists");
            T.Check(OwnFolder.Fault(other, other)?.Contains("does not lie in a repository") == true, "none");
        }
    }
}

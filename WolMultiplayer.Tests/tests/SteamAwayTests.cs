using System;
using System.IO;
using System.Linq;

namespace WolMultiplayer.Tests
{
    // A test game never signs in to Steam by itself, and nothing of that is in what players get: the whole file is #if DEBUG, its one caller comes after the question for a scenario.
    internal static class SteamAwayTests
    {
        private static string Read(string file) =>
            File.ReadAllText(Path.Combine(HarnessTests.Repository(), file.Replace('/', Path.DirectorySeparatorChar))).Replace("\r\n", "\n");

        private static bool TestsOnly(string text) => text.StartsWith("#if DEBUG\n", StringComparison.Ordinal) && text.TrimEnd().EndsWith("\n#endif", StringComparison.Ordinal)
            && text.Split('\n').Count(l => l.StartsWith("#", StringComparison.Ordinal)) == 2;

        [Test]
        private static void PlayersGetNoneOfIt()
        {
            string away = Read("WolMultiplayer/AutoTest/SteamAway.cs"), sandbox = Read("WolMultiplayer/AutoTest/SaveSandbox.cs");
            T.Check(TestsOnly(away) && TestsOnly(sandbox), "both files are in test builds only");
            T.Check(!TestsOnly(away.Replace("#if DEBUG\n", "")), "one that is in every build is found");

            string root = Path.Combine(HarnessTests.Repository(), "WolMultiplayer");
            string callers = string.Join(", ", Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && File.ReadAllText(f).Contains("SteamAway.Install("))
                .Select(f => Path.GetFileName(f)!).ToArray());
            T.Equal("SaveSandbox.cs", callers, "who installs it");
            int asks = sandbox.IndexOf("if (Installed || scenario.Length == 0) return;", StringComparison.Ordinal), goes = sandbox.IndexOf("InstallAt(Application.persistentDataPath, tag);", StringComparison.Ordinal);
            T.Check(asks > 0 && asks < goes, "without a scenario nothing is installed");
            T.Check(sandbox.IndexOf("SteamAway.Install(", StringComparison.Ordinal) is int at && at > sandbox.IndexOf("private static void InstallAt(", StringComparison.Ordinal)
                && at < sandbox.IndexOf("            Installed = true;", StringComparison.Ordinal), "it belongs to the sandbox: a failure ends the game");
        }

        [Test]
        private static void EveryPluginOfATestHasIt()
        {
            string root = HarnessTests.Repository();
            foreach (string project in Directory.GetFiles(Path.Combine(root, "tools"), "*.csproj", SearchOption.AllDirectories).Where(f => File.ReadAllText(f).Contains("SaveSandbox.cs")))
                T.Check(File.ReadAllText(project).Contains("SteamAway.cs"), Path.GetFileName(project) + " has SteamAway beside the sandbox");
            string common = Read("scripts/lane-common.ps1");
            int gate = common.IndexOf("function Assert-Sandboxed(", StringComparison.Ordinal);
            T.Check(common.IndexOf("IndexOf(\"SteamAway\"", gate, StringComparison.Ordinal) is int asks && asks > gate && asks < common.IndexOf("\n}", gate, StringComparison.Ordinal), "the harness starts no game without it");
        }
    }
}

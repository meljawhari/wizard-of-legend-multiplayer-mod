using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // The owner may play on the real save while tests run. The game saves with File.Create, which fails while anybody reads the file:
    // so nothing of the tests may open a file of the real save but the two functions that ask first. Their rules, the judgement of a changed
    // save and the window in the registry are tried with made-up games and a made-up save in the self-test of run-autotest.ps1.
    internal static class OwnerPlaysTests
    {
        private static readonly Regex Opens = new Regex(@"File(Stream|\.Open\w*|\.Read\w*|\.Copy)?\(|FileStream\(|StreamReader\(");

        private static string Body(string text, string begin)
        {
            int at = text.IndexOf(begin, StringComparison.Ordinal);
            T.Check(at >= 0, "is there: " + begin);
            if (at < 0) return "";
            int end = text.IndexOf("\n" + new string(' ', begin.Length - begin.TrimStart().Length) + "}", at, StringComparison.Ordinal);
            return text.Substring(at, (end < 0 ? text.Length : end) - at);
        }

        private static string OpenedIn(string sandbox) => string.Join(", ",
            new[] { "        private static Dictionary<string, string> Snapshot()", "        private static string State(string path)", "        internal static string? RealSaveChange()" }
                .Where(f => Opens.IsMatch(Body(sandbox, f))).ToArray());

        [Test]
        private static void ATestGameNeverOpensTheRealSave()
        {
            string file = Path.Combine(HarnessTests.Repository(), "WolMultiplayer/AutoTest/SaveSandbox.cs".Replace('/', Path.DirectorySeparatorChar));
            string text = File.ReadAllText(file).Replace("\r\n", "\n");
            T.Equal("", OpenedIn(text), "opens a file of the real save");
            const string time = "var file = new FileInfo(path);";
            T.Check(text.Contains(time), "the time and the length are asked");
            T.Equal("        private static string State(string path)", OpenedIn(text.Replace(time, "var file = new FileStream(path, FileMode.Open);")), "one that opens it is found");
        }

        // Every other use of the real save's folder in the scripts goes through these.
        private static readonly string[] Ask = { "Get-RealSaveHashes", "Copy-RealSave", "Copy-RealSaveForRun" };

        private static string Strays(string name, string text) => string.Join("; ", text.Split('\n')
            .Where(line => line.Contains("$RealSaveRoot") && !line.TrimStart().StartsWith("#", StringComparison.Ordinal))
            .Where(line => !Ask.Any(f => line.Contains("function " + f + "(")) && !line.Contains("$RealSaveRoot = ") && !line.Contains("Assert-DiskSpace") && !line.Contains("nothing to guard"))
            .Select(line => name + ": " + line.Trim()).ToArray());

        [Test]
        private static void TheScriptsOpenTheRealSaveInOnePlaceOnly()
        {
            string scripts = Path.Combine(HarnessTests.Repository(), "scripts");
            foreach (string file in Directory.GetFiles(scripts, "*.ps1"))
                T.Equal("", Strays(Path.GetFileName(file), File.ReadAllText(file).Replace("\r\n", "\n")), "uses the real save's folder by itself");
            T.Check(Strays("x", "    Copy-Item \"$RealSaveRoot\\1\\GameData.gd\" $there").Length > 0, "one that does is found");

            string common = File.ReadAllText(Path.Combine(scripts, "lane-common.ps1")).Replace("\r\n", "\n");
            foreach (string f in new[] { "function Get-RealSaveHashes(", "function Copy-RealSave(" })
            {
                string body = Body(common, f);
                int ask = body.IndexOf("(& $plays)", StringComparison.Ordinal), open = body.IndexOf(f.Contains("Copy") ? "FileStream" : "Get-SharedFileHash", StringComparison.Ordinal);
                T.Check(ask > body.IndexOf("foreach", StringComparison.Ordinal) && ask < open, f + " asks before each file, not once");
            }
        }

        [Test]
        private static void TheVolumeMixerLeavesTheOwnersGameAlone()
        {
            string text = File.ReadAllText(Path.Combine(HarnessTests.Repository(), "scripts", "mute-games.ps1"));
            Match rule = Regex.Match(text, "MainModule\\.FileName, @\"([^\"]+)\"");
            T.Check(rule.Success, "the rule is there");
            bool Muted(string path) => Regex.IsMatch(path, rule.Groups[1].Value, RegexOptions.IgnoreCase);
            T.Check(Muted(@"C:\WoL-Lanes\L0\i1\WizardOfLegend.exe"), "a test game");
            T.Check(!Muted(@"D:\SteamLibrary\steamapps\common\Wizard of Legend\WizardOfLegend.exe"), "the game of Steam");
            T.Check(!Muted(@"C:\WoL-P2\WizardOfLegend.exe"), "the second copy");
        }
    }
}

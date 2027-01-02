using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace WolMultiplayer.Tests
{
    // scripts/setup-p2-folder.ps1 with a made-up game. The second copy only links to the game's data; running
    // the script again must take the link away and never what it leads to.
    [StartsPrograms]
    internal static class SetupScriptTests
    {
        [Test]
        public static void RunningItAgainKeepsTheGameFiles()
        {
            string? script = Script();
            if (script == null || Environment.OSVersion.Platform != PlatformID.Win32NT) { T.Skip("needs Windows and the repository's scripts folder"); return; }
            string root = Path.Combine(Path.GetTempPath(), "wol-setup-test-" + Guid.NewGuid().ToString("N"));
            string game = Path.Combine(root, "game"), copy = Path.Combine(root, "copy"), emulator = Path.Combine(root, "emulator");
            string data = Path.Combine(game, "WizardOfLegend_Data"), level = Path.Combine(data, "level0");
            string link = Path.Combine(copy, "WizardOfLegend_Data");
            try
            {
                Directory.CreateDirectory(data);
                Directory.CreateDirectory(emulator);
                File.WriteAllText(level, "the game's own");
                File.WriteAllText(Path.Combine(game, "WizardOfLegend.exe"), "not a program");
                File.WriteAllText(Path.Combine(emulator, "steam_api64.dll"), "not a library");
                for (int run = 1; run <= 2; run++)
                {
                    int exit = Run(script, game, copy, emulator, out string said);
                    T.Check(exit == 0, $"run {run} ends well: {said}");
                    T.Check(File.Exists(level), $"the game's data is there after run {run}");
                    T.Check(File.Exists(Path.Combine(link, "level0")), $"the copy sees the data after run {run}");
                }

                // A real folder in the link's place is somebody's data.
                Directory.Delete(link, false);
                Directory.CreateDirectory(link);
                File.WriteAllText(Path.Combine(link, "mine"), "a player's");
                T.Check(Run(script, game, copy, emulator, out _) != 0, "refuses a real folder");
                T.Check(File.Exists(Path.Combine(link, "mine")), "and leaves it alone");
            }
            finally
            {
                // The link first, or deleting the rest could follow it.
                if (Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0) Directory.Delete(link, false);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        // A loader that does not fit the BepInEx beside it starts the game without the mod, on the real save. Gale puts such a one
        // into the owner's game folder: no lane may be set up with it, a lane has its loader from LoaderDir, and no game starts beside one.
        [Test]
        public static void NoLaneGetsALoaderThatWouldNotLoadTheMod()
        {
            string? script = Script("setup-lane.ps1");
            if (script == null || Environment.OSVersion.Platform != PlatformID.Win32NT) { T.Skip("needs Windows and the repository's scripts folder"); return; }
            string root = Path.Combine(Path.GetTempPath(), "wol-loader-test-" + Guid.NewGuid().ToString("N"));
            string game = Path.Combine(root, "game"), kept = Path.Combine(root, "kept"), lanes = Path.Combine(root, "lanes");
            string lane = Path.Combine(lanes, "L0", "i1"), link = Path.Combine(lane, "WizardOfLegend_Data");
            try
            {
                Directory.CreateDirectory(Path.Combine(game, "WizardOfLegend_Data"));
                Directory.CreateDirectory(Path.Combine(game, "BepInEx", "core"));
                File.WriteAllText(Path.Combine(game, "WizardOfLegend.exe"), "not a program");
                File.WriteAllText(Path.Combine(game, "steam_api64.dll"), "not a library");
                // BepInEx 5.4.23 as far as the scripts look: the namespace of the loader's version 4.
                File.WriteAllBytes(Path.Combine(game, "BepInEx", "core", "BepInEx.Preloader.dll"), Encoding.ASCII.GetBytes("\0Doorstop\0"));
                Loader(kept, 4);
                Loader(game, 3);
                string Options(string loader) => $"-Lane 0 -Instances 1 -GameDir \"{game}\" -LaneRoot \"{lanes}\" -LoaderDir \"{loader}\"";

                T.Check(RunWith(script, Options(game), out string said) != 0 && said.Contains("needs version 4"), "a manager's loader in the game folder: " + said);
                T.Check(!Directory.Exists(lanes), "and nothing is made");

                T.Check(RunWith(script, Options(kept), out said) == 0, "the kept loader: " + said);
                T.Equal(File.ReadAllText(Path.Combine(kept, "winhttp.dll")), File.ReadAllText(Path.Combine(lane, "winhttp.dll")), "the lane has the kept one");
                T.Equal(File.ReadAllText(Path.Combine(kept, "doorstop_config.ini")), File.ReadAllText(Path.Combine(lane, "doorstop_config.ini")), "and its settings");

                // A lane that is there already, asked before a run and again right before a start.
                string common = Path.Combine(Path.GetDirectoryName(script)!, "lane-common.ps1");
                string ask = Path.Combine(root, "ask.ps1");
                File.WriteAllText(ask, "param($how)\n$ErrorActionPreference = 'Stop'\n. '" + common + "'\n$plan = Get-LanePlan '" + lanes + "' 0 1 ''\n" +
                    "if ($how -eq 'ready') { Assert-LaneReady $plan } else { Set-CfgKey $plan.Instances[0].Cfg 'AutoTest' 'Scenario' 'x'; Set-CfgKey $plan.Instances[0].Cfg 'AutoTest' 'InstanceTag' 'L0-i1'; Assert-Sandboxed $plan.Instances[0].Dir 'L0-i1' }\n");
                T.Check(RunWith(ask, "ready", out said) == 0, "a lane that fits is ready: " + said);
                foreach (int version in new[] { 3, 0 })
                {
                    Loader(lane, version);
                    T.Check(RunWith(ask, "ready", out said) != 0 && said.Contains("loader:"), $"not ready beside {version}: " + said);
                    T.Check(RunWith(ask, "start", out said) != 0 && said.Contains("loader:"), $"and no start beside {version}: " + said);
                }
                Loader(lane, 4);
                File.WriteAllText(Path.Combine(lane, "doorstop_config.ini"), "[UnityDoorstop]\ntargetAssembly=BepInEx\\core\\BepInEx.Preloader.dll\n");
                T.Check(RunWith(ask, "ready", out said) != 0 && said.Contains("target_assembly"), "the settings of the other version: " + said);
            }
            finally
            {
                if (Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0) Directory.Delete(link, false);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        // The argument names that the real winhttp.dll of each version holds, and the settings that it reads. 0: neither.
        private static void Loader(string folder, int version)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "winhttp.dll"), Encoding.Unicode.GetBytes(version == 4 ? "--doorstop-target-assembly\0" : version == 3 ? "--doorstop-target\0" : "something"));
            File.WriteAllText(Path.Combine(folder, "doorstop_config.ini"), version == 4 ? "[General]\nenabled = true\ntarget_assembly=BepInEx\\core\\BepInEx.Preloader.dll\n"
                : "[UnityDoorstop]\nenabled=true\ntargetAssembly=BepInEx\\core\\BepInEx.Preloader.dll\n");
        }

        // The rules of the harness itself. It writes to a folder of its own, not to the registry (that needs -SelfTestRegistry).
        [Test]
        public static void TheHarnessPassesItsSelfTest()
        {
            string? script = Script("run-autotest.ps1");
            if (script == null || Environment.OSVersion.Platform != PlatformID.Win32NT) { T.Skip("needs Windows and the repository's scripts folder"); return; }
            string noRuns = Path.Combine(Path.GetTempPath(), "wol-no-runs-" + Guid.NewGuid().ToString("N"));
            int exit = RunWith(script, $"-SelfTest -SelfTestRuns \"{noRuns}\"", out string said);
            T.Check(exit == 0 && said.Contains("SELF-TEST: PASS"), "self-test: " + said);
        }

        // start-in-background.ps1 hands the size of the window to the game on its command line.
        [Test]
        public static void AProgramGetsItsArguments()
        {
            string? script = Script("start-in-background.ps1");
            if (script == null || Environment.OSVersion.Platform != PlatformID.Win32NT) { T.Skip("needs Windows and the repository's scripts folder"); return; }
            string file = Path.Combine(Path.GetTempPath(), "wol-arguments-" + Guid.NewGuid().ToString("N") + ".txt");
            string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
            try
            {
                int exit = RunWith(script, $"-Exe \"{shell}\" -Arguments \"/c echo -screen-width 1344 -screen-height 576> {file}\" -KeepSeconds 1", out string said);
                string got = "";
                for (int i = 0; i < 100 && got.Length == 0; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    try { if (File.Exists(file)) got = File.ReadAllText(file).Trim(); }
                    catch (IOException) { }
                }
                T.Check(exit == 0, "starts: " + said);
                T.Equal("-screen-width 1344 -screen-height 576", got, "what the program was told");
            }
            finally { File.Delete(file); }
        }

        // launch-second-instance.ps1 with a made-up second copy: it needs no first game, and asks nothing of one.
        [Test]
        public static void TheSecondCopyStartsWithoutTouchingAnotherGame()
        {
            string? script = Script("launch-second-instance.ps1");
            if (script == null || Environment.OSVersion.Platform != PlatformID.Win32NT) { T.Skip("needs Windows and the repository's scripts folder"); return; }
            string root = Path.Combine(Path.GetTempPath(), "wol-launch-test-" + Guid.NewGuid().ToString("N"));
            string exe = Path.Combine(root, "WolSecondCopyTest.exe"); // not the game's name, in case one runs
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            Process? running = null;
            try
            {
                Directory.CreateDirectory(root);
                T.Check(RunWith(script, $"-P2Exe \"{exe}\"", out string said) != 0 && said.Contains("not found"), "a copy that is not there: " + said);

                File.Copy(Path.Combine(system, "rundll32.exe"), exe); // ends at once without a window
                T.Check(RunWith(script, $"-P2Exe \"{exe}\"", out said) == 0 && said.Contains("PID"), "starts: " + said);
                File.Copy(Path.Combine(system, "PING.EXE"), Path.Combine(root, "WolSecondCopyTest2.exe"));

                exe = Path.Combine(root, "WolSecondCopyTest2.exe");
                // Ten minutes: with one of them it was over once before the script looked, on a busy computer (2026-12-30), and the script rightly started a copy.
                running = Process.Start(new ProcessStartInfo(exe, "-n 600 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                int refused = RunWith(script, $"-P2Exe \"{exe}\"", out said);
                T.Check(!running!.HasExited, "the copy that runs already is left alone" + (running.HasExited ? $"; it ended by itself after {(running.ExitTime - running.StartTime).TotalSeconds:F1} s with {running.ExitCode}" : ""));
                T.Check(refused != 0 && said.Contains("already"), "a copy that runs already: " + said);
                T.Check(!File.ReadAllText(script).Contains("mutex", StringComparison.OrdinalIgnoreCase), "no lock of another game is closed");
            }
            finally
            {
                if (running != null)
                {
                    if (!running.HasExited) running.Kill();
                    running.WaitForExit();
                    running.Dispose();
                }
                for (int i = 0; i < 20 && Directory.Exists(root); i++)
                    try { Directory.Delete(root, true); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { System.Threading.Thread.Sleep(100); }
            }
        }

        private static string? Script(string name = "setup-p2-folder.ps1")
        {
            for (var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); folder != null; folder = folder.Parent)
            {
                string path = Path.Combine(Path.Combine(folder.FullName, "scripts"), name);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private static int Run(string script, string game, string copy, string emulator, out string said) =>
            RunWith(script, $"-GameDir \"{game}\" -P2Dir \"{copy}\" -GoldbergDir \"{emulator}\"", out said);

        private static int RunWith(string script, string options, out string said)
        {
            var start = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" {options}")
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            using (var process = Process.Start(start)!)
            {
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!Wait.ForProgram(() => process.WaitForExit(200)))
                {
                    process.Kill(true);
                    throw new TimeoutException($"{Path.GetFileName(script)} still ran after five minutes");
                }
                process.WaitForExit();
                said = output.Result + errors.Result;
                return process.ExitCode;
            }
        }
    }
}

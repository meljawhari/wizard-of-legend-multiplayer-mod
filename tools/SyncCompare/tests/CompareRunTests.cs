using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SyncCompare.Tests
{
    // scripts/compare-run.ps1 on run folders made up here: which part of which session it compares, and what it says of the rest.
    internal static class CompareRunTests
    {
        private const string AsTool = "WOL_TESTS_AS_SYNCCOMPARE";

        // The tests are built from the comparer's own sources, so the script gets this very assembly as its tool.
        [ModuleInitializer]
        internal static void BeTheTool()
        {
            if (Environment.GetEnvironmentVariable(AsTool) != "1") return;
            int code = Program.Run(Environment.GetCommandLineArgs().Skip(1).ToArray(), Console.Out);
            Console.Out.Flush();
            Environment.Exit(code);
        }

        private static string? Script()
        {
            for (var at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent)
                if (File.Exists(Path.Combine(at.FullName, "scripts", "compare-run.ps1"))) return Path.Combine(at.FullName, "scripts", "compare-run.ps1");
            return null;
        }

        private const int SilentMs = 5005;

        // A run in which the guest heard nothing from "cut" on, and whose own screen went on for 5 s with a health that the host's never had.
        private static (int Code, string Last, string Report) Judge(string scenario, double? cut, double? syncFrom = null, string note = "", bool whole = true, bool log = true, double wrongAt = 0)
        {
            string run = Path.Combine(Directory.CreateTempSubdirectory("CompareRun").FullName, "2027-01-01_00-00-00_L0_" + scenario);
            try
            {
                string Folder(string name) => Directory.CreateDirectory(Path.Combine(run, name)).FullName;
                var s = new Session(150);
                long At(double t) => Session.T0 + (long)(t * 1000);
                Ev Health(double t, string hp = "7") => new() { T = At(t), Kind = "hp", Key = "w1", F = new[] { hp } };
                if (wrongAt > 0) s.Guest.AddRange(new[] { Health(wrongAt), Health(wrongAt + 2, "80") });
                if (cut is { } gone)
                {
                    long end = At(gone) + SilentMs;
                    s.Guest.RemoveAll(e => e.T > end);
                    s.Guest.Add(Health(gone + 1.5));
                    s.Guest.Add(new Ev { T = end, Kind = "feel", Key = "-", F = new[] { "frameMs", "8.00" } });
                }
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                File.WriteAllText(Path.Combine(Folder("recordings_host"), "rec_host_slot0_20270101-000000.wolrec"), s.HostText());
                File.WriteAllText(Path.Combine(Folder("recordings_client2"), "rec_guest_slot1_20270101-000001.wolrec"), s.GuestText());
                var notes = new List<string>();
                if (syncFrom is { } from) notes.Add($"[Info   :Wol Multiplayer] [AUTOTEST] note sync-from {At(from)}");
                if (note != "") notes.Add("[Info   :Wol Multiplayer] [AUTOTEST] note " + note);
                File.WriteAllLines(Path.Combine(run, "transcript_host.txt"), notes);
                File.WriteAllText(Path.Combine(run, "transcript_client2.txt"), "");
                var said = new List<string> { "[Info   :Wol Multiplayer] [Recorder] on (whole session: True, last 30 s: False)" };
                if (cut != null) said.Add($"[Error  :Wol Multiplayer] [Net] Nothing from the host for {SilentMs} ms - the connection is lost.");
                said.Add("[Info   :Wol Multiplayer] [Recorder] off");
                if (log) File.WriteAllLines(Path.Combine(Folder("rawlogs"), "LogOutput_client2.log"), said);

                var start = new ProcessStartInfo("powershell") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (string a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Script()!, "-Path", run, "-Tool", typeof(CompareRunTests).Assembly.Location }) start.ArgumentList.Add(a);
                if (whole) start.ArgumentList.Add("-Whole");
                start.Environment[AsTool] = "1";
                using var script = Process.Start(start)!;
                var errors = script.StandardError.ReadToEndAsync();
                string output = script.StandardOutput.ReadToEnd();
                script.WaitForExit();
                string report = Path.Combine(run, "compare.txt");
                return (script.ExitCode, output.TrimEnd().Split('\n')[^1].Trim(), File.Exists(report) ? File.ReadAllText(report) : errors.Result);
            }
            finally { Directory.Delete(Path.GetDirectoryName(run)!, true); }
        }

        [Test]
        private static void WhatIsLeftOutOfARunIsSaidAndBounded()
        {
            if (!OperatingSystem.IsWindows() || Script() == null) return;
            void Is(string what, (int Code, string Last, string Report) got, int code, params string[] says) =>
                T.Check(got.Code == code && says.All(w => got.Report.Contains(w)), $"{what}: exit {got.Code} instead of {code}, {got.Last}\n{got.Report}");

            // The guest left in the middle of the test, and the host noted much later that all is well again. Its session counts all the same, up to the cut.
            Is("up to the cut", Judge("moments-random-menus", 80, 95), 0, "Left out: the last 5.0 s of this session", "COMPARE: MATCH");
            Is("a fault before the cut", Judge("moments-random-menus", 80, 95, wrongAt: 60), 1, "COMPARE: MISMATCH");
            Is("the line was not cut", Judge("moments-random-menus", null, 95, wrongAt: 60), 1, "COMPARE: MISMATCH");
            // A test that disturbs the line is judged from the host's word on.
            Is("a disturbed line", Judge("fault-lossy-5", null, 70, wrongAt: 60), 0, "Left out:", "the test disturbs the line or stops a game", "COMPARE: MATCH");
            Is("a fault after the word", Judge("fault-lossy-5", null, 50, wrongAt: 60), 1, "COMPARE: MISMATCH");
        }

        // The comparison learns from the guests' logs in the run folder where a line was cut. The run script copied them there only at its end, so every new run of moments-random-menus was red
        // (2027-01-01_04-10-01, both of them), while kept runs, which had their logs, were judged rightly.
        [Test]
        private static void TheLogsAreThereBeforeTheComparison()
        {
            if (Script() is not { } compares) return;
            string text = File.ReadAllText(Path.Combine(Path.GetDirectoryName(compares)!, "run-autotest.ps1"));
            int call = text.IndexOf("\"compare-run.ps1\") -Path $runDir", StringComparison.Ordinal), made = text.IndexOf("function Save-Logs", StringComparison.Ordinal);
            int saves = call < 0 ? -1 : text.LastIndexOf("    Save-Logs", call, StringComparison.Ordinal);
            T.Check(call > 0 && made > 0 && saves > made && call - saves < 120, $"the logs are not copied right before the comparison: made at {made}, saved at {saves}, compared at {call}");
            T.Check(text.Substring(Math.Max(made, 0)).Contains("rawlogs\\LogOutput_$($inst.Role).log"), "they go somewhere else than where the comparison reads");
        }

        [Test]
        private static void AShortWindowWithoutAReasonIsRed()
        {
            if (!OperatingSystem.IsWindows() || Script() == null) return;
            // Nothing tells where the lines were cut: only what comes after the host's word can be judged, 15 s of 100.
            var got = Judge("moments-random-menus", null, 85, log: false);
            T.Check(got.Code == 2 && got.Last.Contains("nothing says why"), $"a short window is good: {got.Code} {got.Last}\n{got.Report}");
            got = Judge("moments-random-menus", null, 85, log: false, whole: false);
            T.Check(got.Code == 0 && got.Report.Contains("nothing says why"), $"an old run is judged otherwise than before: {got.Code} {got.Last}");
            got = Judge("moments-random-menus", null, 85, "compares-less the host is alone for most of it", log: false);
            T.Check(got.Code == 0 && got.Report.Contains("less by intent: the host is alone for most of it"), $"a written reason does not count: {got.Code} {got.Last}");
        }
    }
}

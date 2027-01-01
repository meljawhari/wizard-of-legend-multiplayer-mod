// Measures the unit tests (WolMultiplayer.Tests) without a package or a download: compiles them
// together with the mod files they link, with counters added in memory. No source file is changed.
//
//   dotnet run --project tools/UnitCoverage                    which statements and conditions the tests go through
//   dotnet run --project tools/UnitCoverage -- changes [file]  flips comparisons and moves numbers by one, one at a
//                                                              time, and lists the changes that no test notices
// Files to leave out of "changes" because their tests wait for real connections: see Slow.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace UnitCoverage
{
    internal static class Program
    {
        private const int MostPasses = 40;
        private const int ChangeTimeoutMs = 60000;    // an endless loop counts as noticed
        private const int Workers = 6;
        private static readonly string[] Slow =
            { "UdpTransport.cs", "TcpTransport.cs", "SteamTransport.cs", "SteamLobby.cs", "HostTransports.cs", "NetThread.cs", "LoopbackSteam.cs" };

        private static int Main(string[] args)
        {
            string root = AppContext.BaseDirectory;
            while (!Directory.Exists(Path.Combine(root, "WolMultiplayer.Tests")))
                root = Path.GetDirectoryName(root.TrimEnd('\\', '/')) ?? throw new DirectoryNotFoundException("WolMultiplayer.Tests");
            Environment.SetEnvironmentVariable("UNIT_COVERAGE_ROOT", root); // for Probe
            bool changes = args.Length > 0 && args[0] == "changes";
            string only = changes && args.Length > 1 ? args[1] : "";

            string project = Path.Combine(root, "WolMultiplayer.Tests");
            using var info = JsonDocument.Parse(Run("dotnet", root, "msbuild", project, "-getItem:Compile", "-getProperty:DefineConstants"));
            string[] constants = info.RootElement.GetProperty("Properties").GetProperty("DefineConstants").GetString()!.Split(';');
            var files = info.RootElement.GetProperty("Items").GetProperty("Compile").EnumerateArray()
                .Select(i => i.GetProperty("FullPath").GetString()!).ToList();
            string mod = Path.Combine(root, "WolMultiplayer") + Path.DirectorySeparatorChar;

            var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: constants);
            SyntaxTree Tree(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(file), parse, file);
            var measured = files.Where(f => f.StartsWith(mod, StringComparison.OrdinalIgnoreCase))
                .Where(f => !changes || (only.Length > 0 ? Path.GetFileName(f) == only : !Slow.Contains(Path.GetFileName(f))))
                .Select(Tree).ToList();
            var measuredPaths = new HashSet<string>(measured.Select(t => t.FilePath));
            var others = files.Where(f => !measuredPaths.Contains(f)).Append(Path.Combine(AppContext.BaseDirectory, "Probe.cs"))
                .Select(Tree).ToList();

            string work = Path.Combine(Path.GetTempPath(), "unit-coverage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                var sites = new Dictionary<string, Site>();
                string dll = Compile(measured, others, sites, changes, work, Path.Combine(mod, "lib", "LiteNetLib.dll"));
                string map = Path.Combine(work, "map.txt");
                Run("dotnet", work, dll, "map", map);
                var lines = File.ReadAllLines(map).Select(l => l.Split('\t')).ToList();
                foreach (var failed in lines.Where(l => l[0] == "test" && l[3] == "FAIL")) Console.WriteLine($"FAILS without any change: {failed[1]}");
                var used = sites.Values.Where(s => !s.Off).ToList();
                return changes ? Changes(used, lines, dll, work) : Coverage(used, lines);
            }
            finally { Directory.Delete(work, true); }
        }

        // Takes back what the compiler refuses until it takes the rest.
        private static string Compile(List<SyntaxTree> measured, List<SyntaxTree> others, Dictionary<string, Site> sites,
            bool changes, string work, string library)
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(p => !Path.GetFileName(p).StartsWith("Microsoft.CodeAnalysis")).Append(library)
                .Select(p => MetadataReference.CreateFromFile(p)).ToList();
            var options = new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "WolMultiplayer.Tests.Probe",
                nullableContextOptions: NullableContextOptions.Enable, optimizationLevel: OptimizationLevel.Release);
            for (int pass = 0; pass < MostPasses; pass++)
            {
                var trees = measured.Select(t => t.WithRootAndOptions(new Rewriter(t, sites, changes).Visit(t.GetRoot())!, t.Options)).ToList();
                string dll = Path.Combine(work, "tests.dll");
                var result = CSharpCompilation.Create("tests", trees.Concat(others), references, options).Emit(dll);
                if (result.Success)
                {
                    File.Copy(library, Path.Combine(work, Path.GetFileName(library)));
                    string own = Path.Combine(AppContext.BaseDirectory, "UnitCoverage.runtimeconfig.json");
                    File.Copy(own, Path.Combine(work, "tests.runtimeconfig.json"));
                    return dll;
                }
                bool any = false;
                foreach (var error in result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
                    any |= TakeBack(error, sites);
                if (!any)
                    throw new InvalidOperationException(string.Join("\n", result.Diagnostics
                        .Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
            }
            throw new InvalidOperationException("The measured tests do not compile.");
        }

        private static bool TakeBack(Diagnostic error, Dictionary<string, Site> sites)
        {
            var node = error.Location.SourceTree?.GetRoot().FindNode(error.Location.SourceSpan, getInnermostNodeForTie: true);
            if (node == null) return false;
            var marked = node.AncestorsAndSelf().FirstOrDefault(n => n.HasAnnotations(Rewriter.Mark))
                         ?? node.AncestorsAndSelf().Select(n => n.DescendantNodes().FirstOrDefault(d => d.HasAnnotations(Rewriter.Mark))).FirstOrDefault(n => n != null);
            if (marked == null) return false;
            string mark = marked.GetAnnotations(Rewriter.Mark).First().Data!;
            var site = sites.Values.First(s => $"{s.Kind}|{s.Number}" == mark);
            if (site.Off) return false;
            return site.Off = true;
        }

        private static HashSet<int> Numbers(string text) =>
            new HashSet<int>(text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));

        private static int Coverage(List<Site> sites, List<string[]> lines)
        {
            HashSet<int> Of(string kind) => Numbers(lines.First(l => l[0] == kind)[1]);
            var ran = Of("ran");
            var wasTrue = Of("true");
            var wasFalse = Of("false");
            bool Hit(Site s) => ran.Contains(s.Number);
            int Sides(Site s) => (wasTrue.Contains(s.Number) ? 1 : 0) + (wasFalse.Contains(s.Number) ? 1 : 0);

            Console.WriteLine("file\tstatements\trun\t%\tcondition sides\tseen\t%");
            string Row(string name, List<Site> its)
            {
                var statements = its.Where(s => s.Kind == SiteKind.Statement).ToList();
                var conditions = its.Where(s => s.Kind == SiteKind.Condition).ToList();
                int hit = statements.Count(Hit), sides = conditions.Sum(Sides);
                string Percent(int part, int all) => all == 0 ? "-" : (100 * part / all).ToString();
                return $"{name}\t{statements.Count}\t{hit}\t{Percent(hit, statements.Count)}\t{2 * conditions.Count}\t{sides}\t{Percent(sides, 2 * conditions.Count)}";
            }
            foreach (var file in sites.GroupBy(s => s.File).OrderBy(g => g.Key)) Console.WriteLine(Row(file.Key, file.ToList()));
            Console.WriteLine(Row("all", sites));

            Console.WriteLine("\nNot reached:");
            foreach (var member in sites.OrderBy(s => s.File).ThenBy(s => s.Line).GroupBy(s => (s.File, s.Member)))
            {
                var missing = member.Where(s => s.Kind == SiteKind.Statement && !Hit(s)).Select(s => s.Line.ToString()).Distinct().ToList();
                var half = member.Where(s => s.Kind == SiteKind.Condition && Sides(s) == 1)
                    .Select(s => $"line {s.Line} never {(wasTrue.Contains(s.Number) ? "false" : "true")}: {s.Text}").ToList();
                if (missing.Count + half.Count == 0) continue;
                Console.WriteLine($"{member.Key.File} {member.Key.Member}" + (missing.Count > 0 ? $": lines {string.Join(",", missing)}" : ""));
                foreach (string line in half) Console.WriteLine("    " + line);
            }
            return 0;
        }

        private static int Changes(List<Site> sites, List<string[]> lines, string dll, string work)
        {
            var tests = lines.Where(l => l[0] == "test").Select(l => (Name: l[1], Ms: int.Parse(l[2]), Reached: Numbers(l[4])))
                .OrderBy(t => t.Ms).ToList();
            var unnoticed = new List<string>();
            int unreached = 0, noticed = 0;
            Parallel.ForEach(sites, new ParallelOptions { MaxDegreeOfParallelism = Workers }, site =>
            {
                var its = tests.Where(t => t.Reached.Contains(site.Number)).Select(t => t.Name).ToArray();
                bool seen = its.Length > 0 && Notices(dll, work, site.Number, its);
                if (seen) { Interlocked.Increment(ref noticed); return; }
                if (its.Length == 0) Interlocked.Increment(ref unreached);
                lock (unnoticed) unnoticed.Add($"{site.File}:{site.Line:D4} {site.Member}: {site.Text}{(its.Length == 0 ? "  [no test comes here]" : "")}");
            });
            unnoticed.Sort(StringComparer.Ordinal);
            foreach (string line in unnoticed) Console.WriteLine(line);
            Console.WriteLine($"{sites.Count} changes: {noticed} noticed, {unnoticed.Count - unreached} not noticed, {unreached} where no test comes");
            return 0;
        }

        private static bool Notices(string dll, string work, int change, string[] tests)
        {
            using var process = Start("dotnet", work, new[] { dll, "change", change.ToString() }.Concat(tests).ToArray());
            process.OutputDataReceived += (_, __) => { };
            process.BeginOutputReadLine();
            if (process.WaitForExit(ChangeTimeoutMs)) return process.ExitCode != 0;
            process.Kill();
            process.WaitForExit();
            return true;
        }

        private static Process Start(string program, string folder, string[] args)
        {
            var start = new ProcessStartInfo(program) { WorkingDirectory = folder, RedirectStandardOutput = true, UseShellExecute = false };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            return Process.Start(start)!;
        }

        private static string Run(string program, string folder, params string[] args)
        {
            using var process = Start(program, folder, args);
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException($"{program} {string.Join(" ", args)} failed:\n{output}");
            return output;
        }
    }
}

// The results of the runs that were read before, so that only new ones have to be compared. A result
// counts as long as the run's files, this program and the rules of tools/SyncCompare are the same.
// One line per fact: run, state of its files, what, then kind, id, slot and mode of a thing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

internal static class RunCache
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    /// <summary>Changes with every build of other code, with the rules and with coverage/shown-by.tsv.</summary>
    internal static string Program(string shownBy = "")
    {
        byte[] rules = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "rules.default.json"));
        return typeof(RunCache).Module.ModuleVersionId + "/" + Convert.ToHexString(SHA256.HashData(rules)) + "/" + Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(shownBy)));
    }

    /// <summary>Names, sizes and times of the files that a result comes from.</summary>
    internal static string StateOf(string folder)
    {
        var files = RunReader.Recordings(folder).Concat(Directory.GetFiles(folder, "coverage_*.txt"))
            .Concat(Directory.GetFiles(folder, "verdict.txt")).Concat(Directory.GetFiles(folder, RunReader.Transcripts)).Select(f => new FileInfo(f));
        string all = string.Join("|", files.Select(f => $"{f.FullName.Substring(folder.Length)},{f.Length},{f.LastWriteTimeUtc.Ticks}"));
        return Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(all)), 0, 8);
    }

    // Empty when there is no cache, or it is from another program or damaged: then every run is read.
    internal static Dictionary<string, (string State, RunResult Result)> Load(string path, string program)
    {
        var known = new Dictionary<string, (string, RunResult)>();
        if (!File.Exists(path)) return known;
        string[] lines = File.ReadAllLines(path);
        // The last line says that the file was written to its end.
        if (lines.Length < 2 || lines[0] != program || lines[^1] != "end") return known;
        foreach (string line in lines.Skip(1).SkipLast(1))
        {
            string[] p = line.Split('\t');
            if (!known.TryGetValue(p[0], out var entry))
                known[p[0]] = entry = (p[1], new RunResult { Run = p[0] });
            var result = entry.Item2;
            switch (p[2])
            {
                case "pairs": result.Clean = int.Parse(p[3]); result.Different = int.Parse(p[4]); break;
                case "tested": result.Tested.Add(UseOf(p)); result.Seen.Add(UseOf(p)); break;
                case "seen": result.Seen.Add(UseOf(p)); break;
                case "passed": result.Passed.Add(UseOf(p)); break;
                case "failed": result.Failed.Add(UseOf(p)); break;
                case "unusable": result.Unusable.Add(p[3]); break;
            }
        }
        return known;
    }

    private static Use UseOf(string[] line) => new Use(line[3], line[4], line[5], line[6]);

    internal static void Save(string path, string program, IEnumerable<(string State, RunResult Result)> runs)
    {
        var text = new StringBuilder(program + "\n");
        foreach (var (state, r) in runs)
        {
            void Line(params string[] fields) => text.Append(r.Run + "\t" + state + "\t" + string.Join("\t", fields) + "\n");
            Line("pairs", r.Clean.ToString(), r.Different.ToString());
            void Uses(string what, IEnumerable<Use> uses)
            {
                foreach (Use u in uses) Line(what, u.Kind, u.Id, u.Slot, u.Mode);
            }
            Uses("tested", r.Tested);
            Uses("seen", r.Seen.Except(r.Tested));
            Uses("passed", r.Passed);
            Uses("failed", r.Failed);
            foreach (string why in r.Unusable) Line("unusable", why.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
        }
        text.Append("end\n");
        File.WriteAllText(path, text.ToString(), Utf8);
    }
}

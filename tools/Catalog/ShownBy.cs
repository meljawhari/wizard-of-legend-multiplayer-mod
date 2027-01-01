// coverage/shown-by.tsv: for a part of the mod, or a number of the game, what in which scenario would fail without it.
// That a test names a thing proves nothing. One line, separated by tabs: kind, id, scenario, proof, what, and what
// happens without it. Several lines for one thing: any of them shows it. Scenario: as in the name of the run's folder; "*" stands for any text, a comma for
// "or". Proof:
//   check   the check of this name passed in a run that counts ("*" as above), on whatever screen says it
//   record  the host's recording and a guest's both have such a record within the compared time of a run that counts: its
//           kind, then a pattern for the rest of it, in which an enemy stands with its name and a wizard as w0 to w3. So the
//           situation was there, and tools/SyncCompare found the screens alike
//   tag     the host and a guest both report this tag of CoverageProbe in a run that counts
//   test    this unit test exists (Class.Method), scenario "-": for what needs no game
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SyncCompare;

internal sealed class ShownBy
{
    internal sealed record Row(string Kind, string Id, Regex Scenario, string Proof, string What, Regex Pattern);

    private const string FileName = "shown-by.tsv";
    private static readonly string[] Proofs = { "check", "record", "tag", "test" };
    private static readonly Regex RunName = new Regex(@"^[\d_-]+(?:L\d+_)?");
    private static readonly Regex CopyNumber = new Regex(@" \(\d+\)$");

    internal readonly List<Row> Rows = new List<Row>();
    /// <summary>The file as it is. Results of runs that were read with another one do not count (RunCache).</summary>
    internal readonly string Text = "";

    internal ShownBy() { }

    /// <summary>A repository without the file has no such rows.</summary>
    internal ShownBy(string root)
    {
        string file = Path.Combine(root, "coverage", FileName);
        if (!File.Exists(file)) return;
        Text = File.ReadAllText(file);
        foreach (string line in Text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] p = line.Split('\t');
            if (p.Length != 6 || p.Any(string.IsNullOrWhiteSpace) || !Proofs.Contains(p[3]))
                throw new InvalidDataException($"coverage/{FileName}: need kind, id, scenario, proof ({string.Join(", ", Proofs)}), what and why, separated by tabs: {line}");
            string what = p[4];
            Regex pattern;
            try
            {
                pattern = p[3] == "record" ? new Regex(what.Substring(what.IndexOf(' ') + 1), RegexOptions.CultureInvariant) : Glob(what);
                if (p[3] == "record" && what.IndexOf(' ') <= 0) throw new ArgumentException("no kind of record");
            }
            catch (ArgumentException e) { throw new InvalidDataException($"coverage/{FileName}: {e.Message}: {line}"); }
            Rows.Add(new Row(p[0], p[1], Glob(p[2]), p[3], what, pattern));
        }
    }

    private static Regex Glob(string names) =>
        new Regex("^(?:" + string.Join("|", names.Split(',').Select(n => Regex.Escape(n).Replace(@"\*", ".*"))) + ")$", RegexOptions.CultureInvariant);

    internal bool Has(string kind, string id) => Rows.Any(r => r.Kind == kind && r.Id == id);

    /// <summary>The rows about the scenario of this run folder.</summary>
    internal List<Row> For(string run, string proof)
    {
        string scenario = RunName.Replace(run, "");
        return Rows.Where(r => r.Proof == proof && r.Scenario.IsMatch(scenario)).ToList();
    }

    /// <summary>Those of the rows that a record of this recording fits.</summary>
    internal static HashSet<Row> Recorded(List<Row> rows, IEnumerable<Rec> records, double start, double end)
    {
        var found = new HashSet<Row>();
        if (rows.Count == 0) return found;
        var open = rows.ToLookup(r => r.What.Substring(0, r.What.IndexOf(' ')));
        var names = new Dictionary<string, string>();
        foreach (Rec r in records)
        {
            if (r.Kind == "esp") names["e" + r.Key.TrimStart('e')] = CopyNumber.Replace(r.F[0], "");
            if (r.T < start || r.T > end || !open.Contains(r.Kind)) continue;
            string text = Line(r, names);
            foreach (Row row in open[r.Kind])
                if (!found.Contains(row) && row.Pattern.IsMatch(text)) found.Add(row);
        }
        return found;
    }

    private static string Line(Rec r, Dictionary<string, string> names)
    {
        string Who(string key) => names.TryGetValue(key, out string? name) ? name : key;
        // The key of these is only a number of their own.
        if (r.Kind is "prj" or "atk" or "warn") return string.Join(" ", new[] { Who(r.F[0]) }.Concat(r.F.Skip(1)));
        if (r.Kind is "cos" or "min" or "loot" or "snd") return string.Join(" ", r.F);
        string who = r.Kind is "est" or "ene" or "esp" ? Who("e" + r.Key.TrimStart('e'))
            : r.Kind is "wst" or "wiz" or "item" or "chg" ? "w" + r.Key : Who(r.Key);
        return string.Join(" ", new[] { who }.Concat(r.F));
    }

    /// <summary>The first unit test that shows each thing. One that is named here and does not exist shows nothing.</summary>
    internal Dictionary<(string Kind, string Id), string> Tests(string root)
    {
        string folder = Path.Combine(root, "WolMultiplayer.Tests");
        var shown = new Dictionary<(string, string), string>();
        foreach (Row row in Rows.Where(r => r.Proof == "test" && !shown.ContainsKey((r.Kind, r.Id))))
        {
            string[] name = row.What.Split('.');
            string? file = name.Length != 2 || !Directory.Exists(folder) ? null
                : Directory.GetFiles(folder, name[0] + ".cs", SearchOption.AllDirectories).FirstOrDefault();
            if (file != null && Regex.IsMatch(File.ReadAllText(file), @"\[Test\]\s+(?:private|internal) static void " + Regex.Escape(name[1]) + @"\("))
                shown[(row.Kind, row.Id)] = "unit test " + row.What;
        }
        return shown;
    }
}

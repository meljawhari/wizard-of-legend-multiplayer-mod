// What one test run shows. A thing counts as tested if the run passed, or if the recordings of its host and
// a guest have no difference (tools/SyncCompare). It is named either by both of these recordings, or by a
// line of the host's transcript about this one thing, which a test writes after it has compared both screens:
//   [AUTOTEST] PASS relic.Boots ...      or FAIL: then the thing is not tested, whatever else names it
// or by a tag of CoverageProbe that the host and a guest both report. What coverage/shown-by.tsv says of a thing: ShownBy.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SyncCompare;

/// <summary>Slot is the wizard's that used it, or empty; Mode is co-op or versus.</summary>
internal readonly record struct Use(string Kind, string Id, string Slot, string Mode);

internal sealed class RunResult
{
    internal string Run = "";
    internal int Clean, Different;
    internal readonly HashSet<Use> Seen = new HashSet<Use>();
    /// <summary>Those of them from a run that passed or two recordings without any difference.</summary>
    internal readonly HashSet<Use> Tested = new HashSet<Use>();
    /// <summary>Slot is empty. Failed: a line of its own said FAIL. Passed: only PASS, in a run that counts.</summary>
    internal readonly HashSet<Use> Failed = new HashSet<Use>(), Passed = new HashSet<Use>();
    internal readonly List<string> Unusable = new List<string>();
}

internal static class RunReader
{
    internal const string Transcript = "transcript_host.txt", Transcripts = "transcript_*.txt", CoOp = "co-op", Versus = "versus";

    /// <summary>The kind of what a "run" or "slow" record names; Coverage.cs knows the game's fields behind it.</summary>
    internal const string RunRecord = "run-record";

    private static readonly string[] Nobody = { "" }, Both = { "0", "1" };

    // How the name of a check, or a tag, begins that is about one thing; and who used it if the name does not say it.
    private static readonly Dictionary<string, (string Kind, string[] Slots)> Starts = new Dictionary<string, (string, string[])>
    {
        ["relic."] = ("item", Both), ["relic-duel."] = ("item", Both), ["menu."] = ("ui-class", Both), ["menu-versus."] = ("ui-class", Both),
        ["spell-"] = ("skill", Nobody), ["outfit-"] = ("outfit", new[] { "0" }), ["room-"] = ("room", Nobody),
        ["attacks "] = ("enemy", Nobody), ["wound "] = ("enemy", Nobody), ["npc."] = ("interaction", Nobody),
        ["interaction."] = ("interaction", Nobody), ["stat."] = ("stat", Nobody), ["status."] = ("status", Nobody),
        ["mode."] = ("mode", Nobody), ["option."] = ("option", Nobody),
    };
    private static readonly Regex Thing = new Regex("^(" + string.Join("|", Starts.Keys.Select(Regex.Escape)) + @")(\S+?)(?:-(host|guest|token))?(?=\s|$)");
    private static readonly Regex Check = new Regex(@"\[AUTOTEST\] (PASS|FAIL) (.*)$");
    private static readonly Regex GuestsOutfit = new Regex(@"^outfit-\S+ worn by the host, (\S+) by the guest");
    // The second and later copies of one prefab in a room: "Knight (1)".
    private static readonly Regex CopyNumber = new Regex(@" \(\d+\)$");

    // Files of the "last 30 seconds" kind are parts of a session and are left out.
    internal static List<string> Recordings(string folder) =>
        Directory.GetDirectories(folder, "recordings_*").Append(folder)
            .SelectMany(d => Directory.GetFiles(d, "*.wolrec"))
            .Where(f => !Path.GetFileName(f).Contains("_dump"))
            .OrderBy(f => f, StringComparer.Ordinal).ToList();

    internal static RunResult Read(string folder, Dictionary<string, Rule> rules, ShownBy? shownBy = null)
    {
        shownBy ??= new ShownBy();
        var result = new RunResult { Run = Path.GetFileName(folder) };
        string verdict = Path.Combine(folder, "verdict.txt");
        string said = File.Exists(verdict) ? File.ReadAllText(verdict) : "";
        // Only some steps of its test (run-autotest.ps1 -Cells): somebody tried a repair. It shows nothing for the test, good or bad.
        if (said.Contains("VERDICT: PARTIAL") || result.Run.EndsWith("+steps", StringComparison.Ordinal)) return result;
        bool passed = said.Contains("VERDICT: PASS");
        // The harness has compared the recordings of a run that passed, and a playthrough takes minutes: only its times are needed.
        ReadRecordings(folder, passed ? rules.ToDictionary(r => r.Key, r => r.Key == "scene" ? r.Value : new Rule { Compare = false }) : rules, result, passed,
            shownBy.For(result.Run, "record"));
        bool counts = passed || result.Clean > 0 && result.Different == 0 && result.Unusable.Count == 0;
        string mode = Regex.IsMatch(result.Run, "versus|duel|arena") ? Versus : CoOp;
        ReadChecks(folder, result, counts, mode);
        ReadTags(folder, result, counts, mode);
        ReadShownBy(folder, result, counts, mode, shownBy);
        return result;
    }

    private static void ReadRecordings(string folder, Dictionary<string, Rule> rules, RunResult result, bool passed, List<ShownBy.Row> wanted)
    {
        var files = Recordings(folder);
        if (files.Count == 0) return;

        var hosts = new List<Recording>();
        var guests = new List<Recording>();
        foreach (string file in files)
        {
            try
            {
                var recording = Recording.Load(file);
                (recording.Role == "host" ? hosts : guests).Add(recording);
            }
            catch (Exception e) when (e is BadInputException or IOException) { result.Unusable.Add(e.Message); }
        }
        if (hosts.Count == 0 || guests.Count == 0)
        {
            result.Unusable.Add($"no {(hosts.Count == 0 ? "host" : "guest")} recording");
            return;
        }

        foreach (var guest in guests)
        {
            // A host that started a second session has a second file: the guest belongs to the
            // one it has something in common with.
            string? why = null;
            bool compared = false;
            foreach (var host in hosts)
            {
                try
                {
                    var comparer = new Comparer(host, guest, rules);
                    compared = true;
                    bool clean = comparer.Mismatches.Count == 0;
                    if (clean) result.Clean++;
                    else result.Different++;
                    var both = Uses(host.Records, comparer.Time.Start, comparer.Time.End);
                    both.IntersectWith(Uses(guest.Records, comparer.Time.Start, comparer.Time.End));
                    result.Seen.UnionWith(both);
                    // That both built a room does not show that anything in it works: only its own check does.
                    if (clean || passed) result.Tested.UnionWith(both.Where(u => u.Kind != "room"));
                    var rows = ShownBy.Recorded(wanted, host.Records, comparer.Time.Start, comparer.Time.End);
                    if (rows.Count > 0) rows.IntersectWith(ShownBy.Recorded(wanted, guest.Records, comparer.Time.Start, comparer.Time.End));
                    Add(result, rows.Select(r => new Use(r.Kind, r.Id, "", CoOp)), clean || passed);
                }
                catch (BadInputException e) { why = e.Message; }
            }
            if (!compared) result.Unusable.Add(why!);
        }
    }

    // What a recording names within the compared time.
    internal static HashSet<Use> Uses(IEnumerable<Rec> records, double start, double end)
    {
        var uses = new HashSet<Use>();
        var written = new HashSet<(string, string)>();
        var numbers = new Dictionary<string, string>();
        string mode = CoOp;
        foreach (Rec r in records)
        {
            if (r.Kind == "scene") mode = r.F[0].StartsWith("PvP") ? Versus : CoOp;
            // Every number is written once at the start; only one that changes afterwards was put to the test.
            bool changed = r.Kind == "num" && !written.Add((r.Key, r.F[0]));
            // Those of the run are written again after every scene change, also if they are as before.
            if (r.Kind == "run")
            {
                changed = numbers.TryGetValue(r.Key, out string? before) && before != r.F[0];
                numbers[r.Key] = r.F[0];
            }
            if (r.T < start || r.T > end) continue;
            if (r.Kind == "esp")
            {
                string name = CopyNumber.Replace(r.F[0], "");
                uses.Add(new Use(Coverage.IsBoss(name) ? "boss" : "enemy", name, "", mode));
            }
            else if (r.Kind == "wst" && r.F[1] != "-") uses.Add(new Use("skill", r.F[1], r.Key, mode));
            else if (r.Kind == "item" && r.F[0].StartsWith('+')) uses.Add(new Use("item", r.F[0].Substring(1), r.Key, mode));
            else if (r.Kind == "run") { if (changed) uses.Add(new Use(RunRecord, r.Key, "", mode)); }
            else if (r.Kind == "slow") { if (r.F[0] != "0") uses.Add(new Use(RunRecord, "slow", "", mode)); }
            else if (r.Kind == "snd") uses.Add(new Use("sound", Recording.SoundFamily(r.F[0]), "", mode));
            else if (r.Kind == "cos") uses.Add(new Use("cue", CueOf(r.F[0]), "", mode));
            else if (r.Kind == "sign") { if (r.F[1] != "0") uses.Add(new Use("cue", CueOf(r.F[0]), r.Key[0] == 'w' ? r.Key.Substring(1) : "", mode)); }
            else if (r.Kind == "warn") uses.Add(new Use("cue", r.F[1], r.F[0].Length > 1 && r.F[0][0] == 'w' ? r.F[0].Substring(1) : "", mode));
            else if (r.Kind == "num")
            {
                string slot = r.Key[0] == 'w' ? r.Key.Substring(1) : "";
                string[] name = r.F[0].Split('.');
                if (name[0] == "sts") { if (r.F[1] != "0") uses.Add(new Use("status", name[1], slot, mode)); }
                else if (changed && name.Length == 2) uses.Add(new Use("stat", r.F[0], slot, mode));
            }
            // "-" is what the recorder writes before the first scene has a name.
            else if (r.Kind == "scene" && r.F[0] != "-" || r.Kind == "room") uses.Add(new Use(r.Kind, r.F[0], "", mode));
        }
        return uses;
    }

    // What follows the point is which one of them: "Layer.Air", "PhantomKnight.3".
    private static string CueOf(string name) => name.Split('.')[0];

    private static void ReadChecks(string folder, RunResult result, bool counts, string mode)
    {
        string transcript = Path.Combine(folder, Transcript);
        if (!File.Exists(transcript)) return;
        foreach (string line in File.ReadLines(transcript))
        {
            Match check = Check.Match(line);
            if (!check.Success) continue;
            string text = check.Groups[2].Value;
            var uses = Things(text, mode).ToList();
            var own = uses.Select(u => u with { Slot = "" });
            if (check.Groups[1].Value == "FAIL") { result.Failed.UnionWith(own); continue; }
            if (counts) result.Passed.UnionWith(own);
            Match guests = GuestsOutfit.Match(text);
            if (guests.Success) uses.Add(new Use("outfit", guests.Groups[1].Value, "1", mode));
            Add(result, uses, counts);
        }
        result.Passed.ExceptWith(result.Failed);
    }

    // Of the host and at least one guest.
    private static IEnumerable<string> SharedTags(string folder)
    {
        HashSet<string> Tags(string files) => Directory.GetFiles(folder, files).SelectMany(File.ReadLines).ToHashSet();
        return Tags("coverage_host.txt").Intersect(Tags("coverage_client*.txt"));
    }

    private static void ReadTags(string folder, RunResult result, bool counts, string mode)
    {
        foreach (string tag in SharedTags(folder))
            if (tag.StartsWith("menu.") || tag.StartsWith("mode.") || tag.StartsWith("option.")) Add(result, Things(tag, mode), counts);
    }

    private static void ReadShownBy(string folder, RunResult result, bool counts, string mode, ShownBy shownBy)
    {
        foreach (var row in shownBy.For(result.Run, "tag"))
            Add(result, SharedTags(folder).Where(t => row.Pattern.IsMatch(t)).Take(1).Select(_ => new Use(row.Kind, row.Id, "", mode)), counts);
        var checks = shownBy.For(result.Run, "check");
        if (checks.Count == 0) return;
        var lines = Directory.GetFiles(folder, Transcripts).SelectMany(File.ReadLines).Select(l => Check.Match(l)).Where(m => m.Success)
            .Select(m => (Passed: m.Groups[1].Value == "PASS", Name: m.Groups[2].Value.Split(' ')[0])).ToList();
        foreach (var row in checks)
        {
            var own = lines.Where(l => row.Pattern.IsMatch(l.Name)).ToList();
            if (own.Count == 0) continue;
            var use = new Use(row.Kind, row.Id, "", mode);
            if (own.All(l => l.Passed))
            {
                Add(result, new[] { use }, counts);
                if (counts) result.Passed.Add(use);
            }
            else result.Failed.Add(use);
        }
        result.Passed.ExceptWith(result.Failed);
    }

    private static void Add(RunResult result, IEnumerable<Use> uses, bool counts)
    {
        foreach (Use use in uses)
        {
            result.Seen.Add(use);
            if (counts) result.Tested.Add(use);
        }
    }

    private static IEnumerable<Use> Things(string text, string mode)
    {
        Match m = Thing.Match(text);
        if (!m.Success) yield break;
        string start = m.Groups[1].Value, id = m.Groups[2].Value, who = m.Groups[3].Value;
        var (kind, slots) = Starts[start];
        if (kind == "enemy" && Coverage.IsBoss(id)) kind = "boss";
        if (start == "npc.") id = char.ToUpperInvariant(id[0]) + id.Substring(1) + "Npc"; // RoomNpcsProof: npc.doctor-host
        foreach (string slot in who == "" ? slots : new[] { who == "host" ? "0" : "1" })
            yield return new Use(kind, id, slot, mode);
    }
}

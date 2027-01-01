// The coverage checklist: which of the catalog's things a test has shown on the host's screen and on a
// guest's, and which nobody has tested. Writes autotest-runs/coverage/checklist.md; it is derived from
// game data, never commit it.
//
//   scripts/update-coverage.ps1 -Since 2026-12-27_10-00     the gate: exit code 1 if anything is missing
//   scripts/update-coverage.ps1 -Look [-Since ...]          only prints
//
// Everything in the catalog is tested or stands in coverage/not-synced.tsv with a reason. Also an error: a
// kind of thing that this file does not know, or one without a single id.
// - tested: see RunReader.cs for what a run shows. The newest check of its own in co-op and in versus must not
//   have failed. Rooms, menus, outfits and interactions count only by a check of their own.
// - seen: both screens had it, but in a run that failed with recordings that differ, or a room was only built.
// - dice: AttackDice.cs, SharedDice.cs or coverage/dice.tsv say why every screen may roll for itself (Dice.cs).
// - maker: what makes a thing that rolls is a part in the table of AttackDice.cs, or coverage/dice.tsv says why not (Makers.cs).
// - two-players: coverage/two-players.tsv says what becomes of wizards 3 and 4 (TwoPlayers.cs).
// - nearest, own-save, touch, moves, aims, lasting, strikes, late: coverage/nearest.tsv, own-save.tsv, touch.tsv, moves.tsv, aims.tsv and lasting.tsv say why the screens do the same all the same, strikes.tsv how the recording has it (OwnChoices.cs).
// - run-state: a "run" record made of this field changed on both (Diagnostics/RunRecorder.cs).
// - features, numbers and others in coverage/shown-by.tsv: what that file names has passed (ShownBy.cs).
// - sound: a "snd" record of it was in both recordings (Diagnostics/SoundRecorder.cs). What only one player hears is in not-synced.tsv.
// - cue: a "cos", "sign" or "warn" record of this name was in both recordings; for the rest shown-by.tsv.
// - options, messages and the other features of the mod: a scenario or unit test names them (ModParts.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SyncCompare;

internal static class Coverage
{
    /// <summary>The source of a class that is in none of the game's lists and that no code creates.</summary>
    internal const string NeverCreated = "never created";
    /// <summary>The source of an id that the catalog-dump scenario wrote.</summary>
    internal const string RunningGame = "game";

    // Every kind of the catalog, the most important first. BothModes: it can be used in co-op and in versus.
    // Wizards: somebody uses it, so it matters whether the host or a guest did.
    private static readonly (string Kind, string Title, bool BothModes, bool Wizards)[] Kinds =
    {
        ("boss", "Bosses", false, false), ("enemy", "Enemies", false, false), ("mode", "Modes and difficulties", false, false),
        ("interaction", "Interactions", false, true), ("skill", "Arcana", true, true), ("item", "Relics", true, true),
        ("status", "Status effects", true, false), ("stat", "Numbers", true, false), ("cue", "What a player sees", true, true), ("room", "Rooms", false, false),
        ("scene", "Scenes", false, false), ("sound", "Sounds", false, false), ("ui-class", "Menus", false, true), ("outfit", "Outfits", true, true),
        ("run-state", "Flags, counters and clocks of a run", false, false),
        ("option", "Options of the game", false, false), ("setting", "Options of the mod", false, false),
        ("dice", "Dice that the game rolls", false, false), ("maker", "Makers of things that roll", false, false), ("two-players", "Code of the game for two players", false, false),
        ("nearest", "Code that picks whoever is near", false, false), ("own-save", "Code that asks the own save", false, false),
        ("touch", "What happens at a touch", false, false), ("moves", "What moves a wizard by itself", false, false), ("aims", "What aims after its beginning, or at a wall", false, false), ("lasting", "What a touch leaves in a cast", false, false),
        ("strikes", "What hurts without new data", false, false), ("late", "What strikes long after its cast", false, false),
        ("message", "Messages of the mod", false, false), ("feature", "Features of the mod", false, false),
        ("skill-class", "Classes of arcana without an id", false, false), ("item-class", "Classes of relics without an id", false, false),
    };

    private const int Threads = 4;

    // Kinds of coverage/not-synced.tsv that are not in the catalog. attack-place: the attack itself is tested,
    // tools/SyncCompare leaves out only its place. scenario: in no suite, see SuiteTests of the unit tests.
    private static readonly string[] OtherLists = { "attack-place", "scenario" };

    // What tests have shown of one thing.
    private sealed class Shown
    {
        internal string Run = "";
        internal readonly SortedSet<string> Modes = new SortedSet<string>(), Slots = new SortedSet<string>();

        public override string ToString() => Run + (Modes.Count == 0 ? "" : " (" + string.Join(", ", Modes)
            + (Slots.Count == 0 ? "" : "; slot " + string.Join(", ", Slots)) + ")");
    }

    // The catalog has the bosses only as classes; their prefabs have the same names.
    internal static bool IsBoss(string id) => id.EndsWith("Boss") && id != "Boss" && id != "MiniBoss";

    /// <param name="since">The start of a run folder's name, for example 2026-12-27_10-00. Older runs do not count.</param>
    /// <param name="look">Gaps do not matter for the exit code.</param>
    /// <param name="onlyCode">Reads no run: only what a list alone answers for (dice, makers and the kinds of CodeAnswers.cs), and the parts of the mod that
    /// neither a test names nor a line of shown-by.tsv, so that no run could ever show them. The check of every package asks this.</param>
    internal static int Run(string root, string? since, bool look, bool onlyCode = false)
    {
        if (since != null && !Regex.IsMatch(since, @"^\d{4}-\d\d-\d\d(_\d\d(-\d\d(-\d\d)?)?)?$"))
            return Error($"--since needs a time like 2026-12-27 or 2026-12-27_10-00-00, not \"{since}\"");
        string runs = Path.Combine(root, "autotest-runs");
        string catalogFile = Path.Combine(runs, "catalog", "catalog.tsv");
        if (!File.Exists(catalogFile))
            return Error("not found: " + catalogFile + " (run this tool without \"coverage\" first)");
        var rows = File.ReadAllLines(catalogFile).Skip(1).Select(l => l.Split('\t')).Where(p => p.Length == 3).ToList();
        var catalog = rows.Select(p => (Kind: p[0], Id: p[1])).ToHashSet();

        var leftOut = new Dictionary<(string, string), string>();
        foreach (string[] p in rows.Where(p => p[2] == NeverCreated))
            leftOut[(p[0], p[1])] = "not in the game's lists, and no code creates it";
        foreach (string line in File.ReadAllLines(Path.Combine(root, "coverage", "not-synced.tsv")))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] p = line.Split('\t');
            if (p.Length != 3 || p.Any(string.IsNullOrWhiteSpace))
                return Error("coverage/not-synced.tsv: need kind, id and reason, separated by tabs: " + line);
            if (!OtherLists.Contains(p[0])) leftOut[(p[0], p[1])] = p[2];
        }

        Dice.Answers dice;
        Dictionary<string, CodeAnswers> code;
        ShownBy shownBy;
        try
        {
            dice = new Dice.Answers(root);
            code = CodeAnswers.Kinds.ToDictionary(kind => kind, kind => new CodeAnswers(root, kind));
            shownBy = new ShownBy(root);
        }
        catch (InvalidDataException e) { return Error(e.Message); }

        string outDir = Path.Combine(runs, "coverage");
        Directory.CreateDirectory(outDir);
        var results = onlyCode ? new List<RunResult>() : ReadRuns(runs, Path.Combine(outDir, "runs-cache.tsv"), since, shownBy);
        bool ByAList(string kind) => kind == "dice" || kind == "maker" || code.ContainsKey(kind) || ModParts.Has(kind);

        var tested = new Dictionary<(string Kind, string Id), Shown>();
        var seen = new Dictionary<(string Kind, string Id), Shown>();
        var failed = new Dictionary<(string Kind, string Id), Dictionary<string, string>>(); // mode, run
        var runFields = ModParts.RunFields(root);
        IEnumerable<Use> WithFields(IEnumerable<Use> uses) =>
            uses.SelectMany(u => u.Kind == RunReader.RunRecord ? runFields[u.Id].Select(field => u with { Kind = "run-state", Id = field }) : new[] { u });
        foreach (var r in results)
        {
            Collect(tested, WithFields(r.Tested), r.Run);
            Collect(seen, WithFields(r.Seen), r.Run);
            foreach (Use u in r.Passed) if (failed.TryGetValue((u.Kind, u.Id), out var modes)) modes.Remove(u.Mode);
            foreach (Use u in r.Failed)
            {
                if (!failed.TryGetValue((u.Kind, u.Id), out var modes)) failed[(u.Kind, u.Id)] = modes = new Dictionary<string, string>();
                modes[u.Mode] = r.Run;
            }
        }
        foreach (var part in ModParts.Named(root, catalog.Where(c => ModParts.Has(c.Kind) && !shownBy.Has(c.Kind, c.Id))))
            tested[part.Key] = new Shown { Run = part.Value };
        foreach (var test in shownBy.Tests(root)) tested.TryAdd(test.Key, new Shown { Run = test.Value });
        if (onlyCode)
            foreach (var part in catalog.Where(c => ModParts.Has(c.Kind) && shownBy.Rows.Any(r => r.Kind == c.Kind && r.Id == c.Id && r.Proof != "test"))) tested.TryAdd(part, new Shown { Run = "shown-by.tsv: its run is still to be asked" });
        var answered = new HashSet<string>();
        var clocks = rows.Where(p => p[0] == "dice" && p[2] == Dice.Clock).Select(p => p[1]).ToHashSet();
        foreach (var roll in catalog.Where(c => c.Kind == "dice"))
        {
            if (dice.For(roll.Id) is not string thing) continue;
            if (clocks.Contains(roll.Id) && dice.ClockUnderAType(roll.Id, thing)) continue;
            answered.Add(thing);
            if (dice.OnlyLooksOrUnused(thing)) leftOut[roll] = dice.Text(thing);
            else tested[roll] = new Shown { Run = dice.Text(thing) };
        }
        foreach (string[] p in rows.Where(p => p[0] == "maker"))
        {
            if (p[2].StartsWith(Makers.Within)) tested[(p[0], p[1])] = new Shown { Run = "same: AttackDice.cs, " + p[2] };
            else if (dice.ForMaker(p[1]) is string line)
            {
                answered.Add(line);
                if (dice.OnlyLooksOrUnused(line)) leftOut[(p[0], p[1])] = dice.Text(line);
                else tested[(p[0], p[1])] = new Shown { Run = dice.Text(line) };
            }
        }
        var answers = new HashSet<(string, string)>();
        foreach (var method in catalog.Where(c => code.ContainsKey(c.Kind)))
        {
            var table = code[method.Kind];
            if (table.For(method.Id) is not string thing) continue;
            answers.Add((method.Kind, thing));
            if (table.Handled(thing)) tested[method] = new Shown { Run = table.Text(thing) };
            else leftOut[method] = table.Text(thing);
        }
        int clean = results.Sum(r => r.Clean), different = results.Sum(r => r.Different);
        var unusable = results.SelectMany(r => r.Unusable.Select(why => r.Run + ": " + why)).ToList();

        var totals = new List<string>();
        var gaps = catalog.Select(c => c.Kind).Distinct().Where(k => Kinds.All(known => known.Kind != k)).OrderBy(k => k, StringComparer.Ordinal)
            .Select(k => $"The catalog has a kind that the checklist does not know: {k} (add it to Coverage.cs)").ToList();
        var oneSided = new List<string>();
        var sections = new StringBuilder();
        foreach (var (kind, title, bothModes, wizards) in Kinds)
        {
            if (onlyCode && !ByAList(kind)) continue;
            var ids = catalog.Where(c => c.Kind == kind).Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal).ToList();
            if (ids.Count == 0)
            {
                if (!kind.EndsWith("-class") || kind == "ui-class") gaps.Add($"{title}: no ids in the catalog (run the catalog-dump scenario)");
                continue;
            }
            // Some interactions stand only in the list of the tests, which the scenario writes since 27 December. An older
            // result lacks them, and nobody would miss them.
            if (kind == "interaction" && !rows.Any(p => p[0] == kind && p[2] == RunningGame))
                gaps.Add($"{title}: the ids of the running game are too old, they have none (run the catalog-dump scenario again)");
            int done = 0, only = 0, skipped = 0;
            var missing = new List<string>();
            var shown = new List<(string Id, Shown By)>();
            sections.Append($"\n## {title}\n\n");
            foreach (string id in ids)
            {
                string? failure = failed.TryGetValue((kind, id), out var modes) ? string.Join(", ", modes.Select(m => $"{m.Value} ({m.Key})")) : null;
                if (string.IsNullOrEmpty(failure) && tested.TryGetValue((kind, id), out Shown? by))
                {
                    done++;
                    shown.Add((id, by));
                    sections.Append($"- [x] {id} - {by}\n");
                }
                else if (leftOut.TryGetValue((kind, id), out string? reason))
                {
                    skipped++;
                    sections.Append($"- [-] {id} - left out: {reason}\n");
                }
                else
                {
                    missing.Add(id);
                    if (!string.IsNullOrEmpty(failure)) sections.Append($"- [!] {id} - its own check failed: {failure}\n");
                    else if (seen.TryGetValue((kind, id), out by))
                    {
                        only++;
                        sections.Append($"- [~] {id} - {(kind == "room" ? "built on both, its own check has not passed" : "seen on both, but the run failed and the recordings differ")}: {by}\n");
                    }
                    else sections.Append($"- [ ] {id}\n");
                }
            }
            totals.Add($"{title}: {done} tested, {missing.Count} not ({only} of them seen), {skipped} left out on purpose, of {ids.Count}");
            if (missing.Count > 0) gaps.Add($"{title} ({missing.Count}): {string.Join(", ", missing)}");

            void OneSide(bool possible, string what, Func<Shown, bool> isSo)
            {
                var found = !possible ? new List<string>() : shown.Where(s => isSo(s.By)).Select(s => s.Id).ToList();
                if (found.Count > 0) oneSided.Add($"{title}, {what} ({found.Count}): {string.Join(", ", found)}");
            }
            OneSide(bothModes, "only in co-op", s => s.Modes.Count == 1 && s.Modes.Contains(RunReader.CoOp));
            OneSide(bothModes, "only in versus", s => s.Modes.Count == 1 && s.Modes.Contains(RunReader.Versus));
            OneSide(wizards, "only by the host", s => s.Slots.Count == 1 && s.Slots.Contains("0"));
            OneSide(wizards, "only by guests", s => s.Slots.Count > 0 && !s.Slots.Contains("0"));
        }

        var text = new StringBuilder("# Coverage\n\n");
        text.Append(since == null ? "" : $"Only runs since {since}.\n\n");
        foreach (string total in totals) text.Append($"- {total}\n");
        string summary = $"{results.Count} runs. Recording pairs: {clean} without a difference, {different} with differences, "
                         + $"{unusable.Count} that could not be compared.";
        text.Append($"\n{summary}\n");
        Section(text, "Not tested, the most important first", gaps);
        Section(text, "Tested on one side only", oneSided);
        text.Append(sections);

        // Both point at a wrong id somewhere: in the hand-kept list, or in how the game names a thing.
        Section(text, "Left out on purpose, but not in the catalog",
            leftOut.Keys.Where(k => !catalog.Contains(k)).Select(k => $"{k.Item1} {k.Item2}"));
        Section(text, "In coverage/dice.tsv, but nothing of the game that rolls or makes what does", dice.InTable.Where(t => !answered.Contains(t)));
        foreach (var (kind, table) in code)
            Section(text, $"In {table.File}, but no such method of the game", table.Things.Where(t => !answers.Contains((kind, t))));
        Section(text, "In coverage/shown-by.tsv, but not in the catalog",
            shownBy.Rows.Where(r => !catalog.Contains((r.Kind, r.Id))).Select(r => $"{r.Kind} {r.Id}").Distinct());
        Section(text, "Seen in a test, but not in the catalog",
            seen.Where(t => !catalog.Contains(t.Key)).Select(t => $"{t.Key.Kind} {t.Key.Id} - {t.Value}")
                .OrderBy(t => t, StringComparer.Ordinal));
        Section(text, "Recordings that could not be compared", unusable);

        string outFile = Path.Combine(outDir, onlyCode ? "checklist-code.md" : "checklist.md");
        File.WriteAllText(outFile, text.ToString(), new UTF8Encoding(false));

        foreach (string total in totals) Console.WriteLine(total);
        Console.WriteLine(summary);
        Print("TESTED ON ONE SIDE ONLY (no error)", oneSided);
        Print("NOT TESTED, the most important first", gaps);
        Console.WriteLine("wrote " + outFile);
        return gaps.Count == 0 || look ? 0 : 1;
    }

    // Run: the first one that showed it.
    private static void Collect(Dictionary<(string Kind, string Id), Shown> all, IEnumerable<Use> uses, string run)
    {
        foreach (Use u in uses)
        {
            if (!all.TryGetValue((u.Kind, u.Id), out Shown? shown)) all[(u.Kind, u.Id)] = shown = new Shown { Run = run };
            shown.Modes.Add(u.Mode);
            if (u.Slot != "") shown.Slots.Add(u.Slot);
        }
    }

    private static void Print(string title, List<string> lines)
    {
        if (lines.Count == 0) return;
        Console.WriteLine($"\n{title}:");
        foreach (string line in lines) Console.WriteLine("  " + line);
        Console.WriteLine();
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }

    // Oldest first. Runs that are not judged keep their place in the cache as long as they exist.
    private static List<RunResult> ReadRuns(string runs, string cacheFile, string? since, ShownBy shownBy)
    {
        string program = RunCache.Program(shownBy.Text);
        var known = RunCache.Load(cacheFile, program);
        var folders = Directory.GetDirectories(runs)
            .Where(d => char.IsDigit(Path.GetFileName(d)[0])) // names start with the run's time
            .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal).ToList();
        var judged = folders.Where(d => since == null || string.CompareOrdinal(Path.GetFileName(d), since) >= 0).ToList();

        var rules = Rules.Load();
        var entries = new (string State, RunResult Result)[judged.Count];
        int read = 0;
        Parallel.For(0, judged.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads }, i =>
        {
            string state = RunCache.StateOf(judged[i]);
            if (known.TryGetValue(Path.GetFileName(judged[i]), out var old) && old.State == state)
            {
                entries[i] = old;
                return;
            }
            entries[i] = (state, RunReader.Read(judged[i], rules, shownBy));
            Interlocked.Increment(ref read);
        });
        Console.WriteLine($"{judged.Count} runs: {read} read, {judged.Count - read} from the cache");

        var now = judged.Select(d => Path.GetFileName(d)).ToHashSet();
        var others = folders.Select(d => Path.GetFileName(d)).Where(d => !now.Contains(d) && known.ContainsKey(d)).Select(d => known[d]);
        RunCache.Save(cacheFile, program, others.Concat(entries));
        return entries.Select(e => e.Result).ToList();
    }

    private static void Section(StringBuilder text, string title, IEnumerable<string> lines)
    {
        var all = lines.ToList();
        if (all.Count == 0) return;
        text.Append($"\n## {title}\n\n");
        foreach (string line in all) text.Append($"- {line}\n");
    }
}

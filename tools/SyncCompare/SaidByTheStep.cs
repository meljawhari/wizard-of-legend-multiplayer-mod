using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SyncCompare
{
    // A step of a test sets one screen apart and says by name what is seen or heard there more or less often because of it (SyncRecorder.StepApart with a second word, and StepOver
    // at its end: kind "apart", "step"). Three trials of 2026-12-30 were red for a sound or a spark of that kind alone, and each author wrote a rule of his own.
    // Left out are only those effects (kind "cos") and sounds (kind "snd"), only on the side that the word names, from the word until the step is over and as long after
    // that as the kind looks around. Only what would have been a mismatch is left out, so what is counted here is what the word was needed for.
    // What a wizard, an enemy, an attack or a shot does cannot be named. A word without an end leaves out nothing.
    internal sealed partial class Comparer
    {
        private sealed class Word
        {
            internal string Kind = "", Name = "", Why = "", Slot = "";
            internal bool More, OnHost;
            internal long From, To;
            internal readonly HashSet<Rec> Needed = new HashSet<Rec>();
        }

        private readonly List<Word> _words = new List<Word>();

        // snd/ImpactAir, cos/HitSparkEmitter, cos/Flash.e7: one name, whole. The big texts across the screen are no passing thing.
        private static readonly Regex OneName = new Regex(@"^(snd|cos)/[A-Za-z0-9_\-]+(\.[A-Za-z0-9_\-]+)*$", RegexOptions.CultureInvariant);

        internal static bool MayBeSaid(string name) => OneName.IsMatch(name) && !name.Split('.')[0].EndsWith("Title", StringComparison.Ordinal);

        private void ReadTheWords()
        {
            foreach (var game in new[] { _host, _guest })
            {
                var open = new Dictionary<string, List<Word>>(StringComparer.Ordinal);
                foreach (var r in game.InOrder("apart").Where(r => r.Key == "step" && r.F.Length > 2))
                {
                    string why = r.F[2];
                    if (r.F[1] == "0")
                    {
                        if (!open.Remove(why, out var over)) continue;
                        foreach (var word in over) word.To = r.T;
                        _words.AddRange(over);
                        continue;
                    }
                    if (r.F.Length < 5) continue; // no names
                    if (!open.TryGetValue(why, out var words)) open[why] = words = new List<Word>();
                    foreach (bool more in new[] { true, false })
                        foreach (string name in r.F[more ? 3 : 4].Split(',').Where(n => n != "-"))
                        {
                            if (words.Exists(w => w.Kind + "/" + w.Name == name && w.More == more)) continue; // said again while it lasts
                            if (MayBeSaid(name)) words.Add(new Word { Kind = name[..3], Name = name[4..], Why = why, Slot = r.F[0], More = more, OnHost = ReferenceEquals(game, _host), From = r.T });
                            else Report("snd", r.T, $"a step may not leave out \"{name}\" ({why}): only a sound (snd/Name) or an effect (cos/Name) by its whole name");
                        }
                }
                foreach (var one in open.Where(o => o.Value.Count > 0))
                    Warnings.Add($"a step never said that it is over, so nothing is left out for it: {one.Key} (first at {Clock(one.Value[0].From)})");
            }
        }

        // It is on this side only. That side has more, or the other one fewer.
        private bool SaidByTheStep(string kind, string name, Rec r, bool onHost, bool counts = true)
        {
            var word = _words.Find(w => w.Kind == kind && w.Name == name && w.More == (w.OnHost == onHost) && r.T >= w.From && r.T <= w.To + _rules[kind].WithinMs);
            if (counts) word?.Needed.Add(r);
            return word != null || WhileTheShotWasLate(r, onHost); // see LateShots.cs
        }

        private const string SaidLine = "Said by the step:";

        /// <summary>One line for each name that a step said, with how often it was needed.</summary>
        internal IEnumerable<string> SaidBySteps => _words.GroupBy(w => (w.Kind, w.Name, w.More, w.Slot, w.Why))
            .Select(g => $"{SaidLine} {g.Key.Kind}/{g.Key.Name} {g.Sum(w => w.Needed.Count)} {(g.Key.More ? "more" : "fewer")} on slot {g.Key.Slot} ({g.Key.Why})");

        /// <summary>The names that steps said in these runs and that no run ever needed. They can go: such a word only hides what comes later.</summary>
        internal static List<string> NeverNeeded(string runs, string since)
        {
            var needed = new Dictionary<string, int>(StringComparer.Ordinal);
            var line = new Regex("^" + Regex.Escape(SaidLine) + @" (\S+) (\d+) (more|fewer) on slot \d+ \((.*)\)$", RegexOptions.CultureInvariant);
            foreach (string run in Directory.GetDirectories(runs).Where(d => string.CompareOrdinal(Path.GetFileName(d), since) >= 0))
            {
                string report = Path.Combine(run, "compare.txt");
                if (!File.Exists(report)) continue;
                foreach (var m in File.ReadLines(report).Select(l => line.Match(l.Trim())).Where(m => m.Success))
                {
                    string word = $"{m.Groups[1].Value} {m.Groups[3].Value} ({m.Groups[4].Value})";
                    needed[word] = (needed.TryGetValue(word, out int n) ? n : 0) + int.Parse(m.Groups[2].Value);
                }
            }
            return needed.Where(w => w.Value == 0).Select(w => w.Key).OrderBy(w => w, StringComparer.Ordinal).ToList();
        }
    }
}

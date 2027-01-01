using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    /// <summary>
    /// What each wizard wore and carried on the host's screen at a time: outfit and arcana (kind "wear") and relics (kind "item"). Told beside the differences, so
    /// that each says to which build it belongs. Not judged here: the kinds item, num and sign are.
    /// </summary>
    internal sealed class Builds
    {
        internal const int Told = 5;

        // From each time on, until the next one.
        private readonly List<(long From, string Text)> _spans = new List<(long, string)>();

        internal Builds(Recording host)
        {
            var wears = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var relics = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            if (host.Of("wear").Count == 0) return; // an older recording
            foreach (var sameTime in host.InOrder("wear").Concat(host.InOrder("item")).GroupBy(r => r.T).OrderBy(g => g.Key))
            {
                foreach (var r in sameTime.OrderBy(r => r.Index))
                {
                    if (r.Kind == "wear") wears[r.Key] = $"{r.F[0]}, {r.F[1]}";
                    else
                    {
                        if (!relics.TryGetValue(r.Key, out var has)) relics[r.Key] = has = new SortedSet<string>(StringComparer.Ordinal);
                        if (r.F[0].StartsWith('-')) has.Remove(r.F[0].Substring(1));
                        else has.Add(r.F[0].TrimStart('+'));
                    }
                }
                string text = string.Join(" / ", wears.Select(w => $"slot {w.Key}: {w.Value}, "
                    + (relics.TryGetValue(w.Key, out var has) && has.Count > 0 ? "relics " + string.Join(" ", has) : "no relics")));
                if (text != "" && (_spans.Count == 0 || _spans[^1].Text != text)) _spans.Add((sameTime.Key, text));
            }
        }

        /// <summary>"" if the recording does not say it.</summary>
        internal string At(long t)
        {
            int i = _spans.FindLastIndex(span => span.From <= t);
            return i < 0 ? "" : _spans[i].Text;
        }

        /// <summary>Of a recording with several builds: the differences that each has, the most first.</summary>
        internal List<(string Build, int Times, long Ms)> Share(IEnumerable<Mismatch> mismatches, long start, long end)
        {
            var times = mismatches.GroupBy(m => At(m.T)).Where(g => g.Key != "").ToDictionary(g => g.Key, g => g.Count());
            long Lasts(string build) => _spans.Select((span, i) => (span.Text, From: Math.Max(start, span.From), To: Math.Min(end, i + 1 < _spans.Count ? _spans[i + 1].From : end)))
                .Where(span => span.Text == build && span.To > span.From).Sum(span => span.To - span.From);
            return times.OrderByDescending(b => b.Value).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => (b.Key, b.Value, Lasts(b.Key))).ToList();
        }
    }
}

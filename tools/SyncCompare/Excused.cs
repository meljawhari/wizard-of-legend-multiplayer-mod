using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SyncCompare
{
    // What a rule left out, by its name: one line of the report. A number that grows from run to run shows a fault behind a rule, and a rule
    // that never applies any more can go. Nothing is judged by it.
    internal sealed partial class Comparer
    {
        private readonly Dictionary<string, HashSet<object>> _excused = new(StringComparer.Ordinal);

        /// <summary>Every rule that leaves a difference out goes through this, with what it leaves out. Each thing counts once for a rule.</summary>
        private bool By(object what, bool applies, [CallerArgumentExpression(nameof(applies))] string rule = "")
        {
            if (!applies) return false;
            int end = rule.IndexOf('(');
            if (end > 0) rule = rule[..end];
            if (!_excused.TryGetValue(rule, out var all)) _excused[rule] = all = new HashSet<object>();
            all.Add(what);
            return true;
        }

        /// <summary>How often each rule applied, the most frequent first.</summary>
        internal IEnumerable<(string Rule, int Times)> Excused =>
            _excused.Select(e => (e.Key, e.Value.Count)).OrderByDescending(e => e.Count).ThenBy(e => e.Key, StringComparer.Ordinal);
    }
}

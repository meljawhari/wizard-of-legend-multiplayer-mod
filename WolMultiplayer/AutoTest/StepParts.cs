#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.AutoTest
{
    /// <summary>A scenario whose steps can be played alone (run-autotest.ps1 -Cells).</summary>
    internal interface IStepTable
    {
        /// <summary>The names of all steps, also of those in other parts, as their PASS and FAIL lines have them. Asked once the wizards are there. Null: it has none to choose from.</summary>
        Func<IEnumerable<string>>? StepNames { get; }

        /// <summary>"", or why its steps cannot be played several times in one run (-Times).</summary>
        string WhyNotOften { get; }
    }

    // run-autotest.ps1 -Cells "<name>,<name with *>" [-Times 5]: only these steps of a test, to try a repair in a minute or two. A scenario asks
    // Test.Wants(name) before each step, with the name of its PASS or FAIL line, or plays it with SoakSession.Only. Such a run is never the
    // test's PASS (Get-PartVerdict in scripts/lane-common.ps1). Uses no Unity type: unit tests.
    internal sealed class StepFilter
    {
        private const int MostNamed = 8;
        private readonly string _names;
        private readonly List<KeyValuePair<string, Regex>> _wanted;
        private readonly HashSet<string> _met = new HashSet<string>();
        private HashSet<string>? _there;
        private bool _asked; // the test has come to a step, wanted or not
        private readonly Dictionary<string, int[]> _judged = new Dictionary<string, int[]>(); // check: passed, all

        internal StepFilter(string names, int times = 1)
        {
            _names = names.Trim();
            _wanted = names.Split(',').Select(n => n.Trim()).Where(n => n != "")
                .Select(n => new KeyValuePair<string, Regex>(n, new Regex("^" + Regex.Escape(n).Replace("\\*", ".*") + "$"))).ToList();
            Times = IsSet ? Math.Max(1, times) : 1;
        }

        /// <summary>False: all steps are wanted.</summary>
        internal bool IsSet => _names != "";

        /// <summary>How often each step is played; more than once only if some were chosen.</summary>
        internal int Times { get; }

        internal bool Wants(string step)
        {
            if (!IsSet) return true;
            _asked = true;
            if (!_wanted.Any(w => w.Value.IsMatch(step))) return false;
            _met.Add(step);
            return true;
        }

        /// <summary>
        /// Before the first step: "" or why the run cannot do what was asked for. Each name has to be one of a step, also if others are:
        /// a name that is spelled wrong beside a right one went unnoticed.
        /// </summary>
        internal string Refuses(IEnumerable<string> steps)
        {
            if (!IsSet) return "";
            _there = new HashSet<string>(steps);
            var unknown = _wanted.Where(w => !_there.Any(w.Value.IsMatch)).Select(w => w.Key).ToList();
            if (unknown.Count == 0) return "";
            string first = unknown[0].Split('*')[0].Split('-')[0];
            var like = _there.Where(name => name.IndexOf(first, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (first == "" || like.Count == 0) like = _there.OrderBy(s => s, StringComparer.Ordinal).ToList();
            return $"no step of this test is called '{string.Join("', '", unknown.ToArray())}'. It has {_there.Count}, such as {string.Join(", ", like.Take(MostNamed).ToArray())}";
        }

        /// <summary>All steps that the test said it has, once Refuses was asked: so that a wrong name in a list is found without the game (30 Dec: lands-host, a check of slam-lands and no step).</summary>
        internal string There => _there == null ? "" : string.Join(", ", _there.OrderBy(s => s, StringComparer.Ordinal).ToArray());

        internal void Judged(string check, bool passed)
        {
            if (!IsSet) return;
            if (!_judged.TryGetValue(check, out var sum)) _judged[check] = sum = new int[2];
            if (passed) sum[0]++;
            sum[1]++;
        }

        /// <summary>For each step that was played, how often it passed, of how many times: the worst of its lines, if it has several that begin with its name.</summary>
        internal IEnumerable<string> Sums()
        {
            // A test can judge several of its steps in one go and ask for the first alone: "nothing was tested" was said of three that had passed (missile-cloud 2026-12-30_21-10-51).
            // One that was chosen and never judged is still not named.
            var played = new HashSet<string>(_met);
            if (_there != null) played.UnionWith(_judged.Keys.Where(check => _there.Contains(check) && _wanted.Any(w => w.Value.IsMatch(check))));
            var told = new HashSet<string>(played);
            foreach (string step in played.OrderBy(s => s, StringComparer.Ordinal))
            {
                var own = _judged.Where(j => j.Key == step).Select(j => j.Value).ToList();
                // The grid says "moment-<cell>-<number>": all numbers of one cell together.
                if (own.Count == 0)
                {
                    var its = _judged.Where(j => ("-" + j.Key + "-").Contains("-" + step + "-")).ToList();
                    told.UnionWith(its.Select(j => j.Key));
                    own = its.GroupBy(j => Regex.Replace(j.Key, "-[0-9]+$", "")).Select(same => new[] { same.Sum(j => j.Value[0]), same.Sum(j => j.Value[1]) }).ToList();
                }
                if (own.Count == 0) yield return $"{step} passed 0 of {Times} (no line of its own)";
                else yield return $"{step} passed {own.Min(sum => sum[0])} of {Math.Max(Times, own.Max(sum => sum[1]))}";
            }
            // A step can have further lines under other names.
            foreach (var other in _judged.Where(j => j.Value[0] < j.Value[1] && !told.Contains(j.Key)).OrderBy(j => j.Key, StringComparer.Ordinal))
                yield return $"{other.Key} passed {other.Value[0]} of {other.Value[1]} (not a step by itself)";
        }

        /// <summary>At the end of the run: "" or what is wrong with the names.</summary>
        internal string Fault
        {
            get
            {
                if (!IsSet) return "";
                // Its guest failed at the title screen, and the host said that there is no such step (refused-cold 2026-12-29_21-13-05).
                if (_met.Count == 0 && !_asked) return $"the run ended before its first step, so '{_names}' was not played; why it ended says another line";
                if (_met.Count == 0) return $"no step of this test is called '{_names}', or its steps cannot be run alone";
                string strange = _there == null ? "" : string.Join(", ", _met.Where(name => !_there.Contains(name)).ToArray());
                return strange == "" ? "" : "missing in StepNames of the scenario: " + strange;
            }
        }

        internal string Tried => string.Join(", ", _met.OrderBy(s => s, StringComparer.Ordinal).ToArray());
    }

    // How a long table is shared out among scenarios that run side by side. Uses no Unity type: unit tests.
    internal static class StepParts
    {
        /// <summary>Whether a method that ran is the part that the present step counts. All steps' methods are watched all the time, and two steps can count two methods of one class: the
        /// beginning of a zone enemy's attack was taken for its bomb, so the blow just before the bomb never came (attack-meets-3 2026-12-30_18-53-53, six tries of six).</summary>
        internal static bool IsPart(Type? ranIn, string ran, Type? wantedIn, string? wanted) => wantedIn != null && ranIn == wantedIn && ran == wanted;

        /// <summary>
        /// The part of each row, from 1: in the order of the table, always the part that has the fewest steps so far. A new row at the end
        /// changes no other one.
        /// </summary>
        /// <param name="steps">How many steps each row has.</param>
        internal static int[] Deal(IList<int> steps, int parts)
        {
            var sum = new int[parts];
            var dealt = new int[steps.Count];
            for (int i = 0; i < steps.Count; i++)
            {
                int least = Array.IndexOf(sum, sum.Min());
                sum[least] += steps[i];
                dealt[i] = least + 1;
            }
            return dealt;
        }

        /// <summary>The names that more than one row has, or "": a part judges by the name, also what only another part has played. One row may have a name several times.</summary>
        internal static string InTwoRows(IEnumerable<IEnumerable<string>> rows) =>
            string.Join(", ", rows.SelectMany(row => row.Distinct()).GroupBy(name => name).Where(same => same.Count() > 1).Select(same => same.Key).ToArray());

        private static readonly Regex InBossRoom = new Regex("^[A-Z][a-z]+Boss-");

        internal const int AttackParts = 4;

        /// <summary>
        /// attack-meets: 1 and 3 = in the open field, by the first letter of the enemy, so that all steps of one enemy are in the same part;
        /// 2 and 4 = in the room of the boss whose class the name begins with.
        /// </summary>
        internal static int OfAttack(string step)
        {
            if (InRoomOfBoss(step)) return step.StartsWith("AirBoss-", StringComparison.Ordinal) || step.StartsWith("FireBoss-", StringComparison.Ordinal) ? 2 : 4;
            return char.ToUpperInvariant(step[0]) <= 'F' ? 1 : 3;
        }

        internal static bool InRoomOfBoss(string step) => InBossRoom.IsMatch(step);
    }
}
#endif

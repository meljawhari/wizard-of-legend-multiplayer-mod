#if DEBUG
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.AutoTest
{
    // Host for scenario callbacks — implemented by AutoTestRunner so scenarios
    // share the exact [AUTOTEST] PASS/FAIL/RESULT log contract.
    internal interface IScenarioHost
    {
        bool IsHostRole { get; }
        string ScenarioName { get; }
        void Pass(string check, string detail);
        void Fail(string check, string detail);
        // Records an action or observation. Never counted as a check.
        // The test cannot go on, and the other games would wait for this one at every step: they end within a second (RunOver). Call Finish after it.
        void FailForAll(string name, string detail);
        void Note(string name, string detail);
        void Finish();
        // Before each step of a table, with the name that its PASS or FAIL line begins with: run-autotest.ps1 -Cells runs only some of them (StepFilter).
        bool Wants(string step);
        // Only some were asked for, by name: then a scenario that is one part of a table looks for them in the whole table.
        bool OnlySome { get; }
        // How often each of them is played (-Times); 1 in a run of the whole test.
        int Times { get; }
        // Before the first step of a run with -Cells: all names that the table has. False: the run has failed, somebody asked for a name that is not there.
        bool StepsAreThere(IEnumerable<string> names);
        // Whether what the steps waited for came about.
        Moments Moments { get; }
    }

    // A step waits for its moment (a cast, a blow in the middle of an attack) and then judges. If the moment never came, a pass says nothing:
    // so what was waited for in vain turns the next pass into a fail. A run says once, under the name moment-came, which checks had nothing to judge,
    // so that a fault of the step is told from one of the mod. ExposureTests finds the waits that can end without saying so.
    // Uses no Unity type: unit tests.
    internal sealed class Moments
    {
        internal const string Name = "moment-came";
        // What the steps write if they had nothing to judge. A new step takes one of these words.
        private static readonly Regex Nothing = new Regex(@"\bproves? nothing\b|\bnothing (?:was|is) tested\b|\bnot (?:tried|tested)\b|\bno try\b|\bshows nothing\b|\bnot reached\b", RegexOptions.IgnoreCase);
        private readonly List<string> _missing = new List<string>();
        private string _inVain = "";
        private int _came;

        internal static bool SaysNothing(string detail) => Nothing.IsMatch(detail);

        internal void Came() => _came++;

        internal void InVain(string what) => _inVain += (_inVain == "" ? "" : "; ") + what;

        // The step tries again.
        internal void Forget() => _inVain = "";

        // With each verdict. Not null: it is no pass, and why.
        internal string? Judge(string check, bool good, string detail)
        {
            string inVain = _inVain;
            _inVain = "";
            if (good && inVain == "" || !good && !SaysNothing(detail)) return null;
            if (!_missing.Contains(check)) _missing.Add(check);
            return good ? $"proves nothing, waited in vain for {inVain}. Else it had passed: {detail}" : null;
        }

        // At the end of the run. What was waited for after the last verdict counts too.
        internal void Tell(IScenarioHost host)
        {
            if (_inVain != "") _missing.Add("after the last check, for " + _inVain);
            _inVain = "";
            if (_missing.Count > 0) host.Fail(Name, $"not in {_missing.Count} checks: {string.Join(", ", _missing.ToArray())}");
            else if (_came > 0) host.Note(Name, $"each of the {_came} that were waited for");
        }

        // The other way: a step counts by name what came about. "The same on both screens" is also said of a step in which nothing happened: relics-13 was green on 27 December
        // though ExplosionOnKill had never killed. A step that needs a moment counts it here, and NeverCame is the one place that fails it.
        // One object for each wizard and step; those above are for the whole run (IScenarioHost.Moments).
        private readonly SortedDictionary<string, int> _seen = new SortedDictionary<string, int>(System.StringComparer.Ordinal);

        internal void Saw(string moment)
        {
            _seen.TryGetValue(moment, out int times);
            _seen[moment] = times + 1;
        }

        internal int Of(string moment) => _seen.TryGetValue(moment, out int times) ? times : 0;

        internal string Tried => _seen.Count == 0 ? "nothing" : string.Join(", ", _seen.Select(one => $"{one.Key} {one.Value}").ToArray());

        /// <summary>What to say of a step that needed these and lacked one, else null.</summary>
        internal string? NeverCame(IEnumerable<string> needed)
        {
            string[] missing = needed.Where(moment => Of(moment) == 0).ToArray();
            return missing.Length == 0 ? null : $"proves nothing: no {string.Join(" and no ", missing)} came about (tried: {Tried})";
        }
    }

    // For checks that something bad never happened. Such a check also passes when nothing was there that could have gone wrong, so it
    // has to say how often that was. ExposureTests finds those that do not. Uses no Unity type: unit tests.
    internal static class NoneOf
    {
        /// <param name="wrong">How often it went wrong.</param>
        /// <param name="of">How often it could have, counted in this run. 0 proves nothing, and fails.</param>
        /// <param name="what">After the two numbers: "3 of 20 names were cut off".</param>
        /// <param name="notHere">Why it cannot come up on this screen or in this variant: then 0 is a note, not a check. What went wrong fails all the same.</param>
        internal static void None(this IScenarioHost host, string check, int wrong, int of, string what, string? notHere = null)
        {
            string detail = $"{wrong} of {of} {what}";
            if (wrong > 0) host.Fail(check, detail);
            else if (of > 0) host.Pass(check, detail);
            else if (notHere != null) host.Note(check, $"not judged: {notHere}");
            else host.Fail(check, $"proves nothing: {detail}");
        }
    }
}
#endif

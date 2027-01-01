#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// What an earlier step left on the wizards. A step that is good alone and red in the whole test mostly found something there: over-UseEarthAxe wore the Bubble Dash of the steps before
    /// (steps-cut-2 2026-12-30_21-16-03), and it took a day until somebody saw it. It is no fault by itself, most steps put on what they need, so it is only said. Uses no Unity type.
    /// </summary>
    internal static class LeftOver
    {
        private static readonly Dictionary<string, string> _first = new Dictionary<string, string>();

        /// <summary>What the step that runs now began with, "" if all was as at first.</summary>
        internal static string Now { get; private set; } = "";

        /// <summary>A step begins. now: what each place of each wizard holds; one that is new is taken as it is.</summary>
        internal static string Begins(Dictionary<string, string> now)
        {
            foreach (var one in now)
                if (!_first.ContainsKey(one.Key)) _first[one.Key] = one.Value;
            return Now = string.Join(", ", now.Where(one => _first[one.Key] != one.Value).Select(one => $"{one.Key} {Told(one.Value)} (at first {Told(_first[one.Key])})").ToArray());
        }

        private const float SamePlace = 1.5f;
        private static readonly Dictionary<string, float[]> _firstPlace = new Dictionary<string, float[]>(), _before = new Dictionary<string, float[]>();
        private static readonly Dictionary<string, string> _movedBy = new Dictionary<string, string>();
        private static string _level = "", _lastStep = "";

        /// <summary>Who stands elsewhere than as the first step in this level began, and which step moved it there; "" if nobody does.</summary>
        internal static string Places { get; private set; } = "";

        /// <summary>
        /// A step begins, and this is where each wizard stands. A step left the guest's wizard beside the host's, whose casts then struck it out of its own in the steps after that one
        /// (held-casts-versus 2027-01-01_01-45-00). Another level has places of its own.
        /// </summary>
        internal static string Stand(string step, string level, Dictionary<string, float[]> now)
        {
            if (level != _level) ForgetPlaces();
            _level = level;
            foreach (var one in now)
            {
                if (!_firstPlace.ContainsKey(one.Key)) _firstPlace[one.Key] = one.Value;
                else if (_before.TryGetValue(one.Key, out var before) && Apart(before, one.Value) > SamePlace) _movedBy[one.Key] = _lastStep;
                _before[one.Key] = one.Value;
            }
            _lastStep = step;
            return Places = string.Join(", ", now.Where(one => Apart(_firstPlace[one.Key], one.Value) > SamePlace).Select(one => Moved(one.Key, one.Value, now)).ToArray());
        }

        private static string Moved(string who, float[] at, Dictionary<string, float[]> now)
        {
            var others = now.Where(one => one.Key != who).OrderBy(one => Apart(one.Value, at)).ToArray();
            string beside = others.Length == 0 ? "" : $", {Told(Apart(others[0].Value, at))} from {others[0].Key}";
            return $"{who} at {Told(at)}{beside} (at first {Told(_firstPlace[who])}{(_movedBy.TryGetValue(who, out string step) ? $"; moved in {step}" : "")})";
        }

        private static float Apart(float[] a, float[] b) => (float)Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
        private static string Told(float number) => number.ToString("F1", CultureInfo.InvariantCulture);
        private static string Told(float[] at) => Told(at[0]) + "|" + Told(at[1]);

        private static void ForgetPlaces()
        {
            _firstPlace.Clear();
            _before.Clear();
            _movedBy.Clear();
            Places = _lastStep = "";
        }

        /// <summary>For the words of a check that failed.</summary>
        internal static string Beside(string detail)
        {
            string left = Now == "" ? Places : Places == "" ? Now : Now + "; " + Places;
            return left == "" ? detail : $"{detail} [the step began with {left}]";
        }

        internal static void Forget()
        {
            _first.Clear();
            Now = _level = "";
            ForgetPlaces();
        }

        private static string Told(string value) => value == "" ? "none" : value;
    }
}
#endif

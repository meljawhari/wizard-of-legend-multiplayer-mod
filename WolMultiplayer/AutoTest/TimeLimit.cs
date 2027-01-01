#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // How much later another screen may show something, made of named parts that the verdict prints: "at most 82 ms: 33 until it is sent, 15 for the way, 34 for two pictures there".
    // Two steps were red for themselves on 30 Dec with a bare number: knights-stutter (100 ms) and slow-charges (133 ms). Nobody had asked what the time is made of.
    // Measure the pictures on the screen that looks; a busy computer has long ones. A step runs at the beginning of a picture (stage 0), so it sees what a message brought one picture late.
    // Uses no Unity type: unit tests.
    internal sealed class TimeLimit
    {
        // What changes is sent with the second sending at the latest, 60 in a second.
        private const float SendingMs = 2f * 1000f / 60f;
        // Between two games on one computer, with the error of the host's clock on a guest.
        private const float WayMs = 15f;

        private readonly List<KeyValuePair<string, float>> _parts = new List<KeyValuePair<string, float>>();

        internal float Ms => _parts.Sum(part => part.Value);

        /// <summary>For what the host's stream brings. The pictures of the screen that looks come on top.</summary>
        internal static TimeLimit OfTheStream() => new TimeLimit().And("until it is sent", SendingMs).And("for the way", WayMs);

        internal TimeLimit And(string what, float ms)
        {
            if (what.Trim() == "") throw new ArgumentException("a part of a limit needs a name");
            if (float.IsNaN(ms) || float.IsInfinity(ms) || ms < 0f) throw new ArgumentException($"'{what}' is no time: {ms}");
            var more = new TimeLimit();
            more._parts.AddRange(_parts);
            more._parts.Add(new KeyValuePair<string, float>(what, ms));
            return more;
        }

        /// <summary>Earlier counts like later.</summary>
        internal bool Holds(float ms)
        {
            if (_parts.Count == 0) throw new InvalidOperationException("a limit without a part");
            return Math.Abs(ms) <= Ms;
        }

        public override string ToString() => $"at most {Whole(Ms)} ms: {string.Join(", ", _parts.Select(part => Whole(part.Value) + " " + part.Key).ToArray())}";

        private static string Whole(float ms) => ms.ToString("F0", CultureInfo.InvariantCulture);
    }
}
#endif

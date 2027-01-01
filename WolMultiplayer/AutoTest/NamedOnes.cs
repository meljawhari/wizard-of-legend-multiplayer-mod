#if DEBUG
using System;
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    /// <summary>What a test looked for is not there. A step of a StepRun fails by its name; anywhere else it ends the run, as every exception does.</summary>
    internal sealed class NotThereException : Exception
    {
        internal NotThereException(string message) : base(message) { }
    }

    // First, Last and Only (Single) with a word about what is looked for. Without it an empty list said "Operation is not valid due to the current state of the object",
    // and the trial of a package told nothing (join-held 2026-12-30_09-23-45). NamedOnesTests lets no other use into the tests.
    // Uses no Unity type: unit tests.
    internal static class NamedOnes
    {
        internal static T First<T>(this IEnumerable<T> all, string what) => First(all, _ => true, what);

        internal static T First<T>(this IEnumerable<T> all, Func<T, bool> which, string what)
        {
            int seen = 0;
            foreach (var one in all)
            {
                if (which(one)) return one;
                seen++;
            }
            throw None(what, seen);
        }

        internal static T Last<T>(this IEnumerable<T> all, string what) => Last(all, _ => true, what);

        internal static T Last<T>(this IEnumerable<T> all, Func<T, bool> which, string what)
        {
            var right = Right(all, which, what);
            return right[right.Count - 1];
        }

        /// <summary>The first and only one.</summary>
        internal static T Only<T>(this IEnumerable<T> all, Func<T, bool> which, string what)
        {
            var right = Right(all, which, what);
            return right.Count == 1 ? right[0] : throw new NotThereException($"there is not one but {right.Count}: {what}");
        }

        private static List<T> Right<T>(IEnumerable<T> all, Func<T, bool> which, string what)
        {
            int seen = 0;
            var right = new List<T>();
            foreach (var one in all)
            {
                seen++;
                if (which(one)) right.Add(one);
            }
            return right.Count > 0 ? right : throw None(what, seen);
        }

        private static NotThereException None(string what, int seen) => new NotThereException($"not there: {what} ({(seen == 0 ? "the list is empty" : "none of " + seen)})");
    }
}
#endif

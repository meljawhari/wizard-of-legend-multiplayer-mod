using System;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // One set of lists for both builds. What only the test build has (#if DEBUG) is marked: its reason in a file of the folder coverage begins with
    // "Debug only: ", and the lists in the code have a part of their own (InTestBuilds). The test build must have it, the players' build must not.
    internal static class Builds
    {
        internal const string DebugOnly = "Debug only: ";
        private const string Coming = "comes with ";
        private const string InDebugOnly = "WolMultiplayer.AutoTest.AutoTestRunner";

        internal static bool IsForTests(Assembly mod) => mod.GetType(InDebugOnly) != null;
        internal static bool IsForTests(ModuleDefinition mod) => mod.GetType(InDebugOnly) != null;

        /// <summary>null: this line counts as any other. Else the players' build is looked at and the line is not about it: "" = right, or the fault.</summary>
        internal static string? OfPlayers(string reason, bool forTests, bool isThere) =>
            forTests || !reason.StartsWith(DebugOnly, StringComparison.Ordinal) ? null : isThere ? "is marked \"Debug only\", and the players' build has it" : "";

        /// <summary>A line about what a package brings that is not in yet: "comes with NAME: reason". Gives the name and takes the mark off the reason, null without a mark.
        /// Such a line may be about nothing for now. Before a version is frozen no line has the mark any more.</summary>
        internal static string? ComesWith(ref string reason)
        {
            if (!reason.StartsWith(Coming, StringComparison.Ordinal) || reason.IndexOf(": ", StringComparison.Ordinal) is var end && end <= Coming.Length) return null;
            string package = reason.Substring(Coming.Length, end - Coming.Length);
            reason = reason.Substring(end + 2);
            return package;
        }
    }
}

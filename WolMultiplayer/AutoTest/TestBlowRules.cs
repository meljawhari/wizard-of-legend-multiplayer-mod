#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    /// <summary>Who dealt a blow: a test itself, or the game or the mod. No Unity type: the unit tests link this file.</summary>
    internal static class TestBlowRules
    {
        private const string Tests = "WolMultiplayer.AutoTest.";

        /// <summary>callers: the types of the methods that led to the blow, the nearest first; null for a patched method, whose type the stack does not name.</summary>
        internal static bool DealtByATest(IEnumerable<string?> callers) => Dealer(callers) != "";

        /// <summary>The test that dealt it, "" if it was none. A step of a coroutine has the name of its method in that of its type: LeapStrikeProof+&lt;TryLancer&gt;c__Iterator5.</summary>
        internal static string Dealer(IEnumerable<string?> callers)
        {
            foreach (string? caller in callers)
            {
                if (caller == null || caller == Tests + "TestBlows" || caller == "Health" || caller.StartsWith("System.") || caller.StartsWith("HarmonyLib.") || caller.StartsWith("MonoMod.")) continue;
                return caller.StartsWith(Tests) ? caller.Substring(Tests.Length) : "";
            }
            return "";
        }
    }
}
#endif

#if DEBUG
using System;
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // An exception that ends a test or a step: what it was and where. The transcript keeps only lines with a mark of their own, so the trace stood in the
    // raw log alone, and "Object reference not set to an instance of an object" was all that the verdict said (ground-aims 2026-12-29_19-53-31).
    internal static class Thrown
    {
        private const int Most = 5;

        // For the text of a FAIL.
        internal static string Short(Exception thrown)
        {
            var e = thrown.GetBaseException(); // what a method called by reflection threw
            var places = Places(e);
            return $"{e.GetType().Name}: {e.Message.Replace('\r', ' ').Replace('\n', ' ')}" + (places.Count > 0 ? " at " + places[0] : " (without a place)");
        }

        // The first places in the mod's own code, innermost first; those of the game or of .NET only if there is none of ours.
        internal static List<string> Places(Exception e)
        {
            List<string> own = new List<string>(), others = new List<string>();
            foreach (string line in (e.StackTrace ?? "").Split('\n'))
            {
                string place = line.Trim();
                if (place.StartsWith("at ")) place = place.Substring(3);
                int end = place.IndexOf(" [0x", StringComparison.Ordinal); // Mono: "Type.Method (args) [0x00000] in <filename unknown>:0"
                if (end >= 0) place = place.Substring(0, end);
                if (place.Length == 0) continue;
                var list = place.Contains("WolMultiplayer.") ? own : others;
                if (list.Count < Most) list.Add(place.Replace("WolMultiplayer.AutoTest.", "").Replace("WolMultiplayer.", ""));
            }
            return own.Count > 0 ? own : others;
        }

        // Each place on a line of its own with the mark, so that the transcript has them; the whole exception stays in the raw log.
        internal static void Log(string what, Exception thrown)
        {
            Plugin.Log.LogError($"[AUTOTEST] {what}: {thrown}");
            foreach (string place in Places(thrown.GetBaseException())) Plugin.Log.LogError("[AUTOTEST]   at " + place);
        }
    }
}
#endif

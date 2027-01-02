using System;
using System.Collections.Generic;
using System.Text;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What a mod manager gave the game's loader at this start, as one line for Steam's launch options. With it Steam starts the
    /// game with the mod too, also for an invite. Only the loader's own arguments: an invite, a window size and whatever else
    /// stands there belongs to this one start. The line holds a folder of this computer, so it goes into no log and over no line.
    /// </summary>
    internal static class LaunchLine
    {
        private const string Loader = "--doorstop-";
        // Version 3 of the loader's starter and version 4 name them differently.
        private static readonly string[] On = { "--doorstop-enable", "--doorstop-enabled" };
        private static readonly string[] Target = { "--doorstop-target", "--doorstop-target-assembly" };

        /// <summary>"" if nobody gave the loader a place: an installation by hand. Given twice with different places, the one from which
        /// the mod was loaded now (<paramref name="loadedFrom"/>, the loader's folder) counts, or else the last.</summary>
        public static string From(string[] arguments, string loadedFrom = "")
        {
            var names = new List<string>();
            var values = new Dictionary<string, string>();
            for (int i = 0; i + 1 < arguments.Length; i++)
            {
                if (!arguments[i].StartsWith(Loader, StringComparison.Ordinal) || arguments[i + 1].StartsWith("--", StringComparison.Ordinal)) continue;
                // Twice, if Steam added this very line to what the manager gives: once is enough.
                // After a move of the manager's folder Steam still adds the old place, and the order of the two is Steam's.
                string name = arguments[i], value = arguments[++i];
                if (!values.TryGetValue(name, out string before)) names.Add(name);
                else if (LiesIn(before, loadedFrom)) continue;
                values[name] = value;
            }
            if (!Has(values, On, value => value.Equals("true", StringComparison.OrdinalIgnoreCase))) return "";
            if (!Has(values, Target, value => value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) return "";

            var line = new StringBuilder();
            foreach (string name in names)
            {
                string value = values[name];
                if (value.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0) return ""; // no folder has these in its name
                if (line.Length > 0) line.Append(' ');
                line.Append(name).Append(' ');
                if (value.Length == 0 || value.IndexOf(' ') >= 0 || Target[0] == name || Target[1] == name) line.Append('"').Append(value).Append('"');
                else line.Append(value);
            }
            return line.ToString();
        }

        private static bool LiesIn(string file, string folder) => folder != ""
            && file.Replace('/', '\\').StartsWith(folder.Replace('/', '\\').TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        /// <summary>What is kept of a copied line, to know it again: eight digits, from which nobody gets the folder back.</summary>
        public static string Checksum(string line)
        {
            uint hash = 2166136261; // FNV-1a; GetHashCode is not promised to stay the same
            foreach (char c in line) hash = unchecked((hash ^ c) * 16777619);
            return hash.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static bool Has(Dictionary<string, string> values, string[] names, Predicate<string> right)
        {
            foreach (string name in names)
                if (values.TryGetValue(name, out string value) && right(value)) return true;
            return false;
        }
    }
}

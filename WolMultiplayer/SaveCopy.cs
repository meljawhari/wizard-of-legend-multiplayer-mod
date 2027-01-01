using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer
{
    // The copying of SaveBackup.cs, without the game, so that the unit tests can check it.
    internal static class SaveCopy
    {
        /// <summary>Copies the files of a folder to a new one and notes in the marker file that it is done. Null, and nothing is
        /// written, if that was done before or there is nothing to copy. Whatever goes wrong leaves no marker: the next session tries again.</summary>
        internal static string? Once(string source, string target, string marker)
        {
            if (File.Exists(marker) || !Directory.Exists(source)) return null;
            string[] files = Directory.GetFiles(source);
            if (files.Length == 0) return null;
            Directory.CreateDirectory(target);
            foreach (string file in files) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            File.WriteAllText(marker, target);
            return target;
        }

        /// <summary>Asked every frame: is it time for the copy? A return after a lost connection belongs to the session that it returns to: each had made a copy of its
        /// own, and an evening with five of them pushed out every older one.</summary>
        internal static bool IsDue(ref bool done, bool inSession, bool returning)
        {
            if (!inSession && !returning) done = false; // over: the next one has its own copy
            if (done || !inSession) return false;
            done = true;
            return true;
        }

        /// <summary>Before a later session: a copy in a folder of its own, "prefix" and the time, of which the newest "keep" stay. The one of
        /// Once is never touched. Null, and nothing is written, if the save is as in the newest copy.</summary>
        internal static string? Again(string source, string prefix, string time, string marker, int keep)
        {
            if (!Directory.Exists(source)) return null;
            string[] files = Directory.GetFiles(source);
            if (files.Length == 0) return null;
            var copies = Copies(prefix);
            string? newest = copies.Count > 0 ? copies[copies.Count - 1] : File.Exists(marker) ? File.ReadAllText(marker) : null;
            if (newest != null && IsIn(files, newest)) return null;
            string target = prefix + time;
            for (int again = 2; Directory.Exists(target); again++) target = prefix + time + "-" + again;
            // Under another name until it is whole: half a copy must not push out a whole one.
            string part = target + Half;
            try
            {
                Directory.CreateDirectory(part);
                foreach (string file in files) File.Copy(file, Path.Combine(part, Path.GetFileName(file)), true);
                Directory.Move(part, target);
            }
            catch
            {
                Remove(part, files);
                throw;
            }
            copies = Copies(prefix);
            copies.Remove(target); // also if the clock was set back
            for (int i = 0; i <= copies.Count - keep; i++) Remove(copies[i], files);
            return target;
        }

        private const string Half = ".part";

        private static List<string> Copies(string prefix)
        {
            var copies = new List<string>();
            foreach (string folder in Directory.GetDirectories(Path.GetDirectoryName(prefix)!, Path.GetFileName(prefix) + "*"))
                if (!folder.EndsWith(Half, StringComparison.Ordinal)) copies.Add(folder);
            copies.Sort(StringComparer.Ordinal);
            return copies;
        }

        private static bool IsIn(string[] files, string folder)
        {
            foreach (string file in files)
            {
                string copy = Path.Combine(folder, Path.GetFileName(file));
                if (!File.Exists(copy)) return false;
                byte[] one = File.ReadAllBytes(file), other = File.ReadAllBytes(copy);
                if (one.Length != other.Length) return false;
                for (int i = 0; i < one.Length; i++)
                    if (one[i] != other[i]) return false;
            }
            return true;
        }

        // Only what carries the name of a save file, and the folder only if nothing else is in it: what a player put there stays.
        private static void Remove(string folder, string[] files)
        {
            try
            {
                foreach (string file in files) File.Delete(Path.Combine(folder, Path.GetFileName(file)));
                if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // it stays; the save has its new copy
        }
    }
}

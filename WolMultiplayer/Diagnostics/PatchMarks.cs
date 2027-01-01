#if DEBUG
using System;
using System.IO;
using System.Reflection;

namespace WolMultiplayer.Diagnostics
{
    // What each patch did in this run. tools/PatchMarks writes into the test build, wherever a patch comes to another part of itself, that
    // this place was reached: one byte in an array, no more. A Release build, and a Debug build made without that tool, has none of it.
    internal static class PatchMarks
    {
        internal const int Most = 32768;
        internal static readonly byte[] Did = new byte[Most];

        /// <summary>"Class.Method|line|kind" for each place, by its number. Null: not a build of the harness.</summary>
        internal static string[]? Places()
        {
            using (Stream? own = Assembly.GetExecutingAssembly().GetManifestResourceStream("patch-mark-places"))
            {
                if (own == null) return null;
                using (var reader = new StreamReader(own)) return reader.ReadToEnd().Split('\n');
            }
        }

        /// <summary>The harness keeps this folder with the run. One line: which list of places and how many, and what of it was reached.</summary>
        internal static void Save()
        {
            try
            {
                string list;
                using (Stream? own = Assembly.GetExecutingAssembly().GetManifestResourceStream("patch-marks"))
                {
                    if (own == null) return; // not a build of the harness
                    using (var reader = new StreamReader(own)) list = reader.ReadToEnd();
                }
                string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "patch-marks.txt"), list + "\t" + Convert.ToBase64String(Did, 0, int.Parse(list.Split(' ')[1])));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[AUTOTEST] what the patches did could not be written: {e.Message}");
            }
        }
    }
}
#endif

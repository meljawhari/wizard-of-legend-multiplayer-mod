#if DEBUG
using System;
using System.IO;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // The harness takes a screenshot some seconds after a scenario asks for it, so whatever is to be
    // seen has to stay for HoldSec.
    internal static class Picture
    {
        // BepInEx writes its log every 2 s, the harness reads it every 3 s and then takes the
        // pictures of all instances one after another.
        internal const float HoldSec = 9f;

        internal static void Take(string label) => Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=" + label);

        private const string AllUp = "all-up";

        // The harness looks at the logs only once it has started every instance. A scenario that does
        // not connect them must ask this before its first picture: true once the last one is here.
        internal static bool EveryInstanceUp()
        {
            string last = SaveSandbox.Lane + "-i" + (Plugin.AutoTestExpectedClients.Value + 1);
            if (Path.GetFileName(SaveSandbox.Folder.TrimEnd('/')) == last)
            {
                new StageFile(AllUp).Write(last);
                return true;
            }
            string path = StageFile.PathOf(AllUp);
            // An older file is left over from an earlier run.
            return File.Exists(path)
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromSeconds(Time.realtimeSinceStartup);
        }
    }
}
#endif

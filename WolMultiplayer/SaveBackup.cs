using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Copies the save files before each online session in which they are not as last copied. The copy of before the first session ever
    // stays for good, of the later ones the newest five. The copies lie next to the account's save folder, not in it: Steam Cloud syncs that folder.
    [ModFeature]
    internal static class SaveBackup
    {
        private const int LaterKept = 5;
        private static bool _done; // for the session that runs

        private static void Init(ConfigFile cfg) => Pump.Add(90, "save backup", Tick);

        private static void Tick()
        {
            if (!SaveCopy.IsDue(ref _done, NetManager.SessionActive, ReconnectFlow.Active)) return;
            try { Run(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Plugin.Log.LogWarning($"[Backup] The save files could not be backed up: {e.Message}");
            }
        }

        private static void Run()
        {
            // Read first: in a test, too, which stops below, a name that the game does not have is an error.
            var paths = Traverse.Create(typeof(GameDataManager));
            string source = Path.GetFullPath(paths.Property("SavePathStr").GetValue<string>());
            string beside = paths.Property("BasePathStr").GetValue<string>() + "wol-mp-backup-";
            Path.GetFullPath(beside);
            if (source.Contains("wol-autotest-sandbox")) return;
            string time = DateTime.Now.ToString("yyyyMMdd-HHmmss"), marker = Path.Combine(Paths.ConfigPath, "wol-mp-backup-done.txt");
            string? target = SaveCopy.Once(source, beside + time, marker) ?? SaveCopy.Again(source, beside + "session-", time, marker, LaterKept);
            if (target != null) Plugin.Log.LogInfo($"[Backup] The save files were copied to {target}");
        }
    }
}

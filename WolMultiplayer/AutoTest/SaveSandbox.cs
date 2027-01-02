#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization.Formatters.Binary;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // Keeps test runs away from the player's real save and Steam achievements. Active only
    // when [AutoTest] Scenario is set.
    //
    // The game rewrites its save files during boot (LoadChaosData), in the same call that first
    // creates gameData. Reacting to gameData is therefore too late: the folder is redirected at
    // plugin load, through GameDataManager.basePathStr, which the game only fills in when empty.
    // The game appends the folder of the Steam account, for which a test has "0/" (SteamAway), so files land in
    //   <persistentDataPath>/wol-autotest-sandbox/<InstanceTag>/0/
    // The real save is never read either: every run starts from a new save plus the profile.
    //
    // If anything here cannot be guaranteed the game process is killed. A lost test run is
    // cheap, a lost save is not.
    internal static class SaveSandbox
    {
        private const string RootName = "wol-autotest-sandbox";
        private const string HarmonyId = "dev.wol.multiplayer.savesandbox";

        // Only for tools/WithoutMod: starts from the sandbox that the run before left, and puts nothing into it.
        private const string KeptProfile = "kept";

        // Profile "advanced": ids checked against the game's own tables before a scenario starts.
        internal const int AdvancedPlatinum = 500;
        internal const string AdvancedRelic = "CritChanceUp";
        internal const int AdvancedSignatureIndex = 3;
        internal static readonly string[] AdvancedOutfits = { "Vigor", "Grit" };
        internal static readonly string[][] AdvancedSkills =
        {
            new[] { "ShockTouchBasic", "FireDash", "UseEarthAxe", "UseFireBeam" },
            new[] { "AirSpinBasic", "EarthDash", "UseIceChakram", "UseShockNova" },
        };

        // Every method that writes a save file; all of them go through SaveToFile<T>, which is
        // generic and so cannot be guarded itself.
        private static readonly string[] Writers =
            { "Save", "SaveSettings", "SaveGameVars", "LoadChaosData", "ResetAllData" };

        private static readonly FieldInfo BasePath = AccessTools.Field(typeof(GameDataManager), "basePathStr");
        private static readonly FieldInfo SteamId = AccessTools.Field(typeof(GameDataManager), "steamIDStr");
        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("SaveSandbox");
        private static string _scenario = "", _role = "", _realRoot = "";
        private static Dictionary<string, string> _realFiles = new Dictionary<string, string>();
        private static bool _seeded;
        private static int _targetFps;
        /// <summary>The frame rate that this test run holds the game at, 0 = free.</summary>
        internal static int HeldFps => Installed ? _targetFps : 0;
        private static ChaosLang _language;

        internal static bool Installed { get; private set; }
        internal static bool Ready { get; private set; }
        internal static string Profile { get; private set; } = "cleared";
        internal static string Folder { get; private set; } = "";   // ends with '/'
        // "L2" of the tag "L2-i1": the same for every instance of one run, different for runs side by side.
        internal static string Lane { get; private set; } = "";
        /// <summary>Which game of the lane this is, from 1 on, by its tag (L0-i2); 0 = the tag does not say.</summary>
        internal static int Game { get; private set; }
        // Set when the profile could not be applied; the runner turns it into a failed check.
        internal static string? SeedError { get; private set; }

        // Replaced only by the game-free check of this class.
        internal static Action Kill = () => Process.GetCurrentProcess().Kill();

        internal static void Install(ConfigFile cfg)
        {
            // Bound on every call: only the main plugin's ConfigFile writes the keys to disk.
            string scenario = cfg.Bind("AutoTest", "Scenario", "", "").Value.Trim();
            string tag = cfg.Bind("AutoTest", "InstanceTag", "",
                "DEBUG BUILDS ONLY. Names this instance's sandbox save folder, e.g. L0-i1.").Value.Trim();
            string profile = cfg.Bind("AutoTest", "SaveProfile", "cleared",
                "DEBUG BUILDS ONLY. Save the test starts from: cleared, fresh or advanced.").Value.Trim();
            int fps = cfg.Bind("AutoTest", "TargetFps", 0,
                "DEBUG BUILDS ONLY. Frame rate cap for test runs (0 = leave alone).").Value;
            string language = cfg.Bind("AutoTest", "Language", "English",
                "DEBUG BUILDS ONLY. Language of the game in test runs, by the game's name for it, e.g. Japanese.").Value.Trim();
            string role = cfg.Bind("AutoTest", "Role", "host", "").Value.Trim();
            if (Installed || scenario.Length == 0) return;

            _scenario = scenario;
            _role = role;
            _targetFps = fps;
            Profile = profile.Length == 0 ? "cleared" : profile.ToLowerInvariant();
            try
            {
                if (!IsSafeTag(tag))
                    throw new ArgumentException($"InstanceTag '{tag}' is empty, longer than 64 or not [A-Za-z0-9_-]");
                Lane = tag.Split('-')[0];
                Game = tag.Length > 3 && tag[tag.Length - 2] == 'i' && char.IsDigit(tag[tag.Length - 1]) ? tag[tag.Length - 1] - '0' : 0;
                if (language.Length > 0) _language = (ChaosLang)Enum.Parse(typeof(ChaosLang), language);
                InstallAt(Application.persistentDataPath, tag);
                LogBehind.Take();
            }
            catch (Exception e) { Refuse("install failed: " + e); }
        }

        // The tag becomes a folder that is deleted, so it must not be able to name any other one.
        private static bool IsSafeTag(string tag)
        {
            if (tag.Length == 0 || tag.Length > 64) return false;
            foreach (char c in tag)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_'))
                    return false;
            return true;
        }

        private static void InstallAt(string realRoot, string tag)
        {
            RuntimeHelpers.RunClassConstructor(typeof(GameDataManager).TypeHandle);
            // The game caches its path on first use, so an empty value proves no save file was touched yet.
            if ((string)BasePath.GetValue(null) != "" || GameDataManager.gameData != null)
                throw new InvalidOperationException("the game used its save folder before the sandbox was installed");

            _realRoot = realRoot;
            _realFiles = Snapshot();

            string folder = realRoot + "/" + RootName + "/" + tag;
            if (Profile == KeptProfile)
            {
                if (!Directory.Exists(folder)) throw new InvalidOperationException("there is no sandbox of an earlier run to start from");
            }
            else if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Folder = folder + "/";
            BasePath.SetValue(null, Folder);
            if (!Redirected()) throw new InvalidOperationException("the save folder could not be redirected");

            var harmony = new Harmony(HarmonyId);
            SteamAway.Install(harmony, why => Refuse(why, "steam-away"));
            foreach (string writer in Writers)
                Block(harmony, typeof(GameDataManager), writer, nameof(GuardWrite));
            Block(harmony, typeof(AchievementManager), "UnlockAchievement", nameof(BlockAchievement));
            harmony.Patch(AccessTools.Method(typeof(GameDataManager), "LoadSettings"),
                postfix: new HarmonyMethod(typeof(SaveSandbox), nameof(ChooseLanguage)));

            Installed = true;
            Log.LogInfo($"[AUTOTEST] sandbox mode=field path={Folder} profile={Profile} realFiles={_realFiles.Count}");
        }

        private static void Block(Harmony harmony, Type type, string method, string prefix)
        {
            MethodInfo target = AccessTools.Method(type, method);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(SaveSandbox), prefix));
            Patches info = Harmony.GetPatchInfo(target);
            if (info == null || !info.Owners.Contains(HarmonyId))
                throw new InvalidOperationException($"{type.Name}.{method} could not be guarded");
        }

        // As if the player had chosen it in the options before.
        private static void ChooseLanguage() => GameDataManager.gameSettings.chaosLang = _language;

        // The game builds every save path as basePathStr + steamIDStr + file name.
        private static string SavePath => (string)BasePath.GetValue(null) + (string)SteamId.GetValue(null);

        private static bool Redirected() => SavePath.StartsWith(Folder, StringComparison.Ordinal);

        private static bool GuardWrite(MethodBase __originalMethod)
        {
            if (Redirected()) return true;
            Refuse($"{__originalMethod.Name} would have written to {SavePath}");
            return false;
        }

        // The watch over whose deed it is; tools/BaselineProbe, which shares this file, has none.
        internal static Action<Achievement, bool>? AchievementAsked;

        // Never one of a test, whatever the watch says or throws.
        private static bool BlockAchievement(Achievement __0, bool __1)
        {
            if (AchievementAsked == null) Log.LogWarning($"[AUTOTEST] achievement {__0} was stopped, and nobody looked whose it is");
            try { AchievementAsked?.Invoke(__0, __1); }
            catch (Exception e) { Log.LogError($"[AUTOTEST] the watch over achievements failed at {__0}: {e.Message}"); }
            return false;
        }

        private static void Refuse(string why, string check = "save-sandbox")
        {
            Log.LogError($"[AUTOTEST] FAIL {check} {why}");
            Log.LogError($"[AUTOTEST-RESULT] scenario={_scenario} role={_role} passed=0 failed=1");
            FlushLog();
            Kill();
        }

        // Before the process is killed: BepInEx writes its log every 2 s only.
        internal static void FlushLog()
        {
            foreach (ILogListener listener in BepInEx.Logging.Logger.Listeners)
                if (listener is DiskLogListener disk) disk.LogWriter?.Flush();
        }

        // Main thread, every frame, before any scenario.
        internal static void Tick()
        {
            if (!Installed) return;
            if (!Redirected()) { Refuse("the save folder was changed during the run"); return; }

            if (_targetFps > 0)
            {
                if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0;
                if (Application.targetFrameRate != _targetFps) Application.targetFrameRate = _targetFps;
            }

            if (Ready || SeedError != null || GameDataManager.gameData == null) return;
            try
            {
                // Seeding the file as well as memory: GameController.Awake reloads the save from
                // disk a moment later, and later reloads must see what the test itself saved.
                if (!_seeded && Profile != KeptProfile)
                {
                    Seed(GameDataManager.gameData);
                    GameDataManager.Save(false, false);
                    _seeded = true;
                }
                if (GameController.Instance == null) return;
                CheckSeed(GameDataManager.gameData);
                Ready = true;
                Log.LogInfo($"[AUTOTEST-SAVE] phase=seeded {Fingerprint()}");
            }
            catch (Exception e)
            {
                SeedError = e.Message;
                Log.LogError($"[AUTOTEST] seeding profile '{Profile}' failed: {e}");
            }
        }

        // The game has just created this data as for a new player, so "fresh" needs no change.
        private static void Seed(GameData data)
        {
            if (Profile == "fresh") return;
            if (Profile != "cleared" && Profile != "advanced")
                throw new InvalidOperationException($"unknown SaveProfile '{Profile}'");

            data.tutorialCleared = true;
            for (int i = 0; i < data.playerData.Length; i++)
            {
                if (data.playerData[i] == null) data.playerData[i] = new PlayerData();
                data.playerData[i].ResetSkills();
            }
            if (Profile != "advanced") return;

            for (int i = 0; i < AdvancedOutfits.Length; i++)
            {
                Outfit.UnlockOutfit(AdvancedOutfits[i], true);
                data.playerData[i].outfitName = AdvancedOutfits[i];
                for (int s = 0; s < AdvancedSkills[i].Length; s++)
                {
                    string id = AdvancedSkills[i][s];
                    data.playerData[i].skills[s] = id;
                    if (!data.skillDataDictionary.ContainsKey(id))
                        data.skillDataDictionary[id] = new GameData.StoredSkillData();
                    data.skillDataDictionary[id].isUnlocked = true;
                    if (s == AdvancedSignatureIndex) data.skillDataDictionary[id].signatureUnlocked = true;
                }
                data.playerData[i].signatureSkillIndex = AdvancedSignatureIndex;
            }
            data.playerData[0].designatedItemName = AdvancedRelic;
            data.UpdateItemDataEntry(AdvancedRelic, true);
            GivePlatinum(data, AdvancedPlatinum);
        }

        /// <summary>Before the first wizard spawns.</summary>
        internal static void GivePlatinum(GameData data, int amount)
        {
            data.platinumWallet.balance = amount;
            // Creating a new save leaves an empty wallet here, and the next save would copy it over
            // the balance. After loading an existing save it is null until a wizard spawns.
            Player.platWallet = null;
        }

        private static void CheckSeed(GameData data)
        {
            if (Profile != KeptProfile && data.tutorialCleared != (Profile != "fresh"))
                throw new InvalidOperationException($"tutorialCleared is {data.tutorialCleared} after the game's own load");
            if (TextManager.currentLanguage != _language)
                throw new InvalidOperationException($"the game speaks {TextManager.currentLanguage}, not {_language}");
            if (Profile != "advanced") return;

            var knownSkills = (List<string>)AccessTools.Field(typeof(LootManager), "completeSkillList").GetValue(null);
            for (int i = 0; i < AdvancedOutfits.Length; i++)
            {
                if (!Outfit.OutfitIsAvailable(AdvancedOutfits[i]) || data.playerData[i].outfitName != AdvancedOutfits[i])
                    throw new InvalidOperationException("outfit missing: " + AdvancedOutfits[i]);
                for (int s = 0; s < AdvancedSkills[i].Length; s++)
                    if (!knownSkills.Contains(AdvancedSkills[i][s]) ||
                        data.playerData[i].skills[s] != AdvancedSkills[i][s])
                        throw new InvalidOperationException("skill missing: " + AdvancedSkills[i][s]);
            }
            if (!LootManager.completeItemDict.ContainsKey(AdvancedRelic) || !data.CheckItemDataEntry(AdvancedRelic))
                throw new InvalidOperationException("relic missing: " + AdvancedRelic);
            if (data.platinumWallet.balance != AdvancedPlatinum)
                throw new InvalidOperationException("platinum is " + data.platinumWallet.balance);
        }

        private static Dictionary<string, byte[]>? _kept;

        /// <summary>Remembers the files of the sandbox as they are now.</summary>
        internal static void KeepFiles()
        {
            _kept = new Dictionary<string, byte[]>();
            foreach (string path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories)) _kept[path] = File.ReadAllBytes(path);
        }

        /// <summary>At the title screen: the save is again as it was at KeepFiles, on the disk and in the game, which reads it as at its start.</summary>
        internal static void PutBackFiles()
        {
            if (_kept == null || !Redirected()) throw new InvalidOperationException("no files of the sandbox were kept");
            foreach (string path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories)) if (!_kept.ContainsKey(path)) File.Delete(path);
            foreach (var file in _kept) File.WriteAllBytes(file.Key, file.Value);
            GameDataManager.LoadInitial(true);
            Player.platWallet = null; // as after the game's own load: filled when a wizard comes
        }

        // One line that describes the save in memory. Lists are "<hash>:<count>".
        internal static string Fingerprint() => Describe(GameDataManager.gameData);

        // The same line for what is on disk. The live save is not replaced.
        internal static string ReloadFromDisk() => ReloadFromDisk(FileOnDisk);

        internal static string FileOnDisk => SavePath + "GameData.gd";

        // Also for the file of another instance of this run.
        internal static string ReloadFromDisk(string path)
        {
            using (var file = new FileStream(path,
                       FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return Describe((GameData)new BinaryFormatter().Deserialize(file));
        }

        internal static string Describe(GameData data)
        {
            var line = new StringBuilder();
            line.Append("tutorialCleared=").Append(data.tutorialCleared ? 1 : 0)
                .Append(" platinum=").Append(data.platinumWallet.balance);
            for (int i = 0; i < data.playerData.Length; i++)
            {
                PlayerData p = data.playerData[i];
                line.Append(" p").Append(i).Append('=');
                if (p == null) line.Append("null");
                else line.Append(p.outfitName).Append('|').Append(string.Join(",", p.skills)).Append('|')
                    .Append(p.signatureSkillIndex).Append('|').Append(p.designatedItemName);
            }

            var skills = new List<string>();
            var signatures = new List<string>();
            foreach (var entry in data.skillDataDictionary)
            {
                if (entry.Value.isUnlocked) skills.Add(entry.Key);
                if (entry.Value.signatureUnlocked) signatures.Add(entry.Key);
            }
            var outfits = new List<string>();
            foreach (var entry in data.outfitDataDictionary) if (entry.Value) outfits.Add(entry.Key);
            var items = new List<string>();
            foreach (var entry in data.ItemDataDict) if (entry.Value.isUnlocked) items.Add(entry.Key);
            var npcs = new List<string>();
            foreach (var entry in data.npcDataDictionary) if (entry.Value) npcs.Add(entry.Key);
            var stats = new List<string>();
            foreach (GameData.Stat stat in Enum.GetValues(typeof(GameData.Stat)))
                if (data.gameStats.GetIntStatValue(stat) > 0) stats.Add(stat + ":" + data.gameStats.GetIntStatValue(stat));

            line.Append(" skills=").Append(Digest(skills)).Append(" signatures=").Append(Digest(signatures))
                .Append(" outfits=").Append(Digest(outfits)).Append(" items=").Append(Digest(items))
                .Append(" npcs=").Append(Digest(npcs)).Append(" stats=").Append(string.Join(",", stats.ToArray()));
            return line.ToString();
        }

        private static string Digest(List<string> keys)
        {
            keys.Sort(StringComparer.Ordinal);
            using (var sha = new SHA256Managed())
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", keys.ToArray()))), 4) + ":" + keys.Count;
        }

        private static string Hex(byte[] bytes, int count)
        {
            var text = new StringBuilder();
            for (int i = 0; i < count; i++) text.Append(bytes[i].ToString("x2"));
            return text.ToString();
        }

        // Null when nothing outside the sandbox changed since install, else what did.
        internal static string? RealSaveChange()
        {
            Dictionary<string, string> now;
            try { now = Snapshot(); }
            catch (Exception e) { return "could not be read: " + e.Message; }
            foreach (var file in _realFiles)
            {
                string current;
                if (!now.TryGetValue(file.Key, out current)) return file.Key + " was deleted";
                if (current != file.Value) return file.Key + " was changed";
            }
            foreach (var file in now)
                if (!_realFiles.ContainsKey(file.Key)) return file.Key + " was created";
            return null;
        }

        internal static int RealFileCount => _realFiles.Count;

        // Everything in the game's data folder except the sandboxes and the game's error logs.
        // The account id is not known at install, and this also catches a stray new file.
        private static Dictionary<string, string> Snapshot()
        {
            var files = new Dictionary<string, string>();
            if (!Directory.Exists(_realRoot)) return files;
            foreach (string path in Directory.GetFiles(_realRoot))
            {
                string name = Path.GetFileName(path);
                if (!(name.StartsWith("error-") && name.EndsWith(".log"))) files[path] = State(path);
            }
            foreach (string folder in Directory.GetDirectories(_realRoot))
                if (Path.GetFileName(folder) != RootName)
                    foreach (string path in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                        files[path] = State(path);
            return files;
        }

        // Length and time, and no file is opened: the game saves with File.Create, which fails while anybody reads the file. The owner may
        // play on the real save meanwhile, and a test must not spoil their saving. What is in the files the harness compares, if nobody plays.
        private static string State(string path)
        {
            var file = new FileInfo(path);
            return file.Length + "|" + file.LastWriteTimeUtc.Ticks;
        }
    }

    // A second, independent entry point. If the main plugin throws while loading (a failed
    // PatchAll has done that before), the game would otherwise boot into the real save.
    [BepInPlugin("dev.wol.multiplayer.savesandbox", "WolMultiplayer save sandbox (test builds)", "1.0.0")]
    public sealed class SaveSandboxPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            var cfg = new ConfigFile(Path.Combine(Paths.ConfigPath, PluginInfo.GUID + ".cfg"), false)
                { SaveOnConfigSet = false };   // the main plugin owns this file
            SaveSandbox.Install(cfg);
        }
    }
}
#endif

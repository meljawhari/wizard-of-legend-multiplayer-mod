using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Formatters.Binary;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Baseline;

namespace WolMultiplayer
{
    // Three names that the linked test files expect. The sandbox reads <GUID>.cfg.
    internal static class PluginInfo { internal const string GUID = "dev.wol.withoutmod"; }
    internal static class Plugin { internal static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("WithoutMod"); }
    namespace AutoTest { internal static class SimulatedInput { internal static bool Owns(Rewired.Controller controller) => false; } } // it presses no simulated device

    // A player takes the mod away after an online session. The game is started with the save which that session left, and nothing but this beside it: it has to
    // read the save, reach the first room, give the wizard its own loadout, know every unlock and the platinum, and write the same again.
    [BepInPlugin(PluginInfo.GUID, "Wizard of Legend without the mod (never for players)", "1.0.0")]
    public sealed class WithoutMod : BaseUnityPlugin
    {
        private const string Room = "PlayerRoom", FirstLesson = "Tutorial";
        private const int GamePlayers = 2, StepSec = 90;

        private readonly List<string> _errors = new List<string>();
        private byte[] _left = new byte[0];
        private float _nextLook;
        private int _passed, _failed;

        private void Awake()
        {
            // First of all: nothing may touch the player's save. It ends the game if it cannot.
            try { SaveSandbox.Install(Config); }
            catch (Exception e) { Die("sandbox: " + e); return; }
            if (!SaveSandbox.Installed) { Die("no sandbox: Scenario is empty"); return; }
            try
            {
                // Now, because the game writes the file again while it starts.
                string[] files = Directory.GetFiles(SaveSandbox.Folder, "GameData.gd", SearchOption.AllDirectories);
                if (files.Length != 1) throw new InvalidOperationException($"{files.Length} saves in the sandbox, not one");
                _left = File.ReadAllBytes(files[0]);
                TestWindow.LeaveMouseAlone(new HarmonyLib.Harmony(PluginInfo.GUID));
            }
            catch (Exception e) { Die(e.Message); return; }
            Application.logMessageReceived += (text, trace, kind) =>
            {
                if (kind == LogType.Exception && _errors.Count < 5) _errors.Add(text.Replace('\n', ' '));
            };
            StartCoroutine(Guarded());
        }

        private static void Die(string why)
        {
            Plugin.Log.LogError("[AUTOTEST] FAIL without-mod.start " + why);
            Plugin.Log.LogError("[AUTOTEST-RESULT] scenario=without-mod passed=0 failed=1");
            SaveSandbox.FlushLog();
            SaveSandbox.Kill();
        }

        private void Update()
        {
            SaveSandbox.Tick();
            if (Time.realtimeSinceStartup < _nextLook) return;
            _nextLook = Time.realtimeSinceStartup + 0.5f;
            TestWindow.StayInBackground();
        }

        private IEnumerator Guarded()
        {
            var steps = Steps();
            while (true)
            {
                object? next;
                try
                {
                    if (!steps.MoveNext()) break;
                    next = steps.Current;
                }
                catch (Exception e) { Say("script", false, e.GetType().Name + " " + e.Message.Replace('\n', ' ')); break; }
                yield return next;
            }
            Say("no-error", _errors.Count == 0, _errors.Count == 0 ? "none" : string.Join(" | ", _errors.ToArray()));
            Plugin.Log.LogInfo($"[AUTOTEST-RESULT] scenario=without-mod passed={_passed} failed={_failed}");
            SaveSandbox.FlushLog();
        }

        private void Say(string check, bool good, string text)
        {
            if (good) _passed++; else _failed++;
            Plugin.Log.LogInfo($"[AUTOTEST] {(good ? "PASS" : "FAIL")} without-mod.{check} {text}");
        }

        private IEnumerator Steps()
        {
            Say("mod-is-gone", !AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "WolMultiplayer"), "the mod is not loaded");

            var wait = Until("the title screen", () => SaveSandbox.Ready && !LoadingScreen.loading && FindObjectOfType<TitleScreen>() != null);
            while (wait.MoveNext()) yield return wait.Current;
            if (SaveSandbox.SeedError != null) throw new InvalidOperationException(SaveSandbox.SeedError);

            GameData left;
            using (var bytes = new MemoryStream(_left)) left = (GameData)new BinaryFormatter().Deserialize(bytes);
            string was = SaveSandbox.Describe(left);
            Plugin.Log.LogInfo("[AUTOTEST-SAVE] phase=left " + was);
            Say("file-shape", left.playerData.Length == GamePlayers, $"{left.playerData.Length} loadouts in the file, {GamePlayers} are the game's");
            Say("save-read", SaveSandbox.Fingerprint() == was, "the game has " + SaveSandbox.Fingerprint());

            // As the button for one player does it.
            string first = left.tutorialCleared ? Room : FirstLesson;
            GameController.coopOn = false;
            FindObjectOfType<TitleScreen>().StartGame(false);
            wait = Until(first, () => At(first));
            while (wait.MoveNext()) yield return wait.Current;
            if (first != Room)
            {
                GameController.LoadLevel(Room); // once: the game itself calls it again when it is ready
                wait = Until(Room, () => At(Room));
                while (wait.MoveNext()) yield return wait.Current;
            }
            yield return new WaitForSeconds(2f);
            wait = Until("the wizard", () => (GameController.p1Joined || FirstWizard.Join()) && Stands());
            while (wait.MoveNext()) yield return wait.Current;
            yield return new WaitForSeconds(2f);
            Say("hub", At(Room) && Stands(), "the wizard stands in the first room");

            Player wizard = GameController.playerScripts[0];
            PlayerData own = left.playerData[0];
            string has = Loadout(wizard.outfitID, wizard.assignedSkills.Select(s => s == null ? "" : s.skillID), wizard.designatedItemID),
                saved = Loadout(own.outfitName, own.skills, own.designatedItemName);
            Say("loadout", has == saved, $"the wizard has {has}, the save {saved}");
            Say("relic", string.IsNullOrEmpty(own.designatedItemName) || wizard.inventory.ContainsItem(own.designatedItemName), "carried: " + own.designatedItemName);
            int purse = Player.platWallet == null ? -1 : Player.platWallet.balance;
            Say("platinum", purse == left.platinumWallet.balance, $"{purse} in the purse, {left.platinumWallet.balance} in the save");

            GameDataManager.Save(false, false);
            string again = SaveSandbox.ReloadFromDisk();
            Say("saved-again", again == was, "the file has " + again);
        }

        private static string Loadout(string outfit, IEnumerable<string> skills, string relic) =>
            outfit + "|" + string.Join(",", skills.Select(s => s ?? "").ToArray()).TrimEnd(',') + "|" + relic;

        private static bool At(string scene) => SceneManager.GetActiveScene().name == scene && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty;

        private static bool Stands()
        {
            var wizards = GameController.playerScripts;
            return wizards != null && wizards.Length > 0 && wizards[0] != null && wizards[0].assignedSkills != null && wizards[0].inventory != null;
        }

        // By the computer's clock: the game stops its own while it loads. In vain is an error, never a pass.
        private static IEnumerator Until(string what, Func<bool> done)
        {
            float end = Time.realtimeSinceStartup + StepSec;
            while (!done())
            {
                if (Time.realtimeSinceStartup > end) throw new TimeoutException("waited in vain for " + what);
                yield return null;
            }
        }
    }
}
